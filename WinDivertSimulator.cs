using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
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
        #region WinDivert P/Invoke — Verified against WinDivert 2.2.0 (windivert.h)

        private const string WINDIVERT_DLL = "WinDivert.dll";

        /// <summary>
        /// WinDivert layer. Matches WINDIVERT_LAYER enum from windivert.h
        /// </summary>
        [Flags]
        private enum WinDivertLayer : uint
        {
            Network = 0,
            NetworkForward = 1,
            Flow = 2,
            Socket = 3,
            Reflection = 4
        }

        /// <summary>
        /// WinDivert flags. Matches WINDIVERT_FLAG from windivert.h
        /// </summary>
        [Flags]
        private enum WinDivertFlags : uint
        {
            None = 0,
            Sniff = 1,
            Drop = 2,
            NoChecksum = 4,
            NoZeroChecksum = 8
        }

        /// <summary>
        /// WINDIVERT_ADDRESS — exact layout from windivert.h (WinDivert 2.2.0)
        /// struct {
        ///     WINDIVERT_LAYER Layer;    // 4 bytes
        ///     UINT32 IfIdx;             // 4 bytes
        ///     UINT32 SubIfIdx;          // 4 bytes
        ///     UINT64 Timestamp;         // 8 bytes (8-byte aligned)
        ///     UINT8 Direction;          // 1 byte
        ///     // implicit padding to 8-byte boundary = 32 bytes total
        /// }
        /// Default alignment (Pack=8 on x64) handles the 8-byte alignment of Timestamp automatically.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct WINDIVERT_ADDRESS
        {
            public WinDivertLayer Layer;      // offset 0, 4 bytes
            public uint IfIdx;                // offset 4, 4 bytes
            public uint SubIfIdx;             // offset 8, 4 bytes
            public ulong Timestamp;           // offset 16, 8 bytes (8-byte aligned)
            public byte Direction;            // offset 24, 1 byte (0=Outbound, 1=Inbound)
            // 7 bytes implicit padding to reach multiple of 8 = 32 bytes total
        }

        /// <summary>
        /// WINDIVERT_DATA — exact layout from windivert.h
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct WINDIVERT_DATA
        {
            public IntPtr Buffer;
            public uint Length;
        }

        /// <summary>
        /// Opens a WinDivert handle.
        /// </summary>
        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr WinDivertOpen(string filter, WinDivertLayer layer, short priority, WinDivertFlags flags);

        /// <summary>
        /// Closes a WinDivert handle.
        /// </summary>
        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        private static extern bool WinDivertClose(IntPtr handle);

        /// <summary>
        /// Receives a packet.
        /// </summary>
        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        private static extern bool WinDivertRecv(IntPtr handle, IntPtr pPacket, uint packetLen, ref WINDIVERT_ADDRESS pAddr, out uint readLen);

        /// <summary>
        /// Sends a packet.
        /// </summary>
        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        private static extern bool WinDivertSend(IntPtr handle, IntPtr pPacket, uint packetLen, ref WINDIVERT_ADDRESS pAddr, out uint writeLen);

        /// <summary>
        /// Calculates checksums for a packet.
        /// </summary>
        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        private static extern bool WinDivertHelperCalcChecksums(IntPtr pPacket, uint packetLen, ref WINDIVERT_ADDRESS pAddr, uint flags);

        /// <summary>
        /// Gets error string from WinDivert error code.
        /// </summary>
        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi, SetLastError = true)]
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
        private readonly ReaderWriterLockSlim _handleLock = new(LockRecursionPolicy.NoRecursion);
        private CancellationTokenSource? _cts;
        private Task? _processingTask;
        private Task? _releaseTask;
        private Task? _interruptTask;

        // Delayed packet queue — priority queue by ReleaseTime (min-heap via SortedSet)
        private readonly SortedSet<DelayedPacket> _delayQueue = new(DelayedPacketComparer.Instance);
        private readonly object _queueLock = new();

        private readonly object _randomLock = new();
        private readonly Random _random = new();

        // Interruption state machine (time-driven, not per-packet)
        private volatile bool _isInterrupting = false;
        private DateTime _interruptWindowEnd = DateTime.MinValue;
        private DateTime _nextInterruptWindowStart = DateTime.MinValue;
        private bool _interruptInitialized = false;

        // Statistics
        public long PacketsProcessed { get; private set; }
        public long PacketsDelayed { get; private set; }
        public long PacketsDropped { get; private set; }
        public long PacketsCorrupted { get; private set; }
        public long PacketsSentFailed { get; private set; }
        public long BytesProcessed { get; private set; }

        public bool IsRunning
        {
            get
            {
                _handleLock.EnterReadLock();
                try { return _handle != IntPtr.Zero; }
                finally { _handleLock.ExitReadLock(); }
            }
        }

        public int QueueSize
        {
            get
            {
                lock (_queueLock) { return _delayQueue.Count; }
            }
        }

        public event Action<string>? OnLog;

        #endregion

        #region Constructor — Does NOT start processing tasks

        public WinDivertSimulator(SimulatorConfig? config = null)
        {
            _config = config ?? new SimulatorConfig();
            // Tasks are created lazily in Start()
        }

        #endregion

        #region Public API

        public bool Start()
        {
            _handleLock.EnterWriteLock();
            try
            {
                if (_handle != IntPtr.Zero)
                    return true; // Already running

                // Create new CTS for this run (enables Start→Stop→Start)
                _cts = new CancellationTokenSource();

                try
                {
                    IntPtr handle = WinDivertOpen(_config.Filter, WinDivertLayer.Network, 0, WinDivertFlags.None);

                    if (handle == IntPtr.Zero || handle == new IntPtr(-1))
                    {
                        int error = Marshal.GetLastWin32Error();
                        var errorMsg = GetErrorString(error);
                        Log($"Failed to open WinDivert: {errorMsg} (Error {error})");
                        Log($"Filter: {_config.Filter}");
                        Log("Ensure WinDivert64.sys is installed and running as Administrator");
                        return false;
                    }

                    _handle = handle;

                    // Reset interrupt state machine on new start
                    _interruptInitialized = false;
                    _isInterrupting = false;
                    _interruptWindowEnd = DateTime.MinValue;
                    _nextInterruptWindowStart = DateTime.MinValue;

                    // Start processing tasks NOW that handle is valid
                    _processingTask = Task.Run(() => ProcessPacketsAsync(_cts.Token), _cts.Token);
                    _releaseTask = Task.Run(() => ReleasePacketsAsync(_cts.Token), _cts.Token);
                    _interruptTask = Task.Run(() => UpdateInterruptStateAsync(_cts.Token), _cts.Token);

                    Log($"WinDivert started with filter: {_config.Filter}");
                    return true;
                }
                catch (Exception ex)
                {
                    Log($"Exception starting WinDivert: {ex.Message}");
                    _handle = IntPtr.Zero;
                    _cts?.Dispose();
                    _cts = null;
                    return false;
                }
            }
            finally
            {
                _handleLock.ExitWriteLock();
            }
        }

        public void Stop()
        {
            // Signal cancellation
            CancellationTokenSource? ctsToCancel = null;
            _handleLock.EnterWriteLock();
            try
            {
                ctsToCancel = _cts;
                _cts = null; // Prevent new operations from using it

                if (_handle != IntPtr.Zero)
                {
                    WinDivertClose(_handle);
                    _handle = IntPtr.Zero;
                }
            }
            finally
            {
                _handleLock.ExitWriteLock();
            }

            // Cancel and wait for tasks to finish
            ctsToCancel?.Cancel();

            // Drain delay queue
            lock (_queueLock)
            {
                _delayQueue.Clear();
            }

            // Wait for tasks with timeout
            var tasks = new List<Task>();
            if (_processingTask != null) tasks.Add(_processingTask);
            if (_releaseTask != null) tasks.Add(_releaseTask);
            if (_interruptTask != null) tasks.Add(_interruptTask);

            if (tasks.Count > 0)
            {
                try
                {
                    Task.WaitAll(tasks.ToArray(), TimeSpan.FromSeconds(5));
                }
                catch { }
            }

            _processingTask = null;
            _releaseTask = null;
            _interruptTask = null;

            ctsToCancel?.Dispose();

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
                if (_config.Filter == filter) return;
                _config.Filter = filter;
            }

            // If running, need to reopen handle with new filter
            _handleLock.EnterReadLock();
            bool wasRunning = _handle != IntPtr.Zero;
            _handleLock.ExitReadLock();

            if (wasRunning)
            {
                RestartWithNewFilter(filter);
            }
        }

        private void RestartWithNewFilter(string filter)
        {
            // Stop current handle (but keep tasks alive if possible — simpler: full restart)
            Stop();
            // Start will use the updated filter from _config
            Start();
        }

        #endregion

        #region Packet Processing

        private async Task ProcessPacketsAsync(CancellationToken token)
        {
            const int bufferSize = 65535;
            var buffer = Marshal.AllocHGlobal(bufferSize);
            var addr = new WINDIVERT_ADDRESS();

            try
            {
                while (!token.IsCancellationRequested)
                {
                    IntPtr currentHandle;
                    _handleLock.EnterReadLock();
                    try { currentHandle = _handle; }
                    finally { _handleLock.ExitReadLock(); }

                    if (currentHandle == IntPtr.Zero)
                    {
                        await Task.Delay(10, token);
                        continue;
                    }

                    uint readLen = 0;
                    bool result = WinDivertRecv(currentHandle, buffer, (uint)bufferSize, ref addr, out readLen);

                    if (!result)
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error != 995) // ERROR_OPERATION_ABORTED
                        {
                            Log($"WinDivertRecv error: {error}");
                        }
                        await Task.Delay(1, token);
                        continue;
                    }

                    if (readLen == 0) continue;

                    // Validate packet length before any parsing
                    if (readLen < 20) // Minimum IP header
                    {
                        // Too small, just forward
                        SendPacket(currentHandle, buffer, readLen, ref addr);
                        continue;
                    }

                    Interlocked.Increment(ref PacketsProcessed);
                    Interlocked.Add(ref BytesProcessed, readLen);

                    // Check interruption (time-driven state machine)
                    if (ShouldInterrupt())
                    {
                        Interlocked.Increment(ref PacketsDropped);
                        continue;
                    }

                    if (ShouldDropPacket())
                    {
                        Interlocked.Increment(ref PacketsDropped);
                        continue;
                    }

                    if (ShouldCorruptPacket())
                    {
                        CorruptPacket(buffer, readLen);
                        Interlocked.Increment(ref PacketsCorrupted);
                    }

                    int delay = CalculateDelay();
                    if (delay > 0)
                    {
                        var packetCopy = new byte[readLen];
                        Marshal.Copy(buffer, packetCopy, 0, (int)readLen);

                        var releaseTime = DateTime.UtcNow.AddMilliseconds(delay);
                        var delayedPacket = new DelayedPacket
                        {
                            Buffer = packetCopy,
                            Length = readLen,
                            Address = addr,
                            ReleaseTime = releaseTime
                        };

                        lock (_queueLock)
                        {
                            _delayQueue.Add(delayedPacket);

                            // Enforce max queue size atomically (remove oldest by release time)
                            while (_delayQueue.Count > _config.MaxQueueSize)
                            {
                                _delayQueue.Remove(_delayQueue.Min);
                                Interlocked.Increment(ref PacketsDropped);
                            }
                        }
                        Interlocked.Increment(ref PacketsDelayed);
                        continue;
                    }

                    SendPacket(currentHandle, buffer, readLen, ref addr);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Log($"ProcessPacketsAsync exception: {ex.Message}");
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private async Task ReleasePacketsAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                var now = DateTime.UtcNow;
                DelayedPacket? packetToSend = null;

                lock (_queueLock)
                {
                    if (_delayQueue.Count > 0 && _delayQueue.Min.ReleaseTime <= now)
                    {
                        packetToSend = _delayQueue.Min;
                        _delayQueue.Remove(_delayQueue.Min);
                    }
                }

                if (packetToSend != null)
                {
                    IntPtr currentHandle;
                    _handleLock.EnterReadLock();
                    try { currentHandle = _handle; }
                    finally { _handleLock.ExitReadLock(); }

                    if (currentHandle != IntPtr.Zero)
                    {
                        SendPacket(currentHandle, packetToSend.Buffer, packetToSend.Length, ref packetToSend.Address);
                    }
                    // If handle is gone, packet is silently dropped (simulator stopping)
                }
                else
                {
                    await Task.Delay(1, token);
                }
            }
        }

        // Time-driven interruption state machine (runs independently of packet flow)
        private async Task UpdateInterruptStateAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                SimulatorConfig config;
                lock (_config)
                {
                    config = new SimulatorConfig
                    {
                        InterruptConnection = _config.InterruptConnection,
                        InterruptIntervalMs = _config.InterruptIntervalMs,
                        InterruptDurationMs = _config.InterruptDurationMs
                    };
                }

                if (!config.InterruptConnection)
                {
                    _isInterrupting = false;
                    await Task.Delay(100, token);
                    continue;
                }

                var now = DateTime.UtcNow;

                if (!_interruptInitialized)
                {
                    _interruptInitialized = true;
                    _nextInterruptWindowStart = now.AddMilliseconds(config.InterruptIntervalMs);
                    _isInterrupting = false;
                }

                if (!_isInterrupting)
                {
                    if (now >= _nextInterruptWindowStart)
                    {
                        _isInterrupting = true;
                        _interruptWindowEnd = now.AddMilliseconds(config.InterruptDurationMs);
                        Log($"[INTERRUPT] Connection BLOCKED for {config.InterruptDurationMs}ms");
                    }
                }
                else
                {
                    if (now >= _interruptWindowEnd)
                    {
                        _isInterrupting = false;
                        _nextInterruptWindowStart = now.AddMilliseconds(config.InterruptIntervalMs);
                        Log($"[INTERRUPT] Connection RESTORED");
                    }
                }

                await Task.Delay(10, token); // Check every 10ms
            }
        }

        private bool ShouldInterrupt()
        {
            SimulatorConfig config;
            lock (_config)
            {
                config = new SimulatorConfig { InterruptConnection = _config.InterruptConnection };
            }
            return config.InterruptConnection && _isInterrupting;
        }

        private bool ShouldDropPacket()
        {
            double lossPercent;
            lock (_config) { lossPercent = _config.PacketLossPercent; }
            if (lossPercent <= 0) return false;

            lock (_randomLock)
            {
                return _random.NextDouble() * 100 < lossPercent;
            }
        }

        private bool ShouldCorruptPacket()
        {
            double corruptPercent;
            lock (_config) { corruptPercent = _config.CorruptionPercent; }
            if (corruptPercent <= 0) return false;

            lock (_randomLock)
            {
                return _random.NextDouble() * 100 < corruptPercent;
            }
        }

        private void CorruptPacket(IntPtr buffer, uint length)
        {
            // Parse IP header to find payload offset (corrupt only payload, not headers)
            int payloadOffset = GetPayloadOffset(buffer, length);
            if (payloadOffset >= 0 && payloadOffset < length - 1)
            {
                lock (_randomLock)
                {
                    int maxPos = (int)length - 1;
                    int corruptPos = payloadOffset + _random.Next(0, maxPos - payloadOffset + 1);
                    byte value = Marshal.ReadByte(buffer, corruptPos);
                    // Flip a random bit
                    Marshal.WriteByte(buffer, corruptPos, (byte)(value ^ (1 << _random.Next(0, 8))));
                }
            }
        }

        private int GetPayloadOffset(IntPtr buffer, uint length)
        {
            if (length < 20) return -1; // Too small for IP header

            // Read IP version and IHL (first byte)
            byte versionAndIhl = Marshal.ReadByte(buffer, 0);
            byte ihl = (byte)(versionAndIhl & 0x0F); // Lower 4 bits = IHL in 32-bit words
            int ipHeaderLen = ihl * 4;

            if (ipHeaderLen < 20 || ipHeaderLen > length) return -1;

            // Read protocol (offset 9 in IP header)
            if (length < ipHeaderLen + 1) return -1;
            byte protocol = Marshal.ReadByte(buffer, 9);

            int transportHeaderLen = 0;
            if (protocol == 6) // TCP
            {
                if (length < ipHeaderLen + 20) return -1; // Minimum TCP header
                // TCP data offset is at offset 12 in TCP header (high 4 bits)
                if (length < ipHeaderLen + 13) return -1;
                byte tcpOffsetAndFlags = Marshal.ReadByte(buffer, ipHeaderLen + 12);
                byte tcpDataOffset = (byte)(tcpOffsetAndFlags >> 4);
                transportHeaderLen = tcpDataOffset * 4;
                if (transportHeaderLen < 20) transportHeaderLen = 20;
                if (ipHeaderLen + transportHeaderLen > length) return -1;
            }
            else if (protocol == 17) // UDP
            {
                transportHeaderLen = 8;
                if (ipHeaderLen + transportHeaderLen > length) return -1;
            }
            else
            {
                // Other protocols (ICMP, etc.) - don't corrupt
                return -1;
            }

            int totalHeaderLen = ipHeaderLen + transportHeaderLen;
            if (totalHeaderLen >= length) return -1;

            return totalHeaderLen;
        }

        private int CalculateDelay()
        {
            int latency, jitter;
            lock (_config)
            {
                latency = _config.LatencyMs;
                jitter = _config.JitterMs;
            }
            if (latency <= 0) return 0;

            int baseDelay = latency;
            int jitterVal = 0;

            if (jitter > 0)
            {
                lock (_randomLock)
                {
                    jitterVal = _random.Next(-jitter, jitter + 1);
                }
            }

            int totalDelay = baseDelay + jitterVal;
            return Math.Max(0, totalDelay);
        }

        private void SendPacket(IntPtr handle, IntPtr buffer, uint length, ref WINDIVERT_ADDRESS addr)
        {
            WinDivertHelperCalcChecksums(buffer, length, ref addr, 0);

            uint writeLen = 0;
            bool success = WinDivertSend(handle, buffer, length, ref addr, out writeLen);
            if (!success)
            {
                Interlocked.Increment(ref PacketsSentFailed);
            }
        }

        private void SendPacket(IntPtr handle, byte[] buffer, uint length, ref WINDIVERT_ADDRESS addr)
        {
            IntPtr unmanagedBuffer = Marshal.AllocHGlobal((int)length);
            try
            {
                Marshal.Copy(buffer, 0, unmanagedBuffer, (int)length);

                WinDivertHelperCalcChecksums(unmanagedBuffer, length, ref addr, 0);

                uint writeLen = 0;
                bool success = WinDivertSend(handle, unmanagedBuffer, length, ref addr, out writeLen);
                if (!success)
                {
                    Interlocked.Increment(ref PacketsSentFailed);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(unmanagedBuffer);
            }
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

        private class DelayedPacketComparer : IComparer<DelayedPacket>
        {
            public static readonly DelayedPacketComparer Instance = new();
            private int _tieBreaker = 0;

            public int Compare(DelayedPacket? x, DelayedPacket? y)
            {
                if (x == null && y == null) return 0;
                if (x == null) return -1;
                if (y == null) return 1;

                int cmp = x.ReleaseTime.CompareTo(y.ReleaseTime);
                if (cmp != 0) return cmp;

                // Tie-breaker: use incrementing counter to ensure uniqueness in SortedSet
                return Interlocked.Increment(ref _tieBreaker);
            }
        }

        #endregion

        #region Logging & Error Handling

        private void Log(string message)
        {
            OnLog?.Invoke($"[{DateTime.Now:HH:mm:ss.fff}] {message}");
        }

        private string GetErrorString(int errorCode)
        {
            try
            {
                IntPtr ptr = WinDivertGetErrorString(errorCode);
                if (ptr != IntPtr.Zero)
                    return Marshal.PtrToStringAnsi(ptr) ?? $"Unknown error {errorCode}";
            }
            catch { }
            return $"Error {errorCode}";
        }

        #endregion

        #region IDisposable

        public void Dispose()
        {
            Stop();
            _handleLock.Dispose();
        }

        #endregion
    }

    /// <summary>
    /// Helper to detect game ports automatically
    /// </summary>
    public static class GamePortDetector
    {
        /// <summary>
        /// Detects ports used by a specific process (simple API returning all ports).
        /// </summary>
        public static List<int> DetectGamePorts(string processName = "ROB RUN")
        {
            var result = DetectGamePortsDetailed(processName);
            return result.AllPorts;
        }

        /// <summary>
        /// Detects ports used by a specific process with detailed results.
        /// </summary>
        public static PortDetectionResult DetectGamePortsDetailed(string processName = "ROB RUN")
        {
            var result = new PortDetectionResult { ProcessName = processName };

            try
            {
                var allProcesses = Process.GetProcesses();
                var currentPid = Process.GetCurrentProcess().Id;

                var candidates = allProcesses.Where(p =>
                {
                    try
                    {
                        var pn = p.ProcessName?.Trim() ?? "";
                        return p.Id != currentPid && // Exclude self
                            (pn.Equals(processName.Trim(), StringComparison.OrdinalIgnoreCase) ||
                             pn.Equals("RobRun", StringComparison.OrdinalIgnoreCase) ||
                             pn.Equals("ROB_RUN", StringComparison.OrdinalIgnoreCase) ||
                             pn.Equals("rob_run", StringComparison.OrdinalIgnoreCase) ||
                             pn.Equals("ROB-RUN", StringComparison.OrdinalIgnoreCase) ||
                             pn.Equals("GameAssembly", StringComparison.OrdinalIgnoreCase) ||
                             pn.Equals("UnityPlayer", StringComparison.OrdinalIgnoreCase) ||
                             (p.MainWindowTitle != null && p.MainWindowTitle.Contains("ROB RUN", StringComparison.OrdinalIgnoreCase)));
                    }
                    catch { return false; }
                }).ToArray();

                if (candidates.Length == 0)
                {
                    result.Status = PortDetectionStatus.NoProcessFound;
                    return result;
                }

                if (candidates.Length > 1)
                {
                    result.Status = PortDetectionStatus.MultipleProcesses;
                    result.MatchedProcesses = candidates.Select(p => new ProcessInfo
                    {
                        ProcessId = p.Id,
                        ProcessName = p.ProcessName,
                        MainWindowTitle = p.MainWindowTitle
                    }).ToList();
                    // Still try to detect ports from the first one, but flag ambiguity
                }
                else
                {
                    result.Status = PortDetectionStatus.Success;
                    result.MatchedProcesses = new List<ProcessInfo>
                    {
                        new ProcessInfo
                        {
                            ProcessId = candidates[0].Id,
                            ProcessName = candidates[0].ProcessName,
                            MainWindowTitle = candidates[0].MainWindowTitle
                        }
                    };
                }

                // Use the first matched process for port detection
                int pid = candidates[0].Id;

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

                var localPorts = new HashSet<int>();
                var remotePorts = new HashSet<int>();

                foreach (var line in output.Split('\n'))
                {
                    var trimmed = line.TrimEnd();
                    // Match PID at end of line (after whitespace)
                    if (trimmed.EndsWith($" {pid}") || trimmed.EndsWith($"\t{pid}") || trimmed == pid.ToString())
                    {
                        var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        // netstat -ano format: Proto LocalAddr ForeignAddr State PID
                        // parts[0]=Proto, parts[1]=LocalAddr, parts[2]=ForeignAddr, parts[3]=State, parts[4]=PID
                        if (parts.Length >= 3)
                        {
                            // Local address (index 1)
                            var localAddr = parts[1];
                            var colonIdx = localAddr.LastIndexOf(':');
                            if (colonIdx > 0 && int.TryParse(localAddr.Substring(colonIdx + 1), out int localPort))
                            {
                                localPorts.Add(localPort);
                            }

                            // Foreign address (index 2)
                            var foreignAddr = parts[2];
                            colonIdx = foreignAddr.LastIndexOf(':');
                            if (colonIdx > 0 && int.TryParse(foreignAddr.Substring(colonIdx + 1), out int remotePort))
                            {
                                remotePorts.Add(remotePort);
                            }
                        }
                    }
                }

                result.LocalPorts = localPorts.ToList();
                result.RemotePorts = remotePorts.ToList();
            }
            catch (Exception ex)
            {
                result.Status = PortDetectionStatus.Error;
                result.ErrorMessage = ex.Message;
            }

            return result;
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

    /// <summary>
    /// Result of port detection with detailed status.
    /// </summary>
    public class PortDetectionResult
    {
        public string ProcessName { get; set; } = "";
        public PortDetectionStatus Status { get; set; }
        public List<int> LocalPorts { get; set; } = new();
        public List<int> RemotePorts { get; set; } = new();
        public List<ProcessInfo> MatchedProcesses { get; set; } = new();
        public string? ErrorMessage { get; set; }

        public List<int> AllPorts => LocalPorts.Union(RemotePorts).ToList();

        public override string ToString()
        {
            return $"Status: {Status}, LocalPorts: [{string.Join(",", LocalPorts)}], RemotePorts: [{string.Join(",", RemotePorts)}]";
        }
    }

    public enum PortDetectionStatus
    {
        Success,
        NoProcessFound,
        MultipleProcesses,
        Error
    }

    public class ProcessInfo
    {
        public int ProcessId { get; set; }
        public string ProcessName { get; set; } = "";
        public string? MainWindowTitle { get; set; }
    }
}