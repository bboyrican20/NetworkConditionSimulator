using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace NetworkConditionSimulator.Services
{
    /// <summary>
    /// Centralized application recovery service.
    /// Tracks owned resources and system changes, verifies cleanup results.
    /// Never claims success when verification fails.
    /// </summary>
    public sealed class RecoveryService : IDisposable
    {
        private readonly DiagnosticService _diagnostics;
        private readonly HashSet<string> _ownedFirewallRules = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<int> _ownedProcessIds = new();
        private readonly object _lock = new();
        private bool _disposed;

        /// <summary>
        /// Creates a new recovery service.
        /// </summary>
        public RecoveryService(DiagnosticService diagnostics)
        {
            _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            _diagnostics.Info("RecoveryService", "Initialized");
        }

        /// <summary>
        /// Registers a firewall rule as owned by this application.
        /// </summary>
        public void RegisterFirewallRule(string ruleName)
        {
            if (string.IsNullOrWhiteSpace(ruleName)) return;
            lock (_lock)
            {
                _ownedFirewallRules.Add(ruleName);
                _diagnostics.Info("RecoveryService", $"Registered firewall rule: {ruleName}");
            }
        }

        /// <summary>
        /// Registers multiple firewall rules.
        /// </summary>
        public void RegisterFirewallRules(IEnumerable<string> ruleNames)
        {
            foreach (var name in ruleNames ?? Array.Empty<string>())
            {
                RegisterFirewallRule(name);
            }
        }

        /// <summary>
        /// Unregisters a firewall rule (e.g., after successful manual cleanup).
        /// </summary>
        public void UnregisterFirewallRule(string ruleName)
        {
            if (string.IsNullOrWhiteSpace(ruleName)) return;
            lock (_lock)
            {
                _ownedFirewallRules.Remove(ruleName);
            }
        }

        /// <summary>
        /// Registers a process ID as owned (e.g., child processes we spawned).
        /// </summary>
        public void RegisterProcess(int processId)
        {
            if (processId <= 0) return;
            lock (_lock)
            {
                _ownedProcessIds.Add(processId);
                _diagnostics.Info("RecoveryService", $"Registered process: {processId}");
            }
        }

        /// <summary>
        /// Performs complete emergency recovery.
        /// Returns detailed status with verification results.
        /// </summary>
        public async Task<RecoveryResult> EmergencyRecoverAsync()
        {
            var result = new RecoveryResult { StartedAt = DateTime.UtcNow };
            _diagnostics.Critical("RecoveryService", "EMERGENCY RECOVERY STARTED");

            try
            {
                // Stop any owned processes
                await StopOwnedProcessesAsync(result);

                // Remove owned firewall rules
                await RemoveOwnedFirewallRulesAsync(result);

                // Verify network stack is clean
                await VerifyNetworkStackAsync(result);

                result.CompletedAt = DateTime.UtcNow;
                result.Duration = result.CompletedAt - result.StartedAt;

                // Determine overall success
                result.Success = result.FirewallRulesRemoved.Count > 0 || result.FirewallRulesFailed.Count == 0;
                result.Success &= result.ProcessesStopped.Count > 0 || result.ProcessesFailed.Count == 0;
                result.Success &= result.VerificationPassed;

                if (result.Success)
                {
                    _diagnostics.Critical("RecoveryService", "EMERGENCY RECOVERY COMPLETED SUCCESSFULLY", new
                    {
                        RulesRemoved = result.FirewallRulesRemoved.Count,
                        ProcessesStopped = result.ProcessesStopped.Count,
                        Duration = result.Duration.TotalMilliseconds
                    });
                }
                else
                {
                    _diagnostics.Error("RecoveryService", "EMERGENCY RECOVERY COMPLETED WITH ERRORS", new
                    {
                        RulesFailed = result.FirewallRulesFailed.Count,
                        ProcessesFailed = result.ProcessesFailed.Count,
                        VerificationPassed = result.VerificationPassed,
                        Errors = result.Errors
                    });
                }

                return result;
            }
            catch (Exception ex)
            {
                result.CompletedAt = DateTime.UtcNow;
                result.Duration = result.CompletedAt - result.StartedAt;
                result.Success = false;
                result.Errors.Add($"Recovery exception: {ex.Message}");
                _diagnostics.Error("RecoveryService", "EMERGENCY RECOVERY FAILED", exception: ex);
                return result;
            }
        }

        /// <summary>
        /// Performs graceful shutdown recovery (normal stop).
        /// </summary>
        public async Task<RecoveryResult> GracefulRecoverAsync()
        {
            var result = new RecoveryResult { StartedAt = DateTime.UtcNow };
            _diagnostics.Info("RecoveryService", "Graceful recovery started");

            try
            {
                await RemoveOwnedFirewallRulesAsync(result);
                await VerifyNetworkStackAsync(result);

                result.CompletedAt = DateTime.UtcNow;
                result.Duration = result.CompletedAt - result.StartedAt;
                result.Success = result.FirewallRulesFailed.Count == 0 && result.VerificationPassed;

                _diagnostics.Info("RecoveryService", $"Graceful recovery {(result.Success ? "succeeded" : "completed with issues")}");
                return result;
            }
            catch (Exception ex)
            {
                result.CompletedAt = DateTime.UtcNow;
                result.Duration = result.CompletedAt - result.StartedAt;
                result.Success = false;
                result.Errors.Add($"Recovery exception: {ex.Message}");
                _diagnostics.Error("RecoveryService", "Graceful recovery failed", exception: ex);
                return result;
            }
        }

        /// <summary>
        /// Cleans up firewall rules that were registered as owned by this application.
        /// Only removes explicitly tracked rules - no wildcard pattern matching.
        /// </summary>
        public async Task<CleanupResult> CleanupOrphanedRulesAsync()
        {
            var result = new CleanupResult();

            _diagnostics.Info("RecoveryService", "Cleaning up owned firewall rules");

            string[] rules;
            lock (_lock)
            {
                rules = _ownedFirewallRules.ToArray();
            }

            foreach (var rule in rules)
            {
                try
                {
                    var (deleted, _) = await RunNetshAsync($"advfirewall firewall delete rule name=\"{rule}\"");
                    if (deleted)
                    {
                        result.RemovedPatterns.Add(rule);
                        _diagnostics.Info("RecoveryService", $"Removed owned rule: {rule}");
                    }
                    else
                    {
                        result.FailedPatterns.Add(rule);
                    }
                }
                catch (Exception ex)
                {
                    result.FailedPatterns.Add(rule);
                    result.Errors.Add($"Rule {rule}: {ex.Message}");
                    _diagnostics.Warning("RecoveryService", $"Failed to cleanup rule {rule}", exception: ex);
                }
            }

            result.Success = result.FailedPatterns.Count == 0;
            return result;
        }

        private async Task StopOwnedProcessesAsync(RecoveryResult result)
        {
            int[] pids;
            lock (_lock)
            {
                pids = _ownedProcessIds.ToArray();
            }

            foreach (var pid in pids)
            {
                try
                {
                    var process = Process.GetProcessById(pid);
                    if (!process.HasExited)
                    {
                        process.Kill(true);
                        await Task.Run(() => process.WaitForExit(5000));
                        result.ProcessesStopped.Add(pid);
                        _diagnostics.Info("RecoveryService", $"Stopped process {pid}");
                    }
                    else
                    {
                        result.ProcessesStopped.Add(pid); // Already stopped
                    }
                }
                catch (ArgumentException)
                {
                    // Process already gone
                    result.ProcessesStopped.Add(pid);
                }
                catch (Exception ex)
                {
                    result.ProcessesFailed.Add(pid);
                    result.Errors.Add($"Process {pid}: {ex.Message}");
                    _diagnostics.Error("RecoveryService", $"Failed to stop process {pid}", exception: ex);
                }
            }

            lock (_lock)
            {
                _ownedProcessIds.Clear();
            }
        }

        private async Task RemoveOwnedFirewallRulesAsync(RecoveryResult result)
        {
            string[] rules;
            lock (_lock)
            {
                rules = _ownedFirewallRules.ToArray();
            }

            foreach (var rule in rules)
            {
                try
                {
                    var (deleted, _) = await RunNetshAsync($"advfirewall firewall delete rule name=\"{rule}\"");
                    if (deleted)
                    {
                        result.FirewallRulesRemoved.Add(rule);
                        _diagnostics.Info("RecoveryService", $"Removed firewall rule: {rule}");
                    }
                    else
                    {
                        result.FirewallRulesFailed.Add(rule);
                        result.Errors.Add($"Failed to remove rule: {rule}");
                        _diagnostics.Warning("RecoveryService", $"Firewall rule removal may have failed: {rule}");
                    }
                }
                catch (Exception ex)
                {
                    result.FirewallRulesFailed.Add(rule);
                    result.Errors.Add($"Rule {rule}: {ex.Message}");
                    _diagnostics.Error("RecoveryService", $"Exception removing rule {rule}", exception: ex);
                }
            }

            lock (_lock)
            {
                _ownedFirewallRules.Clear();
            }
        }

        private async Task VerifyNetworkStackAsync(RecoveryResult result)
        {
            try
            {
                // Check for any remaining rules with our patterns
                var (_, checkResult) = await RunNetshAsync("advfirewall firewall show rule name=\"NetworkSimulator_*\" verbose");
                if (checkResult.Contains("No rules match"))
                {
                    result.VerificationPassed = true;
                    _diagnostics.Info("RecoveryService", "Network stack verification passed - no orphaned rules found");
                }
                else
                {
                    result.VerificationPassed = false;
                    result.Errors.Add("Verification failed: orphaned firewall rules still present");
                    _diagnostics.Error("RecoveryService", "Network stack verification FAILED - orphaned rules detected");
                }
            }
            catch (Exception ex)
            {
                result.VerificationPassed = false;
                result.Errors.Add($"Verification error: {ex.Message}");
                _diagnostics.Error("RecoveryService", "Network stack verification error", exception: ex);
            }
        }

        private async Task<(bool Success, string Output)> RunNetshAsync(string arguments)
        {
            return await Task.Run(() =>
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "netsh.exe",
                        Arguments = arguments,
                        UseShellExecute = false, // Need to capture output
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };

                    using var process = Process.Start(psi);
                    if (process == null) return (false, "");

                    var output = process.StandardOutput.ReadToEnd();
                    var error = process.StandardError.ReadToEnd();
                    var exited = process.WaitForExit(10000);

                    var success = exited && process.ExitCode == 0 && (output.Contains("Ok.") || output.Contains("The command completed successfully"));
                    return (success, output + error);
                }
                catch (Exception ex)
                {
                    _diagnostics.Warning("RecoveryService", $"RunNetshAsync error: {ex.Message}");
                    return (false, "");
                }
            });
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _diagnostics.Info("RecoveryService", "Disposed");
        }
    }

    /// <summary>
    /// Result of a recovery operation.
    /// </summary>
    public sealed class RecoveryResult
    {
        public DateTime StartedAt { get; set; }
        public DateTime CompletedAt { get; set; }
        public TimeSpan Duration { get; set; }
        public bool Success { get; set; }
        public bool VerificationPassed { get; set; }
        public List<int> ProcessesStopped { get; } = new();
        public List<int> ProcessesFailed { get; } = new();
        public List<string> FirewallRulesRemoved { get; } = new();
        public List<string> FirewallRulesFailed { get; } = new();
        public List<string> Errors { get; } = new();

        public string GetSummary()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"Recovery {(Success ? "SUCCESS" : "FAILED")}");
            sb.AppendLine($"Duration: {Duration.TotalSeconds:F1}s");
            sb.AppendLine($"Processes stopped: {ProcessesStopped.Count}");
            sb.AppendLine($"Processes failed: {ProcessesFailed.Count}");
            sb.AppendLine($"Firewall rules removed: {FirewallRulesRemoved.Count}");
            sb.AppendLine($"Firewall rules failed: {FirewallRulesFailed.Count}");
            sb.AppendLine($"Verification: {(VerificationPassed ? "PASSED" : "FAILED")}");

            if (Errors.Count > 0)
            {
                sb.AppendLine("Errors:");
                foreach (var e in Errors) sb.AppendLine($"  - {e}");
            }

            return sb.ToString();
        }
    }

    /// <summary>
    /// Result of orphaned rule cleanup.
    /// </summary>
    public sealed class CleanupResult
    {
        public List<string> RemovedPatterns { get; } = new();
        public List<string> FailedPatterns { get; } = new();
        public List<string> Errors { get; } = new();
        public bool Success { get; set; }
    }
}