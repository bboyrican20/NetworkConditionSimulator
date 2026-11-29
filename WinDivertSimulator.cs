using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace NetworkConditionSimulator
{
    /// <summary>
    /// Advanced network condition simulator using WinDivert for true packet-level manipulation.
    /// Supports: Latency, Jitter, Packet Loss, Packet Corruption, Connection Interruption.
    /// Requires WinDivert.dll and WinDivert64.sys (included in project).
    /// </summary>
    public class WinDivertSimulator : IDisposable
    {
        #region WinDivert P/Invoke

        private const string WINDIVERT_DLL = "WinDivert.dll";

        [Flags]
        private enum WinDivertLayer : uint
        {
            Network = 0,
            NetworkForward = 1,
            Flow = 2,
            Socket = 3,
            Reflection = 4
        }

        [Flags]
        private enum WinDivertFlags : uint
        {
            None = 0,
            Sniff = 1,
            Drop = 2,
            NoChecksum = 4,
            NoZeroChecksum = 8
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDIVERT_ADDRESS
        {
            public WinDivertLayer Layer;
            public uint IfIdx;
            public uint SubIfIdx;
            public ulong Timestamp;
            public uint Direction; // 0=Outbound, 1=Inbound
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDIVERT_DATA
        {
            public IntPtr Buffer;
            public uint Length;
        }

        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        private static extern IntPtr WinDivertOpen(string filter, WinDivertLayer layer, short priority, WinDivertFlags flags);

        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl)]
        private static extern bool WinDivertClose(IntPtr handle);

        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl)]
        private static extern bool WinDivertRecv(IntPtr handle, IntPtr pPacket, uint packetLen, ref WINDIVERT_ADDRESS pAddr, out uint readLen);

        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl)]
        private static extern bool WinDivertSend(IntPtr handle, IntPtr pPacket, uint packetLen, ref WINDIVERT_ADDRESS pAddr, out uint writeLen);

        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl)]
        private static extern bool WinDivertHelperCalcChecksums(IntPtr pPacket, uint packetLen, ref WINDIVERT_ADDRESS pAddr, uint flags);

        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr WinDivertGetErrorString(int error);

        #endregion

        #region Configuration

        public class SimulatorConfig
        {
            public string Filter { get; set; } = "outbound && (tcp.DstPort == 7777 || udp.DstPort == 7777)";
            public int LatencyMs { get; set; } = 0;
            public int JitterMs { get; set; } = 0;
            public double PacketLossPercent { get; set; } = 0;
            public double CorruptionPercent { get; set; } = 0;
            public bool InterruptConnection { get; set; } = false;
            public int InterruptIntervalMs { get; set; } = 5000;
            public int InterruptDurationMs { get; set; } = 500;
            public int MaxQueueSize { get; set; } = 10000;
        }

        #endregion

        #region State

        private readonly SimulatorConfig _config;
        private IntPtr _handle = IntPtr.Zero;
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _processingTask;
        private readonly Task _releaseTask;
        private readonly ConcurrentQueue<DelayedPacket> _delayQueue = new();
        private readonly Random _random = new();
        private volatile bool _isInterrupting = false;
        private DateTime _lastInterruptToggle = DateTime.MinValue;

        // Statistics
        public long PacketsProcessed { get; private set; }
        public long PacketsDelayed { get; private set; }
        public long PacketsDropped { get; private set; }
        public long PacketsCorrupted { get; private set; }
        public long BytesProcessed { get; private set; }

        public bool IsRunning => _handle != IntPtr.Zero;

        public event Action<string>? OnLog;

        #endregion

        #region Constructor

        public WinDivertSimulator(SimulatorConfig? config = null)
        {
            _config = config ?? new SimulatorConfig();
            _processingTask = Task.Run(ProcessPacketsAsync, _cts.Token);
            _releaseTask = Task.Run(ReleasePacketsAsync, _cts.Token);
        }

        #endregion

        #region Public API

        public bool Start()
        {
            if (_handle != IntPtr.Zero) return true;

            try
            {
                _handle = WinDivertOpen(_config.Filter, WinDivertLayer.Network, 0, WinDivertFlags.None);

                if (_handle == IntPtr.Zero || _handle == new IntPtr(-1))
                {
                    int error = Marshal.GetLastWin32Error();
                    var errorMsg = Marshal.PtrToStringAnsi(WinDivertGetErrorString(error));
                    Log($"Failed to open WinDivert: {errorMsg} (Error {error})");
                    Log($"Filter: {_config.Filter}");
                    Log("Ensure WinDivert64.sys is installed and running as Administrator");
                    _handle = IntPtr.Zero;
                    return false;
                }

                Log($"WinDivert started with filter: {_config.Filter}");
                return true;
            }
            catch (Exception ex)
            {
                Log($"Exception starting WinDivert: {ex.Message}");
                return false;
            }
        }

        public void Stop()
        {
            _cts.Cancel();

            if (_handle != IntPtr.Zero)
            {
                WinDivertClose(_handle);
                _handle = IntPtr.Zero;
            }

            while (_delayQueue.TryDequeue(out _)) { }

            Log("WinDivert stopped");
        }

        public void UpdateConfig(SimulatorConfig config)
        {
            lock (_config)
            {
                _config.LatencyMs = config.LatencyMs;
                _config.JitterMs = config.JitterMs;
                _config.PacketLossPercent = config.PacketLossPercent;
                _config.CorruptionPercent = config.CorruptionPercent;
                _config.InterruptConnection = config.InterruptConnection;
                _config.InterruptIntervalMs = config.InterruptIntervalMs;
                _config.InterruptDurationMs = config.InterruptDurationMs;
            }
        }

        public void SetFilter(string filter)
        {
            lock (_config)
            {
                _config.Filter = filter;
            }
        }

        #endregion

        #region Packet Processing

        private async Task ProcessPacketsAsync()
        {
            const int bufferSize = 65535;
            var buffer = Marshal.AllocHGlobal(bufferSize);
            var addr = new WINDIVERT_ADDRESS();

            try
            {
                while (!_cts.Token.IsCancellationRequested && _handle != IntPtr.Zero)
                {
                    uint readLen = 0;
                    bool result = WinDivertRecv(_handle, buffer, (uint)bufferSize, ref addr, out readLen);

                    if (!result)
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error != 995) // ERROR_OPERATION_ABORTED
                        {
                            Log($"WinDivertRecv error: {error}");
                        }
                        await Task.Delay(1);
                        continue;
                    }

                    if (readLen == 0) continue;

                    PacketsProcessed++;
                    BytesProcessed += readLen;

                    if (ShouldInterrupt(addr))
                    {
                        PacketsDropped++;
                        continue;
                    }

                    if (ShouldDropPacket())
                    {
                        PacketsDropped++;
                        continue;
                    }

                    if (ShouldCorruptPacket())
                    {
                        CorruptPacket(buffer, readLen);
                        PacketsCorrupted++;
                    }

                    int delay = CalculateDelay();
                    if (delay > 0)
                    {
                        var packetCopy = new byte[readLen];
                        Marshal.Copy(buffer, packetCopy, 0, (int)readLen);

                        var releaseTime = DateTime.UtcNow.AddMilliseconds(delay);
                        _delayQueue.Enqueue(new DelayedPacket
                        {
                            Buffer = packetCopy,
                            Length = (uint)readLen,
                            Address = addr,
                            ReleaseTime = releaseTime
                        });
                        PacketsDelayed++;

                        if (_delayQueue.Count > _config.MaxQueueSize)
                        {
                            if (_delayQueue.TryDequeue(out _))
                                PacketsDropped++;
                        }
                        continue;
                    }

                    SendPacket(buffer, readLen, ref addr);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private async Task ReleasePacketsAsync()
        {
            while (!_cts.Token.IsCancellationRequested)
            {
                var now = DateTime.UtcNow;

                while (_delayQueue.TryPeek(out var packet) && packet.ReleaseTime <= now)
                {
                    if (_delayQueue.TryDequeue(out packet))
                    {
                        SendPacket(packet.Buffer, packet.Length, ref packet.Address);
                    }
                }

                await Task.Delay(1);
            }
        }

        private bool ShouldInterrupt(WINDIVERT_ADDRESS addr)
        {
            var config = _config;
            if (!config.InterruptConnection) return false;

            var now = DateTime.UtcNow;
            var elapsedSinceToggle = (now - _lastInterruptToggle).TotalMilliseconds;

            if (!_isInterrupting)
            {
                if (elapsedSinceToggle >= config.InterruptIntervalMs)
                {
                    _isInterrupting = true;
                    _lastInterruptToggle = now;
                    Log($"[INTERRUPT] Connection BLOCKED for {config.InterruptDurationMs}ms");
                }
            }
            else
            {
                if (elapsedSinceToggle >= config.InterruptDurationMs)
                {
                    _isInterrupting = false;
                    _lastInterruptToggle = now;
                    Log($"[INTERRUPT] Connection RESTORED");
                }
            }

            return _isInterrupting;
        }

        private bool ShouldDropPacket()
        {
            var config = _config;
            if (config.PacketLossPercent <= 0) return false;
            return _random.NextDouble() * 100 < config.PacketLossPercent;
        }

        private bool ShouldCorruptPacket()
        {
            var config = _config;
            if (config.CorruptionPercent <= 0) return false;
            return _random.NextDouble() * 100 < config.CorruptionPercent;
        }

        private void CorruptPacket(IntPtr buffer, uint length)
        {
            int headerOffset = EstimateHeaderOffset(buffer, length);
            if (headerOffset < length - 1)
            {
                int corruptPos = headerOffset + _random.Next(0, (int)length - headerOffset);
                byte value = Marshal.ReadByte(buffer, corruptPos);
                Marshal.WriteByte(buffer, corruptPos, (byte)(value ^ (1 << _random.Next(0, 8))));
            }
        }

        private int EstimateHeaderOffset(IntPtr buffer, uint length)
        {
            return Math.Min(54, (int)length / 2);
        }

        private int CalculateDelay()
        {
            var config = _config;
            if (config.LatencyMs <= 0) return 0;

            int baseDelay = config.LatencyMs;
            int jitter = 0;

            if (config.JitterMs > 0)
            {
                jitter = _random.Next(-config.JitterMs, config.JitterMs + 1);
            }

            int totalDelay = baseDelay + jitter;
            return Math.Max(0, totalDelay);
        }

        private void SendPacket(byte[] buffer, uint length, ref WINDIVERT_ADDRESS addr)
        {
            IntPtr unmanagedBuffer = Marshal.AllocHGlobal((int)length);
            try
            {
                Marshal.Copy(buffer, 0, unmanagedBuffer, (int)length);

                WinDivertHelperCalcChecksums(unmanagedBuffer, length, ref addr, 0);

                uint writeLen = 0;
                WinDivertSend(_handle, unmanagedBuffer, length, ref addr, out writeLen);
            }
            finally
            {
                Marshal.FreeHGlobal(unmanagedBuffer);
            }
        }

        private void SendPacket(IntPtr buffer, uint length, ref WINDIVERT_ADDRESS addr)
        {
            WinDivertHelperCalcChecksums(buffer, length, ref addr, 0);

            uint writeLen = 0;
            WinDivertSend(_handle, buffer, length, ref addr, out writeLen);
        }

        #endregion

        #region Helper Classes

        private class DelayedPacket
        {
            public byte[]? Buffer;
            public uint Length;
            public WINDIVERT_ADDRESS Address;
            public DateTime ReleaseTime;
        }

        #endregion

        #region Logging

        private void Log(string message)
        {
            OnLog?.Invoke($"[{DateTime.Now:HH:mm:ss.fff}] {message}");
        }

        #endregion

        #region IDisposable

        public void Dispose()
        {
            Stop();
            _cts.Dispose();

            try
            {
                _processingTask.Wait(1000);
                _releaseTask.Wait(1000);
            }
            catch { }
        }

        #endregion
    }

    /// <summary>
    /// Helper to detect game ports automatically
    /// </summary>
    public static class GamePortDetector
    {
        public static List<int> DetectGamePorts(string processName = "ROB RUN")
        {
            var ports = new HashSet<int>();
            var debugLog = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NetworkSimulator_Debug.log");

            void LogDebug(string msg)
            {
                try { System.IO.File.AppendAllText(debugLog, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n"); } catch { }
            }

            try
            {
                LogDebug($"DetectGamePorts called, looking for: '{processName}'");

                // GetProcessesByName doesn't work with spaces, so use GetProcesses() + filter
                var allProcesses = Process.GetProcesses();

                // DEBUG: Log all processes with "rob" or "run" in name
                var debugProcesses = allProcesses.Where(p =>
                    (p.ProcessName != null && (p.ProcessName.Contains("rob", StringComparison.OrdinalIgnoreCase) || p.ProcessName.Contains("run", StringComparison.OrdinalIgnoreCase))) ||
                    (p.MainWindowTitle != null && p.MainWindowTitle.Contains("ROB", StringComparison.OrdinalIgnoreCase))
                ).ToArray();

                foreach (var dp in debugProcesses)
                {
                    LogDebug($"Process: Name='{dp.ProcessName}', Id={dp.Id}, Title='{dp.MainWindowTitle}'");
                }

                var processes = allProcesses.Where(p =>
                {
                    var pn = p.ProcessName?.Trim() ?? "";
                    return pn.Equals(processName.Trim(), StringComparison.OrdinalIgnoreCase) ||
                           pn.Equals("RobRun", StringComparison.OrdinalIgnoreCase) ||
                           pn.Equals("ROB_RUN", StringComparison.OrdinalIgnoreCase) ||
                           pn.Equals("rob_run", StringComparison.OrdinalIgnoreCase) ||
                           pn.Equals("ROB-RUN", StringComparison.OrdinalIgnoreCase) ||
                           pn.Equals("GameAssembly", StringComparison.OrdinalIgnoreCase) ||
                           pn.Equals("UnityPlayer", StringComparison.OrdinalIgnoreCase) ||
                           (p.MainWindowTitle != null && p.MainWindowTitle.Contains("ROB RUN", StringComparison.OrdinalIgnoreCase));
                }).ToArray();

                LogDebug($"Matched processes: {processes.Length}");
                foreach (var mp in processes)
                {
                    LogDebug($"MATCHED: Name='{mp.ProcessName}', Id={mp.Id}");
                }

                if (processes.Length > 0)
                {
                    int pid = processes[0].Id;
                    LogDebug($"Running netstat for PID {pid}");

                    var psi = new ProcessStartInfo
                    {
                        FileName = "netstat.exe",
                        Arguments = "-ano",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        CreateNoWindow = true
                    };

                    using var proc = Process.Start(psi);
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit();

                    LogDebug($"netstat output length: {output.Length} chars");
                    // Log first 2000 chars of netstat for debugging
                    if (output.Length > 0)
                        LogDebug($"netstat sample: {output.Substring(0, Math.Min(2000, output.Length))}");

                    foreach (var line in output.Split('\n'))
                    {
                        var trimmed = line.TrimEnd();
                        // Match PID at end of line (after whitespace)
                        if (trimmed.EndsWith($" {pid}") || trimmed.EndsWith($"\t{pid}") || trimmed == pid.ToString())
                        {
                            LogDebug($"netstat match: {trimmed}");
                            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                            // netstat -ano format: Proto LocalAddr ForeignAddr State PID
                            // parts[0]=Proto, parts[1]=LocalAddr, parts[2]=ForeignAddr, parts[3]=State, parts[4]=PID
                            if (parts.Length >= 3)
                            {
                                // Check both local and foreign address for port
                                for (int i = 1; i <= 2 && i < parts.Length; i++)
                                {
                                    var addr = parts[i];
                                    var colonIdx = addr.LastIndexOf(':');
                                    if (colonIdx > 0 && int.TryParse(addr.Substring(colonIdx + 1), out int port))
                                    {
                                        LogDebug($"Found port: {port} (from {addr})");
                                        ports.Add(port);
                                    }
                                }
                            }
                        }
                    }

                    LogDebug($"Total ports found: {ports.Count}");
                }
            }
            catch (Exception ex)
            {
                LogDebug($"Exception: {ex.Message}");
            }

            return ports.ToList();
        }

        public static string BuildFilter(List<int> ports, bool includeInbound = true)
        {
            if (ports.Count == 0)
                return "outbound && (tcp.DstPort >= 7000 && tcp.DstPort <= 8000 || udp.DstPort >= 7000 && udp.DstPort <= 8000)";

            var tcpPorts = string.Join(" || ", ports.Select(p => $"tcp.DstPort == {p}"));
            var udpPorts = string.Join(" || ", ports.Select(p => $"udp.DstPort == {p}"));

            string outbound = $"outbound && ({tcpPorts} || {udpPorts})";

            if (includeInbound)
            {
                var tcpIn = string.Join(" || ", ports.Select(p => $"tcp.SrcPort == {p}"));
                var udpIn = string.Join(" || ", ports.Select(p => $"udp.SrcPort == {p}"));
                string inbound = $"inbound && ({tcpIn} || {udpIn})";
                return $"({outbound}) || ({inbound})";
            }

            return outbound;
        }
    }
}