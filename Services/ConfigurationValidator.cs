using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Net;
using NetworkConditionSimulator.Models;

namespace NetworkConditionSimulator.Services
{
    /// <summary>
    /// Exception thrown when configuration validation fails.
    /// </summary>
    public sealed class ValidationException : Exception
    {
        public ValidationException(string message) : base(message) { }
        public ValidationException(string message, Exception inner) : base(message, inner) { }
    }
    /// <summary>
    /// Centralized configuration validation service.
    /// Validates all simulation parameters before execution.
    /// </summary>
    public static class ConfigurationValidator
    {
        /// <summary>
        /// Validates a complete simulation configuration.
        /// </summary>
        /// <param name="config">Configuration to validate</param>
        /// <returns>Validation result with details</returns>
        public static ValidationResult Validate(SimulationConfiguration config)
        {
            var result = new ValidationResult();

            if (config == null)
            {
                result.AddError("Configuration cannot be null");
                return result;
            }

            // Validate using data annotations (including nested objects)
            var context = new ValidationContext(config);
            var validationResults = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
            if (!Validator.TryValidateObject(config, context, validationResults, true))
            {
                foreach (var vr in validationResults)
                {
                    result.AddError(vr.ErrorMessage ?? "Validation failed");
                }
            }

            // Also validate nested LocalSimulationConfig with data annotations
            if (config.LocalSimulation != null)
            {
                var localContext = new ValidationContext(config.LocalSimulation);
                var localResults = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
                if (!Validator.TryValidateObject(config.LocalSimulation, localContext, localResults, true))
                {
                    foreach (var vr in localResults)
                    {
                        result.AddError(vr.ErrorMessage ?? "Local simulation validation failed");
                    }
                }
            }

            // Cross-field validations
            ValidateCrossFields(config, result);

            // Backend-specific validations
            ValidateBackendRequirements(config, result);

            // Local simulation validations
            if (config.Backend == SimulationBackend.LocalSimulation)
            {
                ValidateLocalSimulation(config, result);
            }

            // Network destination validations
            ValidateNetworkDestinations(config, result);

            return result;
        }

        /// <summary>
        /// Validates only the local simulation configuration.
        /// </summary>
        public static ValidationResult ValidateLocalSimulation(LocalSimulationConfig config)
        {
            var result = new ValidationResult();

            if (config == null)
            {
                result.AddError("Local simulation config cannot be null");
                return result;
            }

            if (!config.Enabled)
            {
                return result; // Valid - just disabled
            }

            var context = new ValidationContext(config);
            var validationResults = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
            if (!Validator.TryValidateObject(config, context, validationResults, true))
            {
                foreach (var vr in validationResults)
                {
                    result.AddError(vr.ErrorMessage ?? "Local sim validation failed");
                }
            }

            config.Validate(); // This will throw on error, but we catch via data annotations above

            return result;
        }

        /// <summary>
        /// Validates that the configuration only targets authorized local destinations.
        /// </summary>
        public static ValidationResult ValidateAuthorizedDestinations(SimulationConfiguration config)
        {
            var result = new ValidationResult();

            if (config.Backend == SimulationBackend.LocalSimulation)
            {
                if (config.LocalSimulation.RejectExternalDestinations)
                {
                    // Verify WinDivert filter doesn't target external destinations
                    if (!IsFilterLocalOnly(config.WinDivertFilter))
                    {
                        result.AddWarning("WinDivert filter may target external destinations. Local simulation will reject them.");
                    }
                }
            }
            else
            {
                // For system-wide backends, warn about external targeting
                if (!IsFilterLocalOnly(config.WinDivertFilter))
                {
                    result.AddWarning("Filter targets external destinations. Ensure you have authorization for network testing.");
                }
            }

            return result;
        }

        private static void ValidateCrossFields(SimulationConfiguration config, ValidationResult result)
        {
            if (config.JitterMs > config.LatencyMs && config.LatencyMs > 0)
            {
                result.AddError("Jitter cannot exceed base latency when latency is configured");
            }

            if (config.InterruptConnection)
            {
                if (config.InterruptDurationMs >= config.InterruptIntervalMs)
                {
                    result.AddError("Interrupt duration must be less than interrupt interval");
                }

                if (config.InterruptIntervalMs < 1000)
                {
                    result.AddError("Interrupt interval too short (minimum 1000ms)");
                }

                if (config.InterruptDurationMs < 100)
                {
                    result.AddError("Interrupt duration too short (minimum 100ms)");
                }
            }

            // Queue size vs timeout consistency
            if (config.MaxQueueSize > 50000 && config.OperationTimeoutMs < 10000)
            {
                result.AddWarning("Large queue with short timeout may cause packet drops");
            }
        }

        private static void ValidateBackendRequirements(SimulationConfiguration config, ValidationResult result)
        {
            switch (config.Backend)
            {
                case SimulationBackend.WinDivert:
                    // WinDivert requires admin - this is validated at runtime by DependencyVerificationService
                    if (string.IsNullOrWhiteSpace(config.WinDivertFilter))
                    {
                        result.AddError("WinDivert filter cannot be empty");
                    }
                    break;

                case SimulationBackend.WindowsFirewall:
                    if (!config.InterruptConnection)
                    {
                        result.AddWarning("Firewall backend only supports connection interruption. Other conditions will be ignored.");
                    }
                    break;

                case SimulationBackend.LocalSimulation:
                    // Validate LocalSimulationConfig cross-field rules (port ranges, server port in allowed ports, etc.)
                    try
                    {
                        config.LocalSimulation.Validate();
                    }
                    catch (System.ComponentModel.DataAnnotations.ValidationException ex)
                    {
                        result.AddError(ex.Message);
                    }
                    break;
            }
        }

        private static void ValidateLocalSimulation(SimulationConfiguration config, ValidationResult result)
        {
            if (config.LocalSimulation.Enabled)
            {
                if (config.LatencyMs > 10000)
                {
                    result.AddWarning("High latency in local simulation may affect test responsiveness");
                }

                if (config.PacketLossPercent > 50)
                {
                    result.AddWarning("High packet loss in local simulation may prevent connection establishment");
                }

                if (config.MaxQueueSize > 10000)
                {
                    result.AddWarning("Large queue size may consume excessive memory in local simulation");
                }
            }
        }

        private static void ValidateNetworkDestinations(SimulationConfiguration config, ValidationResult result)
        {
            // For local simulation, enforce local-only restriction (mandatory)
            if (config.Backend == SimulationBackend.LocalSimulation)
            {
                // RejectExternalDestinations is always true for LocalSimulation (compile-time enforced)
                var localPorts = config.LocalSimulation.AllowedLocalPorts;
                if (localPorts == null || localPorts.Length == 0)
                {
                    result.AddError("Local simulation requires at least one allowed local port");
                }

                // Verify no external destinations are configured
                if (!IsFilterLocalOnly(config.WinDivertFilter))
                {
                    result.AddWarning("WinDivert filter may target external destinations. Local simulation rejects all non-local traffic.");
                }
            }
            else
            {
                // For system-wide backends, warn about external targeting
                if (!IsFilterLocalOnly(config.WinDivertFilter))
                {
                    result.AddWarning("Filter targets external destinations. Ensure you have authorization for network testing.");
                }
            }
        }

        private static bool IsFilterLocalOnly(string filter)
        {
            if (string.IsNullOrWhiteSpace(filter))
                return true;

            var lower = filter.ToLowerInvariant();

            // Check for explicit external targeting patterns
            var externalPatterns = new[]
            {
                "dstport >", "dstport <", // Port ranges that could include external
                "ip.dst != 127.", "ip.dst != 10.", "ip.dst != 192.168.", "ip.dst != 172.16.",
                "inbound" // Inbound from external
            };

            // Allow local-only patterns
            var localPatterns = new[]
            {
                "127.0.0.1", "localhost", "::1",
                "ip.src == 127.", "ip.dst == 127.",
                "ip.src == 10.", "ip.dst == 10.",
                "ip.src == 192.168.", "ip.dst == 192.168.",
                "ip.src == 172.16.", "ip.dst == 172.16."
            };

            // If filter explicitly references local addresses, it's likely local-only
            foreach (var pattern in localPatterns)
            {
                if (lower.Contains(pattern))
                    return true;
            }

            // If filter has no address restrictions at all, it could target external
            var hasAddressRestriction = lower.Contains("ip.src") || lower.Contains("ip.dst") ||
                                        lower.Contains("tcp.srcport") || lower.Contains("tcp.dstport") ||
                                        lower.Contains("udp.srcport") || lower.Contains("udp.dstport");

            return hasAddressRestriction; // Conservative: if no address restriction, assume could be external
        }
    }

    /// <summary>
    /// Result of a configuration validation.
    /// </summary>
    public sealed class ValidationResult
    {
        private readonly List<string> _errors = new();
        private readonly List<string> _warnings = new();
        private readonly List<string> _infos = new();

        /// <summary>
        /// Whether validation passed (no errors).
        /// </summary>
        public bool IsValid => _errors.Count == 0;

        /// <summary>
        /// All validation errors.
        /// </summary>
        public IReadOnlyList<string> Errors => _errors;

        /// <summary>
        /// All validation warnings.
        /// </summary>
        public IReadOnlyList<string> Warnings => _warnings;

        /// <summary>
        /// All informational messages.
        /// </summary>
        public IReadOnlyList<string> Infos => _infos;

        /// <summary>
        /// Adds an error.
        /// </summary>
        public void AddError(string message)
        {
            _errors.Add(message ?? "Unknown error");
        }

        /// <summary>
        /// Adds a warning.
        /// </summary>
        public void AddWarning(string message)
        {
            _warnings.Add(message ?? "Unknown warning");
        }

        /// <summary>
        /// Adds an informational message.
        /// </summary>
        public void AddInfo(string message)
        {
            _infos.Add(message ?? "Unknown info");
        }

        /// <summary>
        /// Gets a combined message for display.
        /// </summary>
        public string GetDisplayMessage()
        {
            var parts = new List<string>();

            if (_errors.Count > 0)
                parts.Add("ERRORS:\n" + string.Join("\n", _errors.Select(e => "  - " + e)));

            if (_warnings.Count > 0)
                parts.Add("WARNINGS:\n" + string.Join("\n", _warnings.Select(w => "  - " + w)));

            if (_infos.Count > 0)
                parts.Add("INFO:\n" + string.Join("\n", _infos.Select(i => "  - " + i)));

            return parts.Count > 0 ? string.Join("\n\n", parts) : "Valid";
        }

        /// <summary>
        /// Throws if validation failed.
        /// </summary>
        public void ThrowIfInvalid()
        {
            if (!IsValid)
            {
                throw new ValidationException(GetDisplayMessage());
            }
        }
    }
}