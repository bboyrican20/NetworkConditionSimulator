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

        [StructLayout(LayoutKind.Sequential, Pack = 1, Size = 32)]
        private struct WINDIVERT_ADDRESS
        {
            public WinDivertLayer Layer;      // offset 0, 4 bytes
            public uint IfIdx;                // offset 4, 4 bytes
            public uint SubIfIdx;             // offset 8, 4 bytes
            public ulong Timestamp;           // offset 16, 8 bytes (8-byte aligned)
            public byte Direction;            // offset 24, 1 byte (0=Outbound, 1=Inbound)
            // 7 bytes implicit padding to reach Size=32
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDIVERT_DATA
        {
            public IntPtr Buffer;
            public uint Length;
        }

        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr WinDivertOpen(string filter, WinDivertLayer layer, short priority, WinDivertFlags flags);

        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        private static extern bool WinDivertClose(IntPtr handle);

        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        private static extern bool WinDivertRecv(IntPtr handle, IntPtr pPacket, uint packetLen, ref WINDIVERT_ADDRESS pAddr, out uint readLen);

        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        private static extern bool WinDivertSend(IntPtr handle, IntPtr pPacket, uint packetLen, ref WINDIVERT_ADDRESS pAddr, out uint writeLen);

        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        private static extern bool WinDivertHelperCalcChecksums(IntPtr pPacket, uint packetLen, ref WINDIVERT_ADDRESS pAddr, uint flags);

        [DllImport(WINDIVERT_DLL, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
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
        private CancellationTokenSource _cts = new();
        private Task? _processingTask;
        private Task? _releaseTask;
        private Task? _interruptTask;
        // Priority queue ordered by ReleaseTime (earliest first)
        private readonly SortedSet<DelayedPacket> _delayQueue = new(DelayedPacketComparer.Instance);
        private readonly object _delayQueueLock = new();
        private readonly object _randomLock = new();
        private readonly Random _random = new();
        private long _packetSequence = 0;

        // Disposed flag for proper IDisposable pattern
        private bool _disposed = false;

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
                try
                {
                    return _handle != IntPtr.Zero;
                }
                finally
                {
                    _handleLock.ExitReadLock();
                }
            }
        }
        public int QueueSize => _delayQueue.Count;

        public event Action<string>? OnLog;

        #endregion

        #region Constructor

        public WinDivertSimulator(SimulatorConfig? config = null)
        {
            _config = config ?? new SimulatorConfig();
            // Tasks started in Start() to avoid running before handle is valid
        }

        #endregion

        #region Public API

        public bool Start()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WinDivertSimulator));

            _handleLock.EnterWriteLock();
            try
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

                    // Start background tasks AFTER handle is valid
                    _processingTask = Task.Run(ProcessPacketsAsync, _cts.Token);
                    _releaseTask = Task.Run(ReleasePacketsAsync, _cts.Token);
                    _interruptTask = Task.Run(UpdateInterruptStateAsync, _cts.Token);

                    // Reset interrupt state machine on new start
                    _interruptInitialized = false;
                    _isInterrupting = false;
                    _interruptWindowEnd = DateTime.MinValue;
                    _nextInterruptWindowStart = DateTime.MinValue;

                    Log($"WinDivert started with filter: {_config.Filter}");
                    return true;
                }
                catch (Exception ex)
                {
                    Log($"Exception starting WinDivert: {ex.Message}");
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
            if (_disposed) return; // Idempotent

            _cts.Cancel();

            _handleLock.EnterWriteLock();
            try
            {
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

            // Drain delay queue
            lock (_delayQueueLock)
            {
                _delayQueue.Clear();
            }

            Log("WinDivert stopped");
        }

        public void UpdateConfig(SimulatorConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (_disposed) throw new ObjectDisposedException(nameof(WinDivertSimulator));

            // Validate config values
            if (config.LatencyMs < 0 || config.LatencyMs > 5000)
                throw new ArgumentOutOfRangeException(nameof(config.LatencyMs), "Latency must be 0-5000ms");
            if (config.JitterMs < 0 || config.JitterMs > config.LatencyMs)
                throw new ArgumentOutOfRangeException(nameof(config.JitterMs), "Jitter must be 0-Latency");
            if (config.PacketLossPercent < 0 || config.PacketLossPercent > 100)
                throw new ArgumentOutOfRangeException(nameof(config.PacketLossPercent), "Packet loss must be 0-100%");
            if (config.CorruptionPercent < 0 || config.CorruptionPercent > 100)
                throw new ArgumentOutOfRangeException(nameof(config.CorruptionPercent), "Corruption must be 0-100%");
            if (config.InterruptConnection)
            {
                if (config.InterruptIntervalMs < 1000 || config.InterruptIntervalMs > 300000)
                    throw new ArgumentOutOfRangeException(nameof(config.InterruptIntervalMs), "Interval must be 1-300s");
                if (config.InterruptDurationMs < 100 || config.InterruptDurationMs > config.InterruptIntervalMs)
                    throw new ArgumentOutOfRangeException(nameof(config.InterruptDurationMs), "Duration must be 100ms-Interval");
            }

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
            if (_disposed) throw new ObjectDisposedException(nameof(WinDivertSimulator));
            if (string.IsNullOrWhiteSpace(filter)) throw new ArgumentException("Filter cannot be empty", nameof(filter));

            lock (_config)
            {
                if (_config.Filter == filter) return;
                _config.Filter = filter;
            }

            // If running, need to reopen handle with new filter
            bool isRunning;
            _handleLock.EnterReadLock();
            try
            {
                isRunning = _handle != IntPtr.Zero;
            }
            finally
            {
                _handleLock.ExitReadLock();
            }

            if (isRunning)
            {
                RestartWithNewFilter(filter);
            }
        }

        private void RestartWithNewFilter(string filter)
        {
            if (_disposed) return;

            _handleLock.EnterWriteLock();
            try
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(filter))
                    {
                        Log("RestartWithNewFilter: filter is empty");
                        return;
                    }

                    Log($"Restarting WinDivert with new filter: {filter}");

                    // Cancel current tasks
                    _cts.Cancel();
                    var oldTasks = new[] { _processingTask, _releaseTask, _interruptTask }.Where(t => t != null).ToArray();
                    if (oldTasks.Length > 0)
                        Task.WaitAll(oldTasks, TimeSpan.FromSeconds(2));

                    // Create new cancellation token source for new tasks
                    _cts.Dispose();
                    _cts = new CancellationTokenSource();

                    // Close current handle
                    if (_handle != IntPtr.Zero)
                    {
                        WinDivertClose(_handle);
                        _handle = IntPtr.Zero;
                    }

                    // Drain queue
                    lock (_delayQueueLock)
                    {
                        _delayQueue.Clear();
                    }

                    // Open with new filter
                    _handle = WinDivertOpen(filter, WinDivertLayer.Network, 0, WinDivertFlags.None);

                    if (_handle == IntPtr.Zero || _handle == new IntPtr(-1))
                    {
                        int error = Marshal.GetLastWin32Error();
                        var errorMsg = Marshal.PtrToStringAnsi(WinDivertGetErrorString(error));
                        Log($"Failed to reopen WinDivert with new filter: {errorMsg} (Error {error})");
                        return;
                    }

                    // Start new background tasks with new handle
                    _processingTask = Task.Run(ProcessPacketsAsync, _cts.Token);
                    _releaseTask = Task.Run(ReleasePacketsAsync, _cts.Token);
                    _interruptTask = Task.Run(UpdateInterruptStateAsync, _cts.Token);

                    // Reset interrupt state machine on new start
                    _interruptInitialized = false;
                    _isInterrupting = false;
                    _interruptWindowEnd = DateTime.MinValue;
                    _nextInterruptWindowStart = DateTime.MinValue;

                    Log($"WinDivert reopened with filter: {filter}");
                }
                catch (Exception ex)
                {
                    Log($"Exception restarting WinDivert: {ex.Message}");
                }
            }
            finally
            {
                _handleLock.ExitWriteLock();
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
                while (!_cts.Token.IsCancellationRequested)
                {
                    IntPtr currentHandle;
                    _handleLock.EnterReadLock();
                    try
                    {
                        currentHandle = _handle;
                    }
                    finally
                    {
                        _handleLock.ExitReadLock();
                    }

                    if (currentHandle == IntPtr.Zero) break;

                    uint readLen = 0;
                    bool result = WinDivertRecv(currentHandle, buffer, (uint)bufferSize, ref addr, out readLen);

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

                    // Check interruption (time-driven state machine)
                    if (ShouldInterrupt())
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
                        lock (_delayQueueLock)
                        {
                            _delayQueue.Add(new DelayedPacket
                            {
                                Buffer = packetCopy,
                                Length = (uint)readLen,
                                Address = addr,
                                ReleaseTime = releaseTime,
                                Sequence = Interlocked.Increment(ref _packetSequence)
                            });
                            PacketsDelayed++;

                            // Enforce max queue size - remove oldest (latest release time)
                            while (_delayQueue.Count > _config.MaxQueueSize)
                            {
                                var last = _delayQueue.Max;
                                if (last != null)
                                {
                                    _delayQueue.Remove(last);
                                    PacketsDropped++;
                                }
                                else break;
                            }
                        }
                        continue;
                    }

                    SendPacket(currentHandle, buffer, readLen, ref addr);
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

                DelayedPacket? packetToRelease = null;
                lock (_delayQueueLock)
                {
                    if (_delayQueue.Count > 0)
                    {
                        var first = _delayQueue.Min;
                        if (first != null && first.ReleaseTime <= now)
                        {
                            _delayQueue.Remove(first);
                            packetToRelease = first;
                        }
                    }
                }

                if (packetToRelease != null)
                {
                    IntPtr currentHandle;
                    _handleLock.EnterReadLock();
                    try
                    {
                        currentHandle = _handle;
                    }
                    finally
                    {
                        _handleLock.ExitReadLock();
                    }

                    if (currentHandle != IntPtr.Zero)
                    {
                        SendPacket(currentHandle, packetToRelease.Buffer, packetToRelease.Length, ref packetToRelease.Address);
                    }
                }
                else
                {
                    await Task.Delay(1);
                }
            }
        }

        // Time-driven interruption state machine (runs independently of packet flow)
        private async Task UpdateInterruptStateAsync()
        {
            while (!_cts.Token.IsCancellationRequested)
            {
                var config = _config;
                if (!config.InterruptConnection)
                {
                    _isInterrupting = false;
                    await Task.Delay(100);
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

                await Task.Delay(10); // Check every 10ms
            }
        }

        private bool ShouldInterrupt()
        {
            return _config.InterruptConnection && _isInterrupting;
        }

        private bool ShouldDropPacket()
        {
            var config = _config;
            if (config.PacketLossPercent <= 0) return false;

            lock (_randomLock)
            {
                return _random.NextDouble() * 100 < config.PacketLossPercent;
            }
        }

        private bool ShouldCorruptPacket()
        {
            var config = _config;
            if (config.CorruptionPercent <= 0) return false;

            lock (_randomLock)
            {
                return _random.NextDouble() * 100 < config.CorruptionPercent;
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
                    int maxCorruptPos = (int)length - 1;
                    if (payloadOffset < maxCorruptPos)
                    {
                        int corruptPos = payloadOffset + _random.Next(0, maxCorruptPos - payloadOffset + 1);
                        // Bounds check
                        if (corruptPos >= 0 && corruptPos < length)
                        {
                            byte value = Marshal.ReadByte(buffer, corruptPos);
                            // Flip a random bit
                            Marshal.WriteByte(buffer, corruptPos, (byte)(value ^ (1 << _random.Next(0, 8))));
                        }
                    }
                }
            }
        }

        private int GetPayloadOffset(IntPtr buffer, uint length)
        {
            // Minimum IPv4 header is 20 bytes
            if (length < 20) return -1;

            try
            {
                // Read IP version and IHL (first byte)
                byte versionAndIhl = Marshal.ReadByte(buffer, 0);
                byte version = (byte)(versionAndIhl >> 4);
                byte ihl = (byte)(versionAndIhl & 0x0F); // Lower 4 bits = IHL in 32-bit words

                // Only support IPv4
                if (version != 4) return -1;

                int ipHeaderLen = ihl * 4;
                if (ipHeaderLen < 20 || ipHeaderLen > length) return -1;

                // Read protocol (offset 9 in IP header)
                if (length < 10) return -1; // Need at least 10 bytes for protocol field
                byte protocol = Marshal.ReadByte(buffer, 9);

                int transportHeaderLen = 0;
                if (protocol == 6) // TCP
                {
                    // Need at least 4 bytes of TCP header for data offset
                    if (length < (uint)(ipHeaderLen + 4)) return -1;
                    // TCP data offset is at offset 12 in TCP header (high 4 bits)
                    if (length < (uint)(ipHeaderLen + 13)) return -1; // Need offset 12
                    byte tcpOffsetAndFlags = Marshal.ReadByte(buffer, ipHeaderLen + 12);
                    byte tcpDataOffset = (byte)(tcpOffsetAndFlags >> 4);
                    transportHeaderLen = tcpDataOffset * 4;
                    if (transportHeaderLen < 20) transportHeaderLen = 20;
                    // Validate TCP header doesn't exceed packet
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
            catch
            {
                // Any access violation or other error - don't corrupt
                return -1;
            }
        }

        private int CalculateDelay()
        {
            var config = _config;
            if (config.LatencyMs <= 0) return 0;

            int baseDelay = config.LatencyMs;
            int jitter = 0;

            if (config.JitterMs > 0)
            {
                lock (_randomLock)
                {
                    jitter = _random.Next(-config.JitterMs, config.JitterMs + 1);
                }
            }

            int totalDelay = baseDelay + jitter;
            return Math.Max(0, totalDelay);
        }

        private void SendPacket(IntPtr handle, IntPtr buffer, uint length, ref WINDIVERT_ADDRESS addr)
        {
            // Validate handle and length
            if (handle == IntPtr.Zero || buffer == IntPtr.Zero || length == 0 || length > 65535)
            {
                PacketsSentFailed++;
                return;
            }

            WinDivertHelperCalcChecksums(buffer, length, ref addr, 0);

            uint writeLen = 0;
            bool success = WinDivertSend(handle, buffer, length, ref addr, out writeLen);
            if (!success)
            {
                PacketsSentFailed++;
            }
        }

        private void SendPacket(IntPtr handle, byte[] buffer, uint length, ref WINDIVERT_ADDRESS addr)
        {
            // Validate handle and buffer
            if (handle == IntPtr.Zero || buffer == null || length == 0 || length > 65535 || length > buffer.Length)
            {
                PacketsSentFailed++;
                return;
            }

            IntPtr unmanagedBuffer = Marshal.AllocHGlobal((int)length);
            try
            {
                Marshal.Copy(buffer, 0, unmanagedBuffer, (int)length);

                WinDivertHelperCalcChecksums(unmanagedBuffer, length, ref addr, 0);

                uint writeLen = 0;
                bool success = WinDivertSend(handle, unmanagedBuffer, length, ref addr, out writeLen);
                if (!success)
                {
                    PacketsSentFailed++;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(unmanagedBuffer);
            }
        }

        #endregion

        #region Helper Classes

        private class DelayedPacket : IComparable<DelayedPacket>
        {
            public byte[]? Buffer;
            public uint Length;
            public WINDIVERT_ADDRESS Address;
            public DateTime ReleaseTime;
            // Unique sequence number to handle packets with same ReleaseTime
            public long Sequence;

            public int CompareTo(DelayedPacket? other)
            {
                if (other == null) return 1;
                int timeCompare = ReleaseTime.CompareTo(other.ReleaseTime);
                if (timeCompare != 0) return timeCompare;
                return Sequence.CompareTo(other.Sequence);
            }
        }

        private class DelayedPacketComparer : IComparer<DelayedPacket>
        {
            public static readonly DelayedPacketComparer Instance = new();
            private DelayedPacketComparer() { }

            public int Compare(DelayedPacket? x, DelayedPacket? y)
            {
                if (x == null && y == null) return 0;
                if (x == null) return -1;
                if (y == null) return 1;
                return x.CompareTo(y);
            }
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
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (_disposed) return;
            _disposed = true;

            if (disposing)
            {
                // Stop the simulator (cancels tasks, closes handle, clears queue)
                Stop();

                // Dispose managed resources
                try
                {
                    _cts?.Dispose();
                }
                catch { }

                try
                {
                    _handleLock?.Dispose();
                }
                catch { }

                // Wait for tasks to complete
                try
                {
                    var tasks = new[] { _processingTask, _releaseTask, _interruptTask }.Where(t => t != null).ToArray();
                    if (tasks.Length > 0)
                        Task.WaitAll(tasks, TimeSpan.FromSeconds(5));
                }
                catch { }
            }
            else
            {
                // Finalizer path - minimal cleanup without waiting
                try
                {
                    if (_handle != IntPtr.Zero)
                    {
                        WinDivertClose(_handle);
                        _handle = IntPtr.Zero;
                    }
                }
                catch { }
            }
        }

        ~WinDivertSimulator()
        {
            Dispose(false);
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

            try
            {
                // GetProcessesByName doesn't work with spaces, so use GetProcesses() + filter
                var allProcesses = Process.GetProcesses();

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

                if (processes.Length > 0)
                {
                    int pid = processes[0].Id;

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
                                // Check both local and foreign address for port
                                for (int i = 1; i <= 2 && i < parts.Length; i++)
                                {
                                    var addr = parts[i];
                                    var colonIdx = addr.LastIndexOf(':');
                                    if (colonIdx > 0 && int.TryParse(addr.Substring(colonIdx + 1), out int port))
                                    {
                                        ports.Add(port);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }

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