using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using NetworkConditionSimulator.Models;
using NetworkConditionSimulator.Services;
using VerificationState = NetworkConditionSimulator.Services.VerificationState;

namespace NetworkConditionSimulator
{
    public partial class MainForm : Form
    {
        // Core services
        private readonly DiagnosticService _diagnostics;
        private readonly RecoveryService _recovery;
        private readonly ApplicationState _appState;
        private readonly bool _isAdmin;

        // Network adapter management
        private NetworkAdapterInfo? _selectedAdapter;
        private readonly List<NetworkAdapterInfo> _adapters = new();

        // Simulators
        private WinDivertSimulator? _windivertSimulator;
        private LocalSimulationService? _localSimulator;

        // Active configuration - defaults to isolated local simulation
        private SimulationConfiguration _activeConfig = SimulationConfiguration.CreateDefaultLocal();

        // Monitoring
        private System.Windows.Forms.Timer? _monitorTimer;
        private System.Windows.Forms.Timer? _uiUpdateTimer;
        private long _lastBytesSent = 0;
        private long _lastBytesReceived = 0;
        private DateTime _lastMonitorTime = DateTime.Now;

        // UI state tracking
        private bool _suppressUIEvents = false;

        public MainForm(bool isAdmin, DiagnosticService diagnostics)
        {
            _isAdmin = isAdmin;
            _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            _recovery = new RecoveryService(_diagnostics);
            _appState = new ApplicationState();

            InitializeComponent();

            // Clean up any orphaned firewall rules from previous runs
            _ = Task.Run(async () => await _recovery.CleanupOrphanedRulesAsync());

            InitializeNetworkAdapters();
            InitializeMonitoring();
            InitializeUIUpdateTimer();
            InitializeSimulators();
            BindStateEvents();
            UpdateUIFromState();
            LoadResearchNotes();

            _diagnostics.Info("MainForm", "MainForm initialized", new { IsAdmin = _isAdmin, Backend = _activeConfig.Backend });
        }

        #region Initialization

        private void InitializeNetworkAdapters()
        {
            try
            {
                var query = new SelectQuery("Win32_NetworkAdapter", "PhysicalAdapter = true AND NetEnabled = true");
                using var searcher = new ManagementObjectSearcher(query);

                foreach (ManagementObject obj in searcher.Get())
                {
                    var adapter = new NetworkAdapterInfo
                    {
                        Name = obj["Name"]?.ToString() ?? "Unknown",
                        Description = obj["Description"]?.ToString() ?? "",
                        DeviceId = obj["DeviceID"]?.ToString() ?? "",
                        MacAddress = obj["MACAddress"]?.ToString() ?? "",
                        Speed = obj["Speed"] != null ? Convert.ToInt64(obj["Speed"]) : 0,
                        NetConnectionId = obj["NetConnectionID"]?.ToString() ?? ""
                    };

                    var ipQuery = new SelectQuery("Win32_NetworkAdapterConfiguration", $"Index = {obj["Index"]}");
                    using var ipSearcher = new ManagementObjectSearcher(ipQuery);
                    foreach (ManagementObject ipObj in ipSearcher.Get())
                    {
                        if (ipObj["IPAddress"] is string[] ips && ips.Length > 0)
                        {
                            adapter.IPAddresses = ips;
                            break;
                        }
                    }

                    _adapters.Add(adapter);
                    cboAdapter.Items.Add($"{adapter.NetConnectionId} ({adapter.Description}) - {adapter.MacAddress}");
                }

                if (cboAdapter.Items.Count > 0)
                    cboAdapter.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                _diagnostics.Error("MainForm", "Error enumerating adapters", exception: ex);
                LogMessage($"Error enumerating adapters: {ex.Message}", LogLevel.Error);
            }
        }

        private void InitializeMonitoring()
        {
            _monitorTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _monitorTimer.Tick += MonitorTimer_Tick;
        }

        private void InitializeUIUpdateTimer()
        {
            _uiUpdateTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _uiUpdateTimer.Tick += UiUpdateTimer_Tick;
            _uiUpdateTimer.Start();
        }

        private void InitializeSimulators()
        {
            // Local simulation is always available (default, no admin required)
            try
            {
                _localSimulator = new LocalSimulationService(_diagnostics, _activeConfig.LocalSimulation, _activeConfig);
                _localSimulator.LogMessage += (s, msg) => LogMessage(msg, LogLevel.Info);
                _localSimulator.StatsUpdated += (s, stats) => UpdateLocalSimStats(stats);
                _diagnostics.Info("MainForm", "Local simulation service initialized");
            }
            catch (Exception ex)
            {
                _diagnostics.Error("MainForm", "Local simulation init failed", exception: ex);
                LogMessage($"Local simulation init failed: {ex.Message}", LogLevel.Error);
            }

            // WinDivert simulator - only initialize if admin AND binaries present
            // This backend requires explicit opt-in and is NOT available by default
            if (_isAdmin)
            {
                try
                {
                    string basePath = Path.GetDirectoryName(Application.ExecutablePath) ?? "";
                    string dllPath = Path.Combine(basePath, "WinDivert.dll");
                    string sysPath = Path.Combine(basePath, "WinDivert64.sys");

                    if (File.Exists(dllPath) && File.Exists(sysPath))
                    {
                        _windivertSimulator = new WinDivertSimulator();
                        _windivertSimulator.OnLog += msg => LogMessage(msg, LogLevel.Info);
                        _diagnostics.Info("MainForm", "WinDivert simulator initialized (binaries found)");
                    }
                    else
                    {
                        _diagnostics.Info("MainForm", "WinDivert binaries not found - backend unavailable");
                        LogMessage("WinDivert backend unavailable: WinDivert.dll/WinDivert64.sys not found in application directory", LogLevel.Info);
                    }
                }
                catch (Exception ex)
                {
                    _diagnostics.Warning("MainForm", "WinDivert init failed", exception: ex);
                    LogMessage($"WinDivert init failed: {ex.Message}", LogLevel.Warning);
                    _windivertSimulator = null;
                }
            }
            else
            {
                _diagnostics.Info("MainForm", "Running without admin - WinDivert backend unavailable");
            }
        }

