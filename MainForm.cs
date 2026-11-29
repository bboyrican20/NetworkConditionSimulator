using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NetworkConditionSimulator
{
    public partial class MainForm : Form
    {
        // Network adapter management
        private NetworkAdapterInfo? _selectedAdapter;
        private readonly List<NetworkAdapterInfo> _adapters = new();

        // Simulators
        private WinDivertSimulator? _windivertSimulator;
        private bool _useWinDivert = true;

        // Active network conditions
        private bool _isSimulating = false;
        private NetworkConditions _activeConditions = new();

        // For emergency restore (firewall fallback)
        private readonly List<string> _appliedFirewallRules = new();

        // Monitoring
        private System.Windows.Forms.Timer? _monitorTimer;
        private long _lastBytesSent = 0;
        private long _lastBytesReceived = 0;
        private DateTime _lastMonitorTime = DateTime.Now;

        public MainForm()
        {
            InitializeComponent();

            // Clean up any orphaned firewall rules from previous runs
            CleanupOrphanedFirewallRules();

            InitializeNetworkAdapters();
            InitializeMonitoring();
            InitializeWinDivert();
            UpdateUIState();
            LoadResearchNotes();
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
                LogMessage($"Error enumerating adapters: {ex.Message}", LogLevel.Error);
            }
        }

        private void InitializeMonitoring()
        {
            _monitorTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _monitorTimer.Tick += MonitorTimer_Tick;
        }

        private void InitializeWinDivert()
        {
            try
            {
                _windivertSimulator = new WinDivertSimulator();
                _windivertSimulator.OnLog += msg => LogMessage(msg, LogLevel.Info);
                LogMessage("WinDivert simulator initialized", LogLevel.Success);
            }
            catch (Exception ex)
            {
                LogMessage($"WinDivert init failed (will use firewall fallback): {ex.Message}", LogLevel.Warning);
                _useWinDivert = false;
                _windivertSimulator = null;
            }
        }

        private void LoadResearchNotes()
        {
            try
            {
                string notesPath = System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(Application.ExecutablePath),
                    "ResearchNotes.md");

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
            if (cboAdapter.SelectedIndex >= 0 && cboAdapter.SelectedIndex < _adapters.Count)
            {
                _selectedAdapter = _adapters[cboAdapter.SelectedIndex];
                LogMessage($"Selected adapter: {_selectedAdapter.NetConnectionId} ({_selectedAdapter.Description})");
                UpdateAdapterInfoDisplay();

                // Auto-detect game ports
                DetectGamePorts();
            }
        }

        private async void DetectGamePorts()
        {
            try
            {
                LogMessage("Detecting ROB RUN game ports...", LogLevel.Info);
                var result = GamePortDetector.DetectGamePorts("ROB RUN");

                string filter;
                var ports = result.AllPorts;

                if (result.Status == PortDetectionStatus.MultipleProcesses)
                {
                    LogMessage($"WARNING: Multiple processes matched 'ROB RUN': {string.Join(", ", result.MatchedProcesses.Select(p => $"{p.ProcessName} (PID:{p.ProcessId})"))}", LogLevel.Warning);
                    LogMessage("Using ports from first match.", LogLevel.Warning);
                }
                else if (result.Status == PortDetectionStatus.NoProcessFound)
                {
                    LogMessage("No ROB RUN process found. Start the game first for auto-detection.", LogLevel.Warning);
                }
                else if (result.Status == PortDetectionStatus.Error)
                {
                    LogMessage($"Port detection error: {result.ErrorMessage}", LogLevel.Error);
                }

                if (ports.Count > 0)
                {
                    filter = GamePortDetector.BuildFilter(ports, true);
                    LogMessage($"Detected ports: {string.Join(", ", ports)} (Local: [{string.Join(",", result.LocalPorts)}], Remote: [{string.Join(",", result.RemotePorts)}])", LogLevel.Success);
                    LogMessage($"WinDivert filter: {filter}", LogLevel.Info);
                }
                else
                {
                    filter = GamePortDetector.BuildFilter(new List<int>(), true);
                    LogMessage("Using default filter for common game ports (7000-8000).", LogLevel.Info);
                }

                if (_windivertSimulator != null)
                {
                    _windivertSimulator.SetFilter(filter);
                }

                txtFilter.Invoke(() => txtFilter.Text = filter);
            }
            catch (Exception ex)
            {
                LogMessage($"Port detection error: {ex.Message}", LogLevel.Error);
            }
        }

        private void btnDetectPorts_Click(object sender, EventArgs e)
        {
            DetectGamePorts();
        }

        private void btnStart_Click(object sender, EventArgs e)
        {
            if (_selectedAdapter == null)
            {
                MessageBox.Show("Please select a network adapter first.", "No Adapter Selected",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var conditions = GetConditionsFromUI();
            if (!ValidateConditions(conditions))
                return;

            if (_useWinDivert && _windivertSimulator != null)
            {
                if (StartWinDivertSimulation(conditions))
                {
                    _isSimulating = true;
                    _activeConditions = conditions;
                    _monitorTimer.Start();
                    UpdateUIState();
                    LogMessage("WinDivert simulation STARTED", LogLevel.Success);
                    LogMessage($"Conditions: Latency={conditions.LatencyMs}ms, Jitter=±{conditions.JitterMs}ms, " +
                        $"Loss={conditions.PacketLossPercent}%, Corrupt={conditions.CorruptionPercent}%, " +
                        $"Interrupt={conditions.InterruptConnection}");
                }
                else
                {
                    MessageBox.Show("Failed to start WinDivert simulation. Check logs.\n\n" +
                        "Common issues:\n" +
                        "- WinDivert64.sys not installed\n" +
                        "- Not running as Administrator\n" +
                        "- Anti-virus blocking driver\n" +
                        "- Game not running (for port detection)",
                        "Start Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            else
            {
                // Fallback to firewall-based simulation
                if (ApplyNetworkConditions(conditions))
                {
                    _isSimulating = true;
                    _activeConditions = conditions;
                    _monitorTimer.Start();
                    UpdateUIState();
                    LogMessage("Firewall-based simulation STARTED (limited capabilities)", LogLevel.Success);
                    LogMessage("Note: Firewall mode only supports connection interruption. For latency/jitter/loss, install WinDivert.");
                }
                else
                {
                    MessageBox.Show("Failed to apply network conditions. Check logs for details.",
                        "Application Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private bool StartWinDivertSimulation(NetworkConditions conditions)
        {
            try
            {
                var config = new WinDivertSimulator.SimulatorConfig
                {
                    Filter = txtFilter.Text,
                    LatencyMs = conditions.LatencyMs,
                    JitterMs = conditions.JitterMs,
                    PacketLossPercent = conditions.PacketLossPercent,
                    CorruptionPercent = conditions.CorruptionPercent,
                    InterruptConnection = conditions.InterruptConnection,
                    InterruptIntervalMs = conditions.InterruptIntervalMs,
                    InterruptDurationMs = conditions.InterruptDurationMs
                };

                _windivertSimulator.UpdateConfig(config);
                return _windivertSimulator.Start();
            }
            catch (Exception ex)
            {
                LogMessage($"WinDivert start error: {ex.Message}", LogLevel.Error);
                return false;
            }
        }

        private void btnStop_Click(object sender, EventArgs e)
        {
            StopSimulation();
        }

        private void btnEmergencyRestore_Click(object sender, EventArgs e)
        {
            EmergencyRestore();
        }

        private void MonitorTimer_Tick(object sender, EventArgs e)
        {
            UpdateNetworkStats();
            UpdateSimulatorStats();
        }

        private void chkInterruptConnection_CheckedChanged(object sender, EventArgs e)
        {
            numInterruptInterval.Enabled = chkInterruptConnection.Checked;
            numInterruptDuration.Enabled = chkInterruptConnection.Checked;
        }

        private void chkUseWinDivert_CheckedChanged(object sender, EventArgs e)
        {
            _useWinDivert = chkUseWinDivert.Checked;
            grpWinDivertOptions.Enabled = _useWinDivert;
            LogMessage($"Simulator backend: {(_useWinDivert ? "WinDivert (full features)" : "Firewall (interrupt only)")}", LogLevel.Info);
        }

        private void txtFilter_TextChanged(object sender, EventArgs e)
        {
            if (_windivertSimulator != null && _isSimulating)
            {
                _windivertSimulator.SetFilter(txtFilter.Text);
            }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_isSimulating)
            {
                var result = MessageBox.Show(
                    "Network simulation is active. Stop and restore before closing?",
                    "Confirm Exit", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);

                if (result == DialogResult.Cancel)
                {
                    e.Cancel = true;
                    return;
                }
                // Always restore on close (Yes or No) - No just skips the prompt but still cleans up
                EmergencyRestore();
            }
        }

        #endregion

        #region Network Condition Application (Firewall Fallback)

        private NetworkConditions GetConditionsFromUI()
        {
            return new NetworkConditions
            {
                LatencyMs = (int)numLatency.Value,
                JitterMs = (int)numJitter.Value,
                PacketLossPercent = (double)numPacketLoss.Value,
                CorruptionPercent = (double)numCorruption.Value,
                InterruptConnection = chkInterruptConnection.Checked,
                InterruptIntervalMs = (int)numInterruptInterval.Value,
                InterruptDurationMs = (int)numInterruptDuration.Value
            };
        }

        private bool ValidateConditions(NetworkConditions conditions)
        {
            if (conditions.LatencyMs < 0 || conditions.LatencyMs > 5000)
            {
                MessageBox.Show("Latency must be between 0 and 5000 ms.", "Invalid Value",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            if (conditions.JitterMs < 0 || conditions.JitterMs > conditions.LatencyMs)
            {
                MessageBox.Show("Jitter must be between 0 and Latency value.", "Invalid Value",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            if (conditions.PacketLossPercent < 0 || conditions.PacketLossPercent > 100)
            {
                MessageBox.Show("Packet loss must be between 0% and 100%.", "Invalid Value",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            if (conditions.CorruptionPercent < 0 || conditions.CorruptionPercent > 100)
            {
                MessageBox.Show("Corruption must be between 0% and 100%.", "Invalid Value",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            if (conditions.InterruptConnection)
            {
                if (conditions.InterruptIntervalMs < 1000 || conditions.InterruptIntervalMs > 300000)
                {
                    MessageBox.Show("Interrupt interval must be between 1 and 300 seconds.", "Invalid Value",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }

                if (conditions.InterruptDurationMs < 100 || conditions.InterruptDurationMs > conditions.InterruptIntervalMs)
                {
                    MessageBox.Show("Interrupt duration must be between 100ms and the interval value.", "Invalid Value",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
            }

            return true;
        }

        private bool ApplyNetworkConditions(NetworkConditions conditions)
        {
            bool success = true;

            try
            {
                if (conditions.InterruptConnection)
                {
                    success &= ApplyConnectionInterruption(conditions);
                }

                if (conditions.LatencyMs > 0 || conditions.JitterMs > 0 || conditions.PacketLossPercent > 0 || conditions.CorruptionPercent > 0)
                {
                    LogMessage("WARNING: Firewall mode cannot simulate latency, jitter, packet loss, or corruption.", LogLevel.Warning);
                    LogMessage("Install WinDivert for full feature support.", LogLevel.Warning);
                }

                return success;
            }
            catch (Exception ex)
            {
                LogMessage($"Error applying conditions: {ex.Message}", LogLevel.Error);
                return false;
            }
        }

        private CancellationTokenSource? _interruptCts;

        private bool ApplyConnectionInterruption(NetworkConditions conditions)
        {
            try
            {
                string adapterName = _selectedAdapter.NetConnectionId;
                string ruleNameBlock = "NetworkSimulator_BlockAll";

                string blockCmd = $"advfirewall firewall add rule name=\"{ruleNameBlock}\" " +
                    $"dir=out action=block interface={adapterName} enable=yes profile=any";

                string blockCmdIn = $"advfirewall firewall add rule name=\"{ruleNameBlock}_In\" " +
                    $"dir=in action=block interface={adapterName} enable=yes profile=any";

                RunNetsh(blockCmd);
                RunNetsh(blockCmdIn);
                _appliedFirewallRules.Add(ruleNameBlock);
                _appliedFirewallRules.Add(ruleNameBlock + "_In");

                _interruptCts = new CancellationTokenSource();
                _ = Task.Run(() => RunInterruptionCycleAsync(conditions, ruleNameBlock, ruleNameBlock + "_In", _interruptCts.Token));

                return true;
            }
            catch (Exception ex)
            {
                LogMessage($"Connection interruption error: {ex.Message}", LogLevel.Error);
                return false;
            }
        }

        private async Task RunInterruptionCycleAsync(NetworkConditions conditions, string ruleOut, string ruleIn, CancellationToken token)
        {
            bool blocked = false;

            try
            {
                while (!token.IsCancellationRequested && conditions.InterruptConnection)
                {
                    if (!blocked)
                    {
                        RunNetsh($"advfirewall firewall set rule name=\"{ruleOut}\" new enable=yes");
                        RunNetsh($"advfirewall firewall set rule name=\"{ruleIn}\" new enable=yes");
                        blocked = true;
                        this.Invoke(() => LogMessage($"[INTERRUPT] Connection BLOCKED for {conditions.InterruptDurationMs}ms", LogLevel.Warning));
                    }
                    else
                    {
                        RunNetsh($"advfirewall firewall set rule name=\"{ruleOut}\" new enable=no");
                        RunNetsh($"advfirewall firewall set rule name=\"{ruleIn}\" new enable=no");
                        blocked = false;
                        this.Invoke(() => LogMessage($"[INTERRUPT] Connection RESTORED", LogLevel.Success));
                    }

                    int waitMs = blocked ? conditions.InterruptDurationMs :
                        (conditions.InterruptIntervalMs - conditions.InterruptDurationMs);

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
            if (!_isSimulating) return;

            _isSimulating = false;
            _monitorTimer.Stop();

            // Cancel interruption cycle
            _interruptCts?.Cancel();
            _interruptCts?.Dispose();
            _interruptCts = null;

            if (_useWinDivert && _windivertSimulator != null)
            {
                _windivertSimulator.Stop();
            }
            else
            {
                RestoreNetwork();
            }

            UpdateUIState();
            LogMessage("Network simulation STOPPED - Network restored", LogLevel.Success);
        }

        private void EmergencyRestore()
        {
            LogMessage("=== EMERGENCY RESTORE INITIATED ===", LogLevel.Warning);

            _isSimulating = false;
            _monitorTimer.Stop();

            // Cancel interruption cycle
            _interruptCts?.Cancel();
            _interruptCts?.Dispose();
            _interruptCts = null;

            if (_windivertSimulator != null)
            {
                _windivertSimulator.Stop();
            }

            RestoreNetwork();

            // Also clean up any firewall rules that might have been created with known patterns
            CleanupOrphanedFirewallRules();

            LogMessage("=== EMERGENCY RESTORE COMPLETE ===", LogLevel.Success);
            MessageBox.Show(
                "Network simulation stopped and firewall rules removed.\n\n" +
                "If network issues persist, restart your computer or run:\n" +
                "  netsh winsock reset\n" +
                "  netsh interface ipv4 reset\n" +
                "(requires reboot)",
                "Emergency Restore Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);

            UpdateUIState();
        }

        private void CleanupOrphanedFirewallRules()
        {
            // Remove any rules matching our naming pattern
            var rulePatterns = new[]
            {
                "NetworkSimulator_BlockAll*",
                "NetworkSimulator_AllowAll*"
            };

            foreach (var pattern in rulePatterns)
            {
                try
                {
                    RunNetsh($"advfirewall firewall delete rule name=\"{pattern}\"");
                }
                catch { }
            }
        }

        private void RestoreNetwork()
        {
            foreach (string ruleName in _appliedFirewallRules)
            {
                try
                {
                    RunNetsh($"advfirewall firewall delete rule name=\"{ruleName}\"");
                }
                catch { }
            }
            _appliedFirewallRules.Clear();
        }

        private string RunNetsh(string arguments)
        {
            // Must use UseShellExecute=true for Verb="runas" to work
            var psi = new ProcessStartInfo
            {
                FileName = "netsh.exe",
                Arguments = arguments,
                UseShellExecute = true,  // Required for elevation
                CreateNoWindow = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };

            try
            {
                using var process = Process.Start(psi);
                if (process == null)
                {
                    LogMessage($"netsh {arguments} -> Failed to start process (elevation denied?)", LogLevel.Error);
                    return "";
                }
                process.WaitForExit(10000);

                // With UseShellExecute=true, we can't capture output directly
                // Check exit code via a separate non-elevated query if needed
                if (process.ExitCode != 0)
                {
                    LogMessage($"netsh {arguments} -> Exit code: {process.ExitCode} (may require admin)", LogLevel.Warning);
                }
                return "";
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED (UAC denied)
            {
                LogMessage($"netsh {arguments} -> Elevation denied by user (UAC)", LogLevel.Error);
                return "";
            }
            catch (Exception ex)
            {
                LogMessage($"netsh {arguments} -> Exception: {ex.Message}", LogLevel.Error);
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
                // Match by MAC address (most reliable) then fall back to name/description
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

                        lblUploadRate.Invoke(() => lblUploadRate.Text = $"Upload: {sendRate:F1} KB/s");
                        lblDownloadRate.Invoke(() => lblDownloadRate.Text = $"Download: {recvRate:F1} KB/s");
                    }

                    _lastBytesSent = stats.BytesSent;
                    _lastBytesReceived = stats.BytesReceived;
                    _lastMonitorTime = now;

                    lblConnectionStatus.Invoke(() =>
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
                LogMessage($"Monitor error: {ex.Message}", LogLevel.Error);
            }
        }

        private void UpdateSimulatorStats()
        {
            if (_windivertSimulator == null) return;

            try
            {
                lblPacketsProcessed.Invoke(() =>
                    lblPacketsProcessed.Text = $"Processed: {_windivertSimulator.PacketsProcessed:N0}");
                lblPacketsDelayed.Invoke(() =>
                    lblPacketsDelayed.Text = $"Delayed: {_windivertSimulator.PacketsDelayed:N0}");
                lblPacketsDropped.Invoke(() =>
                    lblPacketsDropped.Text = $"Dropped: {_windivertSimulator.PacketsDropped:N0}");
                lblPacketsCorrupted.Invoke(() =>
                    lblPacketsCorrupted.Text = $"Corrupted: {_windivertSimulator.PacketsCorrupted:N0}");
                lblBytesProcessed.Invoke(() =>
                    lblBytesProcessed.Text = $"Data: {_windivertSimulator.BytesProcessed / 1024.0 / 1024.0:F2} MB");
                lblQueueSize.Invoke(() =>
                    lblQueueSize.Text = $"Queue: {_windivertSimulator.QueueSize}");
            }
            catch { }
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

        private void UpdateUIState()
        {
            bool simulating = _isSimulating;

            btnStart.Enabled = !simulating && _selectedAdapter != null;
            btnStop.Enabled = simulating;
            btnEmergencyRestore.Enabled = simulating;

            cboAdapter.Enabled = !simulating;
            grpConditions.Enabled = !simulating;
            grpWinDivertOptions.Enabled = !simulating && _useWinDivert;

            lblSimulationStatus.Text = simulating ? "SIMULATION ACTIVE" : "IDLE";
            lblSimulationStatus.ForeColor = simulating ? Color.Red : Color.Gray;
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

    public class NetworkConditions
    {
        public int LatencyMs { get; set; } = 0;
        public int JitterMs { get; set; } = 0;
        public double PacketLossPercent { get; set; } = 0;
        public double CorruptionPercent { get; set; } = 0;
        public bool InterruptConnection { get; set; } = false;
        public int InterruptIntervalMs { get; set; } = 5000;
        public int InterruptDurationMs { get; set; } = 500;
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