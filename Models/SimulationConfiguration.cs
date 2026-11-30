using System;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace NetworkConditionSimulator.Models
{
    /// <summary>
    /// Centralized configuration model for network simulation parameters.
    /// Supports both local isolated simulation and WinDivert-based system-wide simulation.
    /// Local simulation is the default safe mode.
    /// </summary>
    public sealed class SimulationConfiguration
    {
        // Latency settings
        [Range(0, 5000, ErrorMessage = "Latency must be between 0 and 5000 ms")]
        public int LatencyMs { get; set; } = 0;

        [Range(0, 5000, ErrorMessage = "Jitter must be between 0 and 5000 ms")]
        public int JitterMs { get; set; } = 0;

        // Packet manipulation settings (WinDivert only - local sim ignores)
        [Range(0, 100, ErrorMessage = "Packet loss must be between 0% and 100%")]
        public double PacketLossPercent { get; set; } = 0;

        [Range(0, 100, ErrorMessage = "Corruption must be between 0% and 100%")]
        public double CorruptionPercent { get; set; } = 0;

        // Connection interruption settings
        public bool InterruptConnection { get; set; } = false;

        [Range(1000, 300000, ErrorMessage = "Interrupt interval must be between 1 and 300 seconds")]
        public int InterruptIntervalMs { get; set; } = 5000;

        [Range(100, 300000, ErrorMessage = "Interrupt duration must be between 100ms and the interval value")]
        public int InterruptDurationMs { get; set; } = 500;

        // Backend selection
        public SimulationBackend Backend { get; set; } = SimulationBackend.LocalSimulation;

        // WinDivert-specific filter (ignored in local simulation)
        public string WinDivertFilter { get; set; } = "(outbound || inbound) && (tcp.Port >= 7000 && tcp.Port <= 8000 || udp.Port >= 52000 && udp.Port <= 55000 || udp.Port >= 54292 && udp.Port <= 54320)";

        // Local simulation settings
        public LocalSimulationConfig LocalSimulation { get; set; } = new LocalSimulationConfig();

        // Resource limits
        [Range(100, 100000, ErrorMessage = "Max queue size must be between 100 and 100000")]
        public int MaxQueueSize { get; set; } = 10000;

        [Range(1000, 60000, ErrorMessage = "Operation timeout must be between 1 and 60 seconds")]
        public int OperationTimeoutMs { get; set; } = 5000;

        /// <summary>
        /// Validates the entire configuration, throwing on first error.
        /// </summary>
        public void Validate()
        {
            var context = new ValidationContext(this);
            Validator.ValidateObject(this, context, validateAllProperties: true);

            // Cross-field validation
            if (JitterMs > LatencyMs && LatencyMs > 0)
            {
                throw new ValidationException("Jitter cannot exceed latency when latency is configured");
            }

            if (InterruptConnection)
            {
                if (InterruptDurationMs >= InterruptIntervalMs)
                {
                    throw new ValidationException("Interrupt duration must be less than interrupt interval");
                }
            }

            LocalSimulation.Validate();
        }

        /// <summary>
        /// Creates a safe default configuration for local simulation.
        /// </summary>
        public static SimulationConfiguration CreateDefaultLocal()
        {
            return new SimulationConfiguration
            {
                Backend = SimulationBackend.LocalSimulation,
                LatencyMs = 100,
                JitterMs = 20,
                PacketLossPercent = 1.0,
                InterruptConnection = false,
                LocalSimulation = new LocalSimulationConfig
                {
                    Enabled = true,
                    SimulatedServerPort = 7777,
                    AllowedLocalPorts = new[] { 7777, 7778, 7779 },
                    MaxConcurrentConnections = 10
                }
            };
        }

        /// <summary>
        /// Creates a configuration for WinDivert backend (requires admin).
        /// </summary>
        public static SimulationConfiguration CreateWinDivert(string filter = "")
        {
            return new SimulationConfiguration
            {
                Backend = SimulationBackend.WinDivert,
                WinDivertFilter = string.IsNullOrWhiteSpace(filter)
                    ? "(outbound || inbound) && (tcp.Port >= 7000 && tcp.Port <= 8000 || udp.Port >= 52000 && udp.Port <= 55000 || udp.Port >= 54292 && udp.Port <= 54320)"
                    : filter,
                LocalSimulation = new LocalSimulationConfig { Enabled = false }
            };
        }

        /// <summary>
        /// Creates a configuration for firewall-only backend (interrupt only).
        /// </summary>
        public static SimulationConfiguration CreateFirewallOnly()
        {
            return new SimulationConfiguration
            {
                Backend = SimulationBackend.WindowsFirewall,
                InterruptConnection = true,
                InterruptIntervalMs = 5000,
                InterruptDurationMs = 500,
                LocalSimulation = new LocalSimulationConfig { Enabled = false }
            };
        }
    }

    /// <summary>
    /// Available simulation backends.
    /// </summary>
    public enum SimulationBackend
    {
        /// <summary>
        /// Isolated localhost mock client/server - no admin, no driver, no firewall changes.
        /// </summary>
        LocalSimulation,

        /// <summary>
        /// WinDivert kernel driver - full packet manipulation, requires admin and driver.
        /// </summary>
        WinDivert,

        /// <summary>
        /// Windows Firewall rules - connection interruption only, requires admin.
        /// </summary>
        WindowsFirewall
    }

    /// <summary>
    /// Configuration specific to the local isolated simulation backend.
    /// </summary>
    public sealed class LocalSimulationConfig
    {
        public bool Enabled { get; set; } = true;

        [Range(1024, 65535, ErrorMessage = "Server port must be in valid range")]
        public int SimulatedServerPort { get; set; } = 7777;

        public int[] AllowedLocalPorts { get; set; } = new[] { 7777, 7778, 7779 };

        [Range(1, 100, ErrorMessage = "Max concurrent connections must be 1-100")]
        public int MaxConcurrentConnections { get; set; } = 10;

        /// <summary>
        /// Reject external destinations - ALWAYS true for LocalSimulation backend.
        /// Cannot be disabled. Local simulation only binds to 127.0.0.1.
        /// </summary>
        public bool RejectExternalDestinations => true;

        public bool LogAllPackets { get; set; } = false;

        public void Validate()
        {
            if (Enabled)
            {
                if (AllowedLocalPorts == null || AllowedLocalPorts.Length == 0)
                {
                    throw new ValidationException("At least one allowed local port must be configured");
                }

                foreach (var port in AllowedLocalPorts)
                {
                    if (port < 1024 || port > 65535)
                    {
                        throw new ValidationException($"Port {port} is outside valid range (1024-65535)");
                    }
                }

                if (SimulatedServerPort < 1024 || SimulatedServerPort > 65535)
                {
                    throw new ValidationException($"Server port {SimulatedServerPort} is outside valid range");
                }

                if (!AllowedLocalPorts.Contains(SimulatedServerPort))
                {
                    throw new ValidationException("Server port must be in allowed local ports list");
                }
            }
        }
    }
}