        private void BindStateEvents()
        {
            _appState.StateChanged += (s, e) =>
            {
                _diagnostics.Info("MainForm", $"State changed: {e.PreviousState} -> {e.NewState}");
                InvokeIfRequired(() => UpdateUIFromState());
            };

            _appState.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName is nameof(ApplicationState.CanStart) or nameof(ApplicationState.CanStop) or nameof(ApplicationState.CanEmergencyRestore))
                {
                    InvokeIfRequired(() => UpdateUIFromState());
                }
            };
        }

        private void LoadResearchNotes()
        {
            try
            {
                var baseDir = System.IO.Path.GetDirectoryName(Application.ExecutablePath) ?? Environment.CurrentDirectory;
                string notesPath = System.IO.Path.Combine(baseDir, "ResearchNotes.md");

                if (System.IO.File.Exists(notesPath))
                {
                    txtInfo.Text = System.IO.File.ReadAllText(notesPath);
                }
                else
                {
                    txtInfo.Text = "ResearchNotes.md not found in application directory.";
                }
            }
            catch
            {
                txtInfo.Text = "Could not load research notes.";
            }
        }

        #endregion

        #region Event Handlers

        private void cboAdapter_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_suppressUIEvents) return;
            if (cboAdapter.SelectedIndex >= 0 && cboAdapter.SelectedIndex < _adapters.Count)
            {
                _selectedAdapter = _adapters[cboAdapter.SelectedIndex];
                LogMessage($"Selected adapter: {_selectedAdapter.NetConnectionId} ({_selectedAdapter.Description})");
                UpdateAdapterInfoDisplay();
            }
        }

        private void btnDetectPorts_Click(object sender, EventArgs e)
        {
            // Game port detection removed - local simulation does not target external processes
            LogMessage("Port detection disabled - local simulation uses isolated localhost ports only", LogLevel.Info);
        }

        private async void btnStart_Click(object sender, EventArgs e)
        {
            if (!_appState.TryStart("Validating configuration..."))
            {
                LogMessage("Cannot start: invalid state transition", LogLevel.Warning);
                return;
            }

            try
            {
                // Validate adapter selection for system-wide backends
                if (_activeConfig.Backend != SimulationBackend.LocalSimulation && _selectedAdapter == null)
                {
                    _appState.Fail(new InvalidOperationException("No adapter selected"), "Adapter selection required for system-wide backend");
                    ShowError("No Adapter Selected", "Please select a network adapter for system-wide simulation.");
                    return;
                }

                // Get and validate configuration
                var config = GetConfigurationFromUI();
                var validation = ConfigurationValidator.Validate(config);
                if (!validation.IsValid)
                {
                    _appState.Fail(new ValidationException(validation.GetDisplayMessage()), "Configuration validation failed");
                    ShowError("Invalid Configuration", validation.GetDisplayMessage());
                    return;
                }

                _diagnostics.Info("MainForm", "Configuration validated", new { Backend = config.Backend, Latency = config.LatencyMs });
                _diagnostics.Info("MainForm", "Starting simulation backend");

                bool started = false;

                switch (config.Backend)
                {
                    case SimulationBackend.LocalSimulation:
                        started = await StartLocalSimulation(config);
                        break;

                    case SimulationBackend.WinDivert:
                        started = await StartWinDivertSimulation(config);
                        break;

                    case SimulationBackend.WindowsFirewall:
                        started = await StartFirewallSimulation(config);
                        break;
                }

                if (started)
                {
                    _activeConfig = config;
                    _appState.ConfirmRunning($"Simulation running ({config.Backend})");
                    _monitorTimer!.Start();
                    LogMessage($"Simulation STARTED ({config.Backend})", LogLevel.Success);
                    LogMessage($"Conditions: Latency={config.LatencyMs}ms, Jitter=±{config.JitterMs}ms, Loss={config.PacketLossPercent}%, Corrupt={config.CorruptionPercent}%, Interrupt={config.InterruptConnection}");
                }
                else
                {
                    _appState.Fail(new InvalidOperationException("Backend start failed"), "Failed to start simulation backend");
                    ShowError("Start Failed", "Failed to start simulation. Check logs for details.");
                }
            }
            catch (Exception ex)
            {
                _diagnostics.Error("MainForm", "Start simulation error", exception: ex);
                _appState.Fail(ex, "Start simulation failed");
                ShowError("Start Failed", ex.Message);
            }
        }

        private async Task<bool> StartLocalSimulation(SimulationConfiguration config)
        {
            if (_localSimulator == null)
            {
                _diagnostics.Error("MainForm", "Local simulator not initialized");
                return false;
            }

            try
            {
                LogMessage("Starting local simulation server...", LogLevel.Info);
                bool result = await _localSimulator.StartAsync();

                if (result)
                {
                    // Simulate a client connection for testing
                    var conn = await _localSimulator.ConnectClientAsync("test_client", config.LocalSimulation.SimulatedServerPort);
                    if (conn != null)
                    {
                        LogMessage("Test client connected to local simulation", LogLevel.Success);
                    }
                }

                return result;
            }
            catch (Exception ex)
            {
                _diagnostics.Error("MainForm", "Local simulation start error", exception: ex);
                LogMessage($"Local simulation error: {ex.Message}", LogLevel.Error);
                return false;
            }
        }

        private async Task<bool> StartWinDivertSimulation(SimulationConfiguration config)
        {
            if (_windivertSimulator == null)
            {
                _diagnostics.Error("MainForm", "WinDivert simulator not initialized");
                LogMessage("WinDivert backend not available. Requires Administrator privileges AND WinDivert binaries in application directory.", LogLevel.Error);
                return false;
            }

            if (!_isAdmin)
            {
                _diagnostics.Error("MainForm", "WinDivert backend requires Administrator");
                LogMessage("WinDivert backend requires Administrator privileges", LogLevel.Error);
                return false;
            }

            await Task.Yield();

            try
            {
                var simConfig = new WinDivertSimulator.SimulatorConfig
                {
                    Filter = config.WinDivertFilter,
                    LatencyMs = config.LatencyMs,
                    JitterMs = config.JitterMs,
                    PacketLossPercent = config.PacketLossPercent,
                    CorruptionPercent = config.CorruptionPercent,
                    InterruptConnection = config.InterruptConnection,
                    InterruptIntervalMs = config.InterruptIntervalMs,
                    InterruptDurationMs = config.InterruptDurationMs,
                    MaxQueueSize = config.MaxQueueSize
                };

                _windivertSimulator.UpdateConfig(simConfig);

                // Verify dependencies before starting
                var depResult = DependencyVerificationService.Verify(SimulationBackend.WinDivert,
                    Path.GetDirectoryName(Application.ExecutablePath) ?? "");

                // WinDivert backend requires Verified state (not just Unverified)
                if (depResult.VerificationState != VerificationState.Verified)
                {
                    _diagnostics.Error("MainForm", $"WinDivert dependency verification state: {depResult.VerificationState}");
                    LogMessage($"WinDivert dependency verification: {depResult.VerificationState}", LogLevel.Error);
                    foreach (var err in depResult.Errors)
                        LogMessage($"  - {err}", LogLevel.Error);
                    foreach (var warn in depResult.Warnings)
                        LogMessage($"  - {warn}", LogLevel.Warning);
                    LogMessage("WinDivert backend requires Verified state (hash-verified binaries). Local simulation is available as alternative.", LogLevel.Error);
                    return false;
                }

                bool result = _windivertSimulator.Start();
                return result;
            }
            catch (Exception ex)
            {
                _diagnostics.Error("MainForm", "WinDivert start error", exception: ex);
                LogMessage($"WinDivert start error: {ex.Message}", LogLevel.Error);
                return false;
            }
        }

        private async Task<bool> StartFirewallSimulation(SimulationConfiguration config)
        {
            if (!_isAdmin)
            {
                LogMessage("Firewall backend requires Administrator privileges", LogLevel.Error);
                return false;
            }

            await Task.Yield();

            try
            {
                if (config.InterruptConnection)
                {
                    bool success = ApplyConnectionInterruption(config);
                    if (success)
                    {
                        LogMessage("Firewall-based simulation STARTED (connection interrupt only)", LogLevel.Success);
                        LogMessage("Note: Firewall mode only supports connection interruption.", LogLevel.Info);
                        return true;
                    }
                }
                else
                {
                    LogMessage("Firewall backend requires connection interruption to be enabled", LogLevel.Warning);
                }
                return false;
            }
            catch (Exception ex)
            {
                _diagnostics.Error("MainForm", "Firewall simulation error", exception: ex);
                return false;
            }
        }

        private void btnStop_Click(object sender, EventArgs e)
        {
            StopSimulation();
        }

        private async void btnEmergencyRestore_Click(object sender, EventArgs e)
        {
            if (!_appState.TryEmergencyRestore("Emergency restore in progress..."))
            {
                LogMessage("Cannot emergency restore: invalid state", LogLevel.Warning);
                return;
            }

            try
            {
                LogMessage("=== EMERGENCY RESTORE INITIATED ===", LogLevel.Warning);
                _diagnostics.Critical("MainForm", "EMERGENCY RESTORE INITIATED");

                var result = await _recovery.EmergencyRecoverAsync();

                // Stop all simulators
                _monitorTimer!.Stop();

                if (_windivertSimulator != null)
                {
                    _windivertSimulator.Stop();
                }

                if (_localSimulator != null)
                {
                    await _localSimulator.StopAsync();
                }

                // Cancel any interruption cycles
                _interruptCts?.Cancel();
                _interruptCts?.Dispose();
                _interruptCts = null;

                if (result.Success)
                {
                    _appState.ConfirmRestored("Emergency restore completed successfully");
                    LogMessage("=== EMERGENCY RESTORE COMPLETED SUCCESSFULLY ===", LogLevel.Success);
                    LogMessage($"Removed {result.FirewallRulesRemoved.Count} firewall rules, stopped {result.ProcessesStopped.Count} processes");
                    ShowInfo("Emergency Restore Complete",
                        $"Network simulation stopped and all changes reverted.\n\n" +
                        $"Firewall rules removed: {result.FirewallRulesRemoved.Count}\n" +
                        $"Processes stopped: {result.ProcessesStopped.Count}\n" +
                        $"Network verification: {(result.VerificationPassed ? "PASSED" : "FAILED")}");
                }
                else
                {
                    _appState.Fail(new InvalidOperationException("Emergency restore verification failed"), "Emergency restore incomplete");
                    LogMessage("=== EMERGENCY RESTORE COMPLETED WITH ERRORS ===", LogLevel.Error);
                    LogMessage($"Failed rules: {result.FirewallRulesFailed.Count}, Failed processes: {result.ProcessesFailed.Count}");
                    foreach (var err in result.Errors)
                        LogMessage($"  - {err}", LogLevel.Error);

                    ShowError("Emergency Restore Incomplete",
                        $"Some changes could not be reverted:\n\n" +
                        string.Join("\n", result.Errors.Take(5)) + "\n\n" +
                        "Check logs for details. You may need to restart your computer.");
                }
            }
            catch (Exception ex)
            {
                _diagnostics.Error("MainForm", "Emergency restore exception", exception: ex);
                _appState.Fail(ex, "Emergency restore exception");
                LogMessage($"=== EMERGENCY RESTORE EXCEPTION: {ex.Message} ===", LogLevel.Error);
                ShowError("Emergency Restore Failed", ex.Message);
            }
        }

        private void btnExportDiagnostics_Click(object sender, EventArgs e)
        {
            try
            {
                var saveDialog = new SaveFileDialog
                {
                    Filter = "JSON Files|*.json|CSV Files|*.csv|Text Files|*.txt|All Files|*.*",
                    DefaultExt = "json",
                    FileName = $"NetworkSimulator_Diagnostics_{DateTime.Now:yyyyMMdd_HHmmss}"
                };

                if (saveDialog.ShowDialog() == DialogResult.OK)
                {
                    var format = saveDialog.FilterIndex switch
                    {
                        1 => ExportFormat.Json,
                        2 => ExportFormat.Csv,
                        3 => ExportFormat.Text,
                        _ => ExportFormat.Json
                    };

                    _ = Task.Run(async () =>
                    {
                        var result = await _diagnostics.ExportAsync(saveDialog.FileName, format);
                        InvokeIfRequired(() =>
                        {
                            if (result.Success)
                            {
                                LogMessage($"Diagnostics exported to {result.ExportPath}", LogLevel.Success);
                                ShowInfo("Export Complete", $"Exported {result.EntryCount} log entries to:\n{result.ExportPath}");
                            }
                            else
                            {
                                LogMessage($"Export failed: {result.Error}", LogLevel.Error);
                                ShowError("Export Failed", result.Error ?? "Unknown error");
                            }
                        });
                    });
                }
            }
            catch (Exception ex)
            {
                _diagnostics.Error("MainForm", "Export diagnostics error", exception: ex);
                ShowError("Export Failed", ex.Message);
            }
        }

        private void MonitorTimer_Tick(object? sender, EventArgs e)
        {
            UpdateNetworkStats();
            UpdateSimulatorStats();
        }

        private void UiUpdateTimer_Tick(object? sender, EventArgs e)
        {
            UpdateUIFromState();
            UpdateResourceIndicators();
        }

        private void chkInterruptConnection_CheckedChanged(object sender, EventArgs e)
        {
            if (_suppressUIEvents) return;
            numInterruptInterval.Enabled = chkInterruptConnection.Checked;
            numInterruptDuration.Enabled = chkInterruptConnection.Checked;
        }

        private void cboBackend_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_suppressUIEvents) return;

            var newBackend = (SimulationBackend)cboBackend.SelectedItem!;
            if (newBackend != _activeConfig.Backend)
            {
                _activeConfig.Backend = newBackend;
                UpdateBackendUI();
                _diagnostics.Info("MainForm", $"Backend changed to {newBackend}");
                LogMessage($"Backend changed to: {newBackend}", LogLevel.Info);
            }
        }

        private void chkUseWinDivert_CheckedChanged(object sender, EventArgs e)
        {
            // Legacy checkbox - map to backend selection
            if (_suppressUIEvents) return;
            _suppressUIEvents = true;
            try
            {
                cboBackend.SelectedItem = chkUseWinDivert.Checked ? SimulationBackend.WinDivert : SimulationBackend.WindowsFirewall;
            }
            finally { _suppressUIEvents = false; }
        }

        private void txtFilter_TextChanged(object sender, EventArgs e)
        {
            if (_suppressUIEvents) return;
            if (_windivertSimulator != null && _appState.IsRunning)
            {
                _windivertSimulator.SetFilter(txtFilter.Text);
            }
            _activeConfig.WinDivertFilter = txtFilter.Text;
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            var currentState = _appState.CurrentState;
            var stateType = currentState.GetType();
            var starting = Enum.Parse(stateType, "Starting");
            var stopping = Enum.Parse(stateType, "Stopping");
            if (_appState.IsRunning || currentState.Equals(starting) || currentState.Equals(stopping))
            {
                var result = MessageBox.Show(
                    "Network simulation is active. Stop and restore before closing?",
                    "Confirm Exit", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);

                if (result == DialogResult.Cancel)
                {
                    e.Cancel = true;
                    return;
                }

                // Always attempt restore on close
                _ = Task.Run(async () =>
                {
                    await _recovery.GracefulRecoverAsync();
                    if (_windivertSimulator != null) _windivertSimulator.Stop();
                    if (_localSimulator != null) await _localSimulator.StopAsync();
                }).WaitAsync(TimeSpan.FromSeconds(10));
            }

            _uiUpdateTimer?.Stop();
            _monitorTimer?.Stop();
            _appState.Dispose();
            _recovery.Dispose();
        }

        #endregion

        #region Network Condition Application (Firewall Fallback)

        private SimulationConfiguration GetConfigurationFromUI()
        {
            return new SimulationConfiguration
            {
                Backend = (SimulationBackend)cboBackend.SelectedItem!,
                LatencyMs = (int)numLatency.Value,
                JitterMs = (int)numJitter.Value,
                PacketLossPercent = (double)numPacketLoss.Value,
                CorruptionPercent = (double)numCorruption.Value,
                InterruptConnection = chkInterruptConnection.Checked,
                InterruptIntervalMs = (int)numInterruptInterval.Value,
                InterruptDurationMs = (int)numInterruptDuration.Value,
                WinDivertFilter = txtFilter.Text,
                MaxQueueSize = 10000,
                OperationTimeoutMs = 5000,
                LocalSimulation = new LocalSimulationConfig
                {
                    Enabled = true,
                    SimulatedServerPort = 7777,
                    AllowedLocalPorts = new[] { 7777, 7778, 7779 },
                    MaxConcurrentConnections = 10,
                    LogAllPackets = false
                }
            };
        }

        private bool ValidateConditions(SimulationConfiguration config)
        {
            var validation = ConfigurationValidator.Validate(config);
            if (!validation.IsValid)
            {
                ShowError("Invalid Configuration", validation.GetDisplayMessage());
                return false;
            }

            // Show warnings
            foreach (var warn in validation.Warnings)
            {
                LogMessage($"Warning: {warn}", LogLevel.Warning);
            }

            return true;
        }

        private CancellationTokenSource? _interruptCts;

        private bool ApplyConnectionInterruption(SimulationConfiguration config)
        {
            try
            {
                string adapterName = _selectedAdapter?.NetConnectionId ?? throw new InvalidOperationException("No adapter selected");
                string ruleNameBlock = "NetworkSimulator_BlockAll";

                _recovery.RegisterFirewallRule(ruleNameBlock);
                _recovery.RegisterFirewallRule(ruleNameBlock + "_In");

                string blockCmd = $"advfirewall firewall add rule name=\"{ruleNameBlock}\" " +
                    $"dir=out action=block interface={adapterName} enable=yes profile=any";

                string blockCmdIn = $"advfirewall firewall add rule name=\"{ruleNameBlock}_In\" " +
                    $"dir=in action=block interface={adapterName} enable=yes profile=any";

                RunNetsh(blockCmd);
                RunNetsh(blockCmdIn);

                _interruptCts = new CancellationTokenSource();
                _ = Task.Run(() => RunInterruptionCycleAsync(config, ruleNameBlock, ruleNameBlock + "_In", _interruptCts.Token));

                return true;
            }
            catch (Exception ex)
            {
                _diagnostics.Error("MainForm", "Connection interruption error", exception: ex);
                LogMessage($"Connection interruption error: {ex.Message}", LogLevel.Error);
                return false;
            }
        }

        private async Task RunInterruptionCycleAsync(SimulationConfiguration config, string ruleOut, string ruleIn, CancellationToken token)
        {
            bool blocked = false;

            try
            {
                while (!token.IsCancellationRequested && config.InterruptConnection)
                {
                    if (!blocked)
                    {
                        RunNetsh($"advfirewall firewall set rule name=\"{ruleOut}\" new enable=yes");
                        RunNetsh($"advfirewall firewall set rule name=\"{ruleIn}\" new enable=yes");
                        blocked = true;
                        InvokeIfRequired(() => LogMessage($"[INTERRUPT] Connection BLOCKED for {config.InterruptDurationMs}ms", LogLevel.Warning));
                    }
                    else
                    {
                        RunNetsh($"advfirewall firewall set rule name=\"{ruleOut}\" new enable=no");
                        RunNetsh($"advfirewall firewall set rule name=\"{ruleIn}\" new enable=no");
                        blocked = false;
                        InvokeIfRequired(() => LogMessage($"[INTERRUPT] Connection RESTORED", LogLevel.Success));
                    }

                    int waitMs = blocked ? config.InterruptDurationMs :
                        (config.InterruptIntervalMs - config.InterruptDurationMs);

                    try
                    {
                        await Task.Delay(waitMs, token);
                    }
                    catch (TaskCanceledException)
                    {
                        break;
                    }
                }
            }
            finally
            {
                if (blocked)
                {
                    RunNetsh($"advfirewall firewall set rule name=\"{ruleOut}\" new enable=no");
                    RunNetsh($"advfirewall firewall set rule name=\"{ruleIn}\" new enable=no");
                }
            }
        }

        private void StopSimulation()
        {
            if (!_appState.TryStop("Stopping simulation..."))
            {
                return;
            }

            try
            {
                _monitorTimer!.Stop();

                // Cancel interruption cycle
                _interruptCts?.Cancel();
                _interruptCts?.Dispose();
                _interruptCts = null;

                if (_windivertSimulator != null)
                {
                    _windivertSimulator.Stop();
                }

                if (_localSimulator != null)
                {
                    _ = _localSimulator.StopAsync();
                }
                else
                {
                    // Firewall fallback cleanup
                    _ = Task.Run(async () => await _recovery.GracefulRecoverAsync());
                }

                _appState.ConfirmStopped("Simulation stopped - network restored");
                LogMessage("Network simulation STOPPED - Network restored", LogLevel.Success);
            }
            catch (Exception ex)
            {
                _diagnostics.Error("MainForm", "Stop simulation error", exception: ex);
                _appState.Fail(ex, "Stop simulation failed");
                LogMessage($"Stop error: {ex.Message}", LogLevel.Error);
            }
        }

        private void EmergencyRestore()
        {
            btnEmergencyRestore_Click(this, EventArgs.Empty);
        }

        private void CleanupOrphanedFirewallRules()
        {
            _ = Task.Run(async () => await _recovery.CleanupOrphanedRulesAsync());
        }

        private void RestoreNetwork()
        {
            _ = Task.Run(async () => await _recovery.GracefulRecoverAsync());
        }

        private string RunNetsh(string arguments)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netsh.exe",
                Arguments = arguments,
                UseShellExecute = true,
                CreateNoWindow = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };

            try
            {
                using var process = Process.Start(psi);
                if (process == null)
                {
                    _diagnostics.Error("MainForm", $"netsh failed to start: {arguments}");
                    return "";
                }
                process.WaitForExit(10000);

                if (process.ExitCode != 0)
                {
                    _diagnostics.Warning("MainForm", $"netsh exit code {process.ExitCode}: {arguments}");
                }
                return "";
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                _diagnostics.Error("MainForm", $"netsh elevation denied: {arguments}");
                return "";
            }
            catch (Exception ex)
            {
                _diagnostics.Error("MainForm", $"netsh exception: {arguments}", exception: ex);
                return "";
            }
        }

        #endregion

        #region Monitoring & UI

        private void UpdateNetworkStats()
        {
            if (_selectedAdapter == null) return;

            try
            {
                var interfaces = NetworkInterface.GetAllNetworkInterfaces();
                var ni = interfaces.FirstOrDefault(i =>
                    !string.IsNullOrEmpty(_selectedAdapter.MacAddress) &&
                    i.GetPhysicalAddress().ToString().Equals(_selectedAdapter.MacAddress, StringComparison.OrdinalIgnoreCase))
                    ?? interfaces.FirstOrDefault(i => i.Name == _selectedAdapter.NetConnectionId ||
                    i.Description == _selectedAdapter.Description);

                if (ni != null)
                {
                    var stats = ni.GetIPv4Statistics();
                    var now = DateTime.Now;
                    var elapsed = (now - _lastMonitorTime).TotalSeconds;

                    if (_lastMonitorTime != default && elapsed > 0)
                    {
                        double sendRate = (stats.BytesSent - _lastBytesSent) / elapsed / 1024;
                        double recvRate = (stats.BytesReceived - _lastBytesReceived) / elapsed / 1024;

                        InvokeIfRequired(() =>
                        {
                            lblUploadRate.Text = $"Upload: {sendRate:F1} KB/s";
                            lblDownloadRate.Text = $"Download: {recvRate:F1} KB/s";
                        });
                    }

                    _lastBytesSent = stats.BytesSent;
                    _lastBytesReceived = stats.BytesReceived;
                    _lastMonitorTime = now;

                    InvokeIfRequired(() =>
                    {
                        lblConnectionStatus.Text = ni.OperationalStatus == OperationalStatus.Up
                            ? "Status: Connected" : "Status: Disconnected";
                        lblConnectionStatus.ForeColor = ni.OperationalStatus == OperationalStatus.Up
                            ? Color.Green : Color.Red;
                    });
                }
            }
            catch (Exception ex)
            {
                _diagnostics.Warning("MainForm", "Monitor error", exception: ex);
            }
        }

        private void UpdateSimulatorStats()
        {
            if (_windivertSimulator == null) return;

            try
            {
                InvokeIfRequired(() =>
                {
                    lblPacketsProcessed.Text = $"Processed: {_windivertSimulator.PacketsProcessed:N0}";
                    lblPacketsDelayed.Text = $"Delayed: {_windivertSimulator.PacketsDelayed:N0}";
                    lblPacketsDropped.Text = $"Dropped: {_windivertSimulator.PacketsDropped:N0}";
                    lblPacketsCorrupted.Text = $"Corrupted: {_windivertSimulator.PacketsCorrupted:N0}";
                    lblBytesProcessed.Text = $"Data: {_windivertSimulator.BytesProcessed / 1024.0 / 1024.0:F2} MB";
                    lblQueueSize.Text = $"Queue: {_windivertSimulator.QueueSize}";
                });
            }
            catch (Exception ex)
            {
                _diagnostics.Warning("MainForm", "UpdateSimulatorStats error", exception: ex);
            }
        }

        private void UpdateLocalSimStats(LocalSimulationStats stats)
        {
            InvokeIfRequired(() =>
            {
                lblPacketsProcessed.Text = $"Processed: {stats.PacketsReceived:N0}";
                lblPacketsDelayed.Text = $"Delayed: {stats.PacketsDelayed:N0}";
                lblPacketsDropped.Text = $"Dropped: {stats.PacketsDropped:N0}";
                lblPacketsCorrupted.Text = $"Corrupted: {stats.PacketsCorrupted:N0}";
                lblBytesProcessed.Text = $"Data: {stats.BytesReceived / 1024.0 / 1024.0:F2} MB";
                lblQueueSize.Text = $"Queue: {stats.OutboundQueueSize + stats.InboundQueueSize}";
                lblConnectionStatus.Text = stats.IsRunning ? "Status: Local Sim Running" : "Status: Local Sim Stopped";
                lblConnectionStatus.ForeColor = stats.IsRunning ? Color.Green : Color.Gray;
            });
        }

        private void UpdateAdapterInfoDisplay()
        {
            if (_selectedAdapter == null) return;

            txtAdapterInfo.Text = $"Name: {_selectedAdapter.Name}\n" +
                $"Description: {_selectedAdapter.Description}\n" +
                $"Connection ID: {_selectedAdapter.NetConnectionId}\n" +
                $"MAC: {_selectedAdapter.MacAddress}\n" +
                $"Speed: {_selectedAdapter.Speed / 1_000_000} Mbps\n" +
                $"IPs: {string.Join(", ", _selectedAdapter.IPAddresses ?? new string[0])}";
        }

        private void UpdateUIFromState()
        {
            bool canStart = _appState.CanStart;
            bool canStop = _appState.CanStop;
            bool canEmergency = _appState.CanEmergencyRestore;
            bool isRunning = _appState.IsRunning;
            bool isLocalSim = _activeConfig.Backend == SimulationBackend.LocalSimulation;

            btnStart.Enabled = canStart && (_selectedAdapter != null || isLocalSim);
            btnStop.Enabled = canStop;
            btnEmergencyRestore.Enabled = canEmergency;

            cboAdapter.Enabled = !isRunning && !isLocalSim;
            grpConditions.Enabled = !isRunning;
            grpWinDivertOptions.Enabled = !isRunning && _activeConfig.Backend == SimulationBackend.WinDivert;
            grpLocalSimulation.Enabled = !isRunning && isLocalSim;

            // Backend-specific enable/disable
            cboBackend.Enabled = !isRunning;
            chkInterruptConnection.Enabled = !isRunning;
            numInterruptInterval.Enabled = !isRunning && chkInterruptConnection.Checked;
            numInterruptDuration.Enabled = !isRunning && chkInterruptConnection.Checked;

            // Status display
            lblSimulationStatus.Text = _appState.CurrentState.ToString().ToUpper();
            var stateType = _appState.CurrentState.GetType();
            var runningVal = Enum.Parse(stateType, "Running");
            var startingVal = Enum.Parse(stateType, "Starting");
            var stoppingVal = Enum.Parse(stateType, "Stopping");
            var recoveringVal = Enum.Parse(stateType, "Recovering");
            var failedVal = Enum.Parse(stateType, "Failed");
            lblSimulationStatus.ForeColor = _appState.CurrentState.Equals(runningVal) ? Color.Red :
                _appState.CurrentState.Equals(startingVal) ? Color.Orange :
                _appState.CurrentState.Equals(stoppingVal) ? Color.Orange :
                _appState.CurrentState.Equals(recoveringVal) ? Color.Red :
                _appState.CurrentState.Equals(failedVal) ? Color.DarkRed : Color.Gray;

            // Backend indicator
            lblBackendStatus.Text = $"Backend: {_activeConfig.Backend}";
            lblBackendStatus.ForeColor = _activeConfig.Backend == SimulationBackend.LocalSimulation ? Color.Green : Color.Blue;

            // Admin indicator
            lblAdminStatus.Text = _isAdmin ? "Admin: YES" : "Admin: NO (Local Sim Only)";
            lblAdminStatus.ForeColor = _isAdmin ? Color.Green : Color.Orange;

            // Driver status
            UpdateDriverStatus();
        }

        private void UpdateDriverStatus()
        {
            if (_activeConfig.Backend == SimulationBackend.WinDivert)
            {
                var depResult = DependencyVerificationService.Verify(SimulationBackend.WinDivert,
                    Path.GetDirectoryName(Application.ExecutablePath) ?? "");

                switch (depResult.VerificationState)
                {
                    case VerificationState.Verified:
                        lblDriverStatus.Text = "Driver: Verified";
                        lblDriverStatus.ForeColor = Color.Green;
                        break;
                    case VerificationState.Unverified:
                        lblDriverStatus.Text = "Driver: Unverified (signed but not hash-verified)";
                        lblDriverStatus.ForeColor = Color.Orange;
                        break;
                    case VerificationState.Failed:
                        lblDriverStatus.Text = "Driver: Verification Failed";
                        lblDriverStatus.ForeColor = Color.Red;
                        break;
                    case VerificationState.Unsupported:
                        lblDriverStatus.Text = "Driver: N/A";
                        lblDriverStatus.ForeColor = Color.Gray;
                        break;
                }
                toolTip.SetToolTip(lblDriverStatus, depResult.GetSummary());
            }
            else if (_activeConfig.Backend == SimulationBackend.LocalSimulation)
            {
                lblDriverStatus.Text = "Driver: N/A (Local Sim - No Driver Required)";
                lblDriverStatus.ForeColor = Color.Green;
                toolTip.SetToolTip(lblDriverStatus, "Local simulation runs entirely in user mode - no kernel driver needed");
            }
            else
            {
                lblDriverStatus.Text = "Driver: N/A (Firewall Backend)";
                lblDriverStatus.ForeColor = Color.Gray;
                toolTip.SetToolTip(lblDriverStatus, "Windows Firewall backend does not use WinDivert driver");
            }
        }

        private void UpdateResourceIndicators()
        {
            var stats = _diagnostics.GetStats();
            lblMemoryUsage.Text = $"Memory: {stats.WorkingSetMB:F1} MB";
            lblThreadCount.Text = $"Threads: {stats.ThreadCount}";
            lblHandleCount.Text = $"Handles: {stats.HandleCount}";

            // Color code memory usage
            if (stats.WorkingSetMB > 500)
                lblMemoryUsage.ForeColor = Color.Red;
            else if (stats.WorkingSetMB > 200)
                lblMemoryUsage.ForeColor = Color.Orange;
            else
                lblMemoryUsage.ForeColor = Color.Green;
        }

        private void UpdateBackendUI()
        {
            var backend = _activeConfig.Backend;
            bool isLocal = backend == SimulationBackend.LocalSimulation;
            bool isWinDivert = backend == SimulationBackend.WinDivert;
            bool isFirewall = backend == SimulationBackend.WindowsFirewall;

            grpWinDivertOptions.Visible = isWinDivert;
            grpLocalSimulation.Visible = isLocal;
            grpFirewallOptions.Visible = isFirewall;

            // Update backend combo
            _suppressUIEvents = true;
            try
            {
                cboBackend.SelectedItem = backend;
            }
            finally { _suppressUIEvents = false; }

            // Legacy checkbox sync
            _suppressUIEvents = true;
            try
            {
                chkUseWinDivert.Checked = isWinDivert;
            }
            finally { _suppressUIEvents = false; }
        }

        private void LogMessage(string message, LogLevel level = LogLevel.Info)
        {
            var timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
            var formatted = $"[{timestamp}] {message}";

            if (txtLog.InvokeRequired)
            {
                txtLog.Invoke(() => LogMessage(message, level));
                return;
            }

            txtLog.AppendText(formatted + Environment.NewLine);
            txtLog.SelectionStart = txtLog.Text.Length;
            txtLog.ScrollToCaret();

            int start = txtLog.Text.Length - formatted.Length - 1;
            txtLog.Select(start, formatted.Length);
            switch (level)
            {
                case LogLevel.Success: txtLog.SelectionColor = Color.LightGreen; break;
                case LogLevel.Warning: txtLog.SelectionColor = Color.Orange; break;
                case LogLevel.Error: txtLog.SelectionColor = Color.Red; break;
                default: txtLog.SelectionColor = Color.White; break;
            }
            txtLog.SelectionLength = 0;

            // Also send to diagnostics
            var diagLevel = level switch
            {
                LogLevel.Success => Services.LogLevel.Info,
                LogLevel.Warning => Services.LogLevel.Warning,
                LogLevel.Error => Services.LogLevel.Error,
                _ => Services.LogLevel.Info
            };
            _diagnostics.Log(diagLevel, "UI", message);
        }

        private void ShowError(string title, string message)
        {
            MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void ShowInfo(string title, string message)
        {
            MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void InvokeIfRequired(Action action)
        {
            if (InvokeRequired)
            {
                BeginInvoke(action);
            }
            else
            {
                action();
            }
        }

        #endregion
    }

    #region Data Classes

    public class NetworkAdapterInfo
    {
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? DeviceId { get; set; }
        public string? MacAddress { get; set; }
        public long Speed { get; set; }
        public string? NetConnectionId { get; set; }
        public string[]? IPAddresses { get; set; }
    }

    public enum LogLevel
    {
        Info,
        Success,
        Warning,
        Error
    }

    #endregion
}