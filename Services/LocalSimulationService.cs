using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NetworkConditionSimulator.Models;

namespace NetworkConditionSimulator.Services
{
    /// <summary>
    /// Represents a simulated packet for queuing.
    /// </summary>
    internal sealed class SimulatedPacket
    {
        public byte[]? Buffer { get; set; }
        public int Length { get; set; }
        public DateTime EnqueueTime { get; set; }
    }

    /// <summary>
    /// Isolated localhost simulation backend.
    /// No administrator privileges, no kernel driver, no system-wide firewall modification.
    /// Simulates network conditions within a controlled mock client/server environment.
    /// Rejects external destinations.
    /// </summary>
    public sealed class LocalSimulationService : IDisposable
    {
        private readonly DiagnosticService _diagnostics;
        private readonly LocalSimulationConfig _config;
        private readonly SimulationConfiguration _simConfig;
        private readonly Random _random = new();
        private readonly object _randomLock = new();

        // Server components
        private TcpListener? _tcpServer;
        private UdpClient? _udpServer;
        private CancellationTokenSource? _serverCts;
        private Task? _serverTask;
        private Task? _udpTask;

        // Client connections
        private readonly ConcurrentDictionary<string, SimulatedConnection> _connections = new();
        private readonly ConcurrentQueue<SimulatedPacket> _outboundQueue = new();
        private readonly ConcurrentQueue<SimulatedPacket> _inboundQueue = new();

        // Statistics
        private long _packetsReceived;
        private long _packetsDropped;
        private long _packetsSent;
        private long _packetsDroppedOutbound;
        private long _packetsCorrupted;
        private long _packetsDelayed;
        private long _bytesReceived;
        private long _bytesSent;
        private DateTime _startTime;

        // State
        private bool _running;
        private bool _disposed;

        /// <summary>
        /// Event raised when statistics update.
        /// </summary>
        public event EventHandler<LocalSimulationStats>? StatsUpdated;

        /// <summary>
        /// Event raised for log messages.
        /// </summary>
        public event EventHandler<string>? LogMessage;

        /// <summary>
        /// Creates a new local simulation service.
        /// </summary>
        public LocalSimulationService(DiagnosticService diagnostics, LocalSimulationConfig config, SimulationConfiguration simConfig)
        {
            _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _simConfig = simConfig ?? throw new ArgumentNullException(nameof(simConfig));

            _config.Validate();
        }

        /// <summary>
        /// Starts the local simulation server.
        /// </summary>
        public async Task<bool> StartAsync()
        {
            if (_running) return true;
            if (_disposed) throw new ObjectDisposedException(nameof(LocalSimulationService));
            if (!_config.Enabled)
            {
                throw new InvalidOperationException("Local simulation is not enabled in configuration");
            }

            try
            {
                _diagnostics.Info("LocalSimulationService", "Starting local simulation server");
                Log("Starting local simulation server...");

                _serverCts = new CancellationTokenSource();
                _startTime = DateTime.UtcNow;

                // Start TCP server
                _tcpServer = new TcpListener(IPAddress.Loopback, _config.SimulatedServerPort);
                _tcpServer.Start();
                _serverTask = Task.Run(() => RunTcpServerAsync(_serverCts.Token), _serverCts.Token);

                // Start UDP server
                _udpServer = new UdpClient(new IPEndPoint(IPAddress.Loopback, _config.SimulatedServerPort));
                _udpTask = Task.Run(() => RunUdpServerAsync(_serverCts.Token), _serverCts.Token);

                // Start packet processing loop
                _ = Task.Run(() => ProcessPacketsAsync(_serverCts.Token), _serverCts.Token);

                // Start stats reporting
                _ = Task.Run(() => ReportStatsAsync(_serverCts.Token), _serverCts.Token);

                _running = true;
                Log($"Local simulation server started on 127.0.0.1:{_config.SimulatedServerPort}");
                _diagnostics.Info("LocalSimulationService", $"Server started on port {_config.SimulatedServerPort}");

                return true;
            }
            catch (Exception ex)
            {
                _diagnostics.Error("LocalSimulationService", "Failed to start server", exception: ex);
                Log($"ERROR: Failed to start server: {ex.Message}");
                await StopAsync();
                return false;
            }
        }

        /// <summary>
        /// Stops the local simulation server.
        /// </summary>
        public async Task StopAsync()
        {
            if (!_running && _serverCts == null) return;

            _diagnostics.Info("LocalSimulationService", "Stopping local simulation server");
            Log("Stopping local simulation server...");

            _running = false;
            _serverCts?.Cancel();

            // Wait for tasks to complete
            var tasks = new[] { _serverTask, _udpTask }.Where(t => t != null).ToArray();
            if (tasks.Length > 0)
            {
                try
                {
                    await Task.WhenAll(tasks.Cast<Task>().ToArray()).WaitAsync(TimeSpan.FromSeconds(5));
                }
                catch (OperationCanceledException)
                {
                    // Expected during shutdown
                }
                catch (TimeoutException)
                {
                    _diagnostics.Warning("LocalSimulationService", "Task wait timed out during shutdown");
                    Log("WARNING: Some tasks did not complete within timeout");
                }
                catch (Exception ex)
                {
                    _diagnostics.Error("LocalSimulationService", "Error waiting for tasks to complete", exception: ex);
                    Log($"ERROR: Waiting for tasks failed: {ex.Message}");
                }
            }

            // Close server sockets
            _tcpServer?.Stop();
            _udpServer?.Close();

            // Clear connections
            foreach (var conn in _connections.Values)
            {
                conn.Dispose();
            }
            _connections.Clear();

            _serverCts?.Dispose();
            _serverCts = null;

            Log("Local simulation server stopped");
            _diagnostics.Info("LocalSimulationService", "Server stopped");
        }

        /// <summary>
        /// Simulates a client connecting to the local server.
        /// </summary>
        public async Task<SimulatedConnection?> ConnectClientAsync(string clientId, int localPort = 0)
        {
            if (!_running) throw new InvalidOperationException("Simulation not running");
            if (!_config.AllowedLocalPorts.Contains(localPort) && localPort != 0)
            {
                throw new ArgumentException($"Port {localPort} not in allowed local ports");
            }

            var connection = new SimulatedConnection(clientId, _diagnostics);
            _connections.TryAdd(clientId, connection);

            // Simulate connection with configured conditions
            await SimulateConnectionAsync(connection);

            return connection;
        }

        /// <summary>
        /// Sends data through the simulation (client -> server direction).
        /// </summary>
        public async Task<int> SendAsync(string clientId, byte[] data, int offset, int count)
        {
            if (!_running) throw new InvalidOperationException("Simulation not running");
            if (!_connections.TryGetValue(clientId, out var connection))
                throw new ArgumentException($"Client {clientId} not connected");

            var sent = await connection.SendAsync(data, offset, count, _simConfig, _random, _randomLock, this);
            if (sent > 0)
            {
                Interlocked.Increment(ref _packetsSent);
                Interlocked.Add(ref _bytesSent, sent);
            }
            return sent;
        }

        /// <summary>
        /// Receives data from the simulation (server -> client direction).
        /// </summary>
        public async Task<int> ReceiveAsync(string clientId, byte[] buffer, int offset, int count)
        {
            if (!_running) throw new InvalidOperationException("Simulation not running");
            if (!_connections.TryGetValue(clientId, out var connection))
                throw new ArgumentException($"Client {clientId} not connected");

            return await connection.ReceiveAsync(buffer, offset, count);
        }

        /// <summary>
        /// Updates simulation configuration at runtime.
        /// </summary>
        public void UpdateConfig(SimulationConfiguration config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            config.Validate();
            _simConfig.LatencyMs = config.LatencyMs;
            _simConfig.JitterMs = config.JitterMs;
            _simConfig.PacketLossPercent = config.PacketLossPercent;
            _simConfig.CorruptionPercent = config.CorruptionPercent;
            _simConfig.InterruptConnection = config.InterruptConnection;
            _simConfig.InterruptIntervalMs = config.InterruptIntervalMs;
            _simConfig.InterruptDurationMs = config.InterruptDurationMs;
            _diagnostics.Info("LocalSimulationService", "Configuration updated", new { config.LatencyMs, config.PacketLossPercent });
        }

        /// <summary>
        /// Records an outbound packet drop for statistics.
        /// </summary>
        internal void RecordOutboundDrop()
        {
            Interlocked.Increment(ref _packetsDroppedOutbound);
        }

        /// <summary>
        /// Gets current statistics.
        /// </summary>
        public LocalSimulationStats GetStats()
        {
            return new LocalSimulationStats
            {
                IsRunning = _running,
                Uptime = DateTime.UtcNow - _startTime,
                ActiveConnections = _connections.Count,
                PacketsSent = _packetsSent,
                PacketsReceived = _packetsReceived,
                PacketsDropped = _packetsDropped + _packetsDroppedOutbound,
                PacketsCorrupted = _packetsCorrupted,
                PacketsDelayed = _packetsDelayed,
                BytesSent = _bytesSent,
                BytesReceived = _bytesReceived,
                OutboundQueueSize = _outboundQueue.Count,
                InboundQueueSize = _inboundQueue.Count
            };
        }

        private async Task RunTcpServerAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var client = await _tcpServer!.AcceptTcpClientAsync().WaitAsync(token);
                    _ = Task.Run(() => HandleTcpClientAsync(client, token), token);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    _diagnostics.Warning("LocalSimulationService", "TCP accept error", exception: ex);
                }
            }
        }

        private async Task HandleTcpClientAsync(TcpClient client, CancellationToken token)
        {
            var clientId = $"tcp_{client.Client.RemoteEndPoint}";
            var connection = new SimulatedConnection(clientId, _diagnostics);
            _connections.TryAdd(clientId, connection);

            try
            {
                var stream = client.GetStream();
                var buffer = new byte[8192];

                while (!token.IsCancellationRequested && client.Connected)
                {
                    int read = await stream.ReadAsync(buffer, 0, buffer.Length, token);
                    if (read <= 0) break;

                    // Apply simulation conditions to inbound data
                    var processed = await ProcessInboundDataAsync(buffer, read, connection);
                    if (processed > 0)
                    {
                        // Echo back for testing (simulated server response)
                        await stream.WriteAsync(buffer, 0, processed, token);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown
            }
            catch (Exception ex)
            {
                _diagnostics.Warning("LocalSimulationService", $"Client {clientId} error", exception: ex);
            }
            finally
            {
                _connections.TryRemove(clientId, out _);
                client.Close();
            }
        }

        private async Task RunUdpServerAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var result = await _udpServer!.ReceiveAsync().WaitAsync(token);
                    var remoteEP = result.RemoteEndPoint;
                    var data = result.Buffer;

                    // Apply simulation to UDP packet
                    var processed = await ProcessInboundDataAsync(data, data.Length, null);
                    if (processed > 0)
                    {
                        await _udpServer.SendAsync(data, processed, remoteEP);
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    _diagnostics.Warning("LocalSimulationService", "UDP receive error", exception: ex);
                }
            }
        }

        private async Task<int> ProcessInboundDataAsync(byte[] data, int length, SimulatedConnection? connection)
        {
            // Simulate packet loss
            if (ShouldDropPacket())
            {
                Interlocked.Increment(ref _packetsDropped);
                return 0;
            }

            // Simulate corruption
            if (ShouldCorruptPacket())
            {
                CorruptData(data, length);
                Interlocked.Increment(ref _packetsCorrupted);
            }

            // Simulate latency/delay
            var delay = CalculateDelay();
            if (delay > 0)
            {
                Interlocked.Increment(ref _packetsDelayed);
                await Task.Delay(delay);
            }

            Interlocked.Increment(ref _packetsReceived);
            Interlocked.Add(ref _bytesReceived, length);
            return length;
        }

        private async Task ProcessPacketsAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                // Process queued outbound packets
                while (_outboundQueue.TryDequeue(out var packet))
                {
                    // Apply conditions and deliver
                    await Task.Delay(1); // Yield
                }

                // Process queued inbound packets
                while (_inboundQueue.TryDequeue(out var packet))
                {
                    // Deliver to connection
                    await Task.Delay(1);
                }

                await Task.Delay(10, token);
            }
        }

        private async Task ReportStatsAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var stats = GetStats();
                    StatsUpdated?.Invoke(this, stats);
                }
                catch (OperationCanceledException)
                {
                    // Expected during shutdown
                    break;
                }
                catch (Exception ex)
                {
                    _diagnostics.Warning("LocalSimulationService", "Stats reporting error", exception: ex);
                }

                await Task.Delay(1000, token);
            }
        }

        private async Task SimulateConnectionAsync(SimulatedConnection connection)
        {
            // Simulate connection establishment with conditions
            var delay = CalculateDelay();
            if (delay > 0) await Task.Delay(delay);

            if (ShouldDropPacket())
            {
                Interlocked.Increment(ref _packetsDropped);
                throw new InvalidOperationException("Connection dropped (simulated packet loss)");
            }

            connection.MarkConnected();
        }

        private bool ShouldDropPacket()
        {
            if (_simConfig.PacketLossPercent <= 0) return false;
            lock (_randomLock)
            {
                return _random.NextDouble() * 100 < _simConfig.PacketLossPercent;
            }
        }

        private bool ShouldCorruptPacket()
        {
            if (_simConfig.CorruptionPercent <= 0) return false;
            lock (_randomLock)
            {
                return _random.NextDouble() * 100 < _simConfig.CorruptionPercent;
            }
        }

        private void CorruptData(byte[] data, int length)
        {
            if (length <= 0) return;
            lock (_randomLock)
            {
                int pos = _random.Next(0, length);
                data[pos] ^= (byte)(1 << _random.Next(0, 8));
            }
        }

        private int CalculateDelay()
        {
            if (_simConfig.LatencyMs <= 0) return 0;

            int baseDelay = _simConfig.LatencyMs;
            int jitter = 0;

            if (_simConfig.JitterMs > 0)
            {
                lock (_randomLock)
                {
                    jitter = _random.Next(-_simConfig.JitterMs, _simConfig.JitterMs + 1);
                }
            }

            return Math.Max(0, baseDelay + jitter);
        }

        private void Log(string message)
        {
            LogMessage?.Invoke(this, $"[{DateTime.Now:HH:mm:ss.fff}] {message}");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _ = StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
            _diagnostics.Info("LocalSimulationService", "Disposed");
        }
    }

    /// <summary>
    /// Represents a simulated client connection.
    /// </summary>
    public sealed class SimulatedConnection : IDisposable
    {
        private readonly string _clientId;
        private readonly DiagnosticService _diagnostics;
        private readonly ConcurrentQueue<byte[]> _receiveBuffer = new();
        private readonly SemaphoreSlim _dataAvailable = new(0);
        private bool _connected;
        private bool _disposed;

        public string ClientId => _clientId;
        public bool IsConnected => _connected;

        public SimulatedConnection(string clientId, DiagnosticService diagnostics)
        {
            _clientId = clientId;
            _diagnostics = diagnostics;
        }

        public async Task<int> SendAsync(byte[] data, int offset, int count, SimulationConfiguration config, Random random, object randomLock, LocalSimulationService service)
        {
            if (!_connected) throw new InvalidOperationException("Not connected");
            if (count <= 0) return 0;

            var packetData = new byte[count];
            Array.Copy(data, offset, packetData, 0, count);

            // Apply outbound simulation conditions
            if (ShouldDrop(config.PacketLossPercent, random, randomLock))
            {
                service.RecordOutboundDrop();
                return 0; // Simulated drop
            }

            if (ShouldCorrupt(config.CorruptionPercent, random, randomLock))
            {
                Corrupt(packetData, random, randomLock);
            }

            var delay = CalculateDelay(config.LatencyMs, config.JitterMs, random, randomLock);
            if (delay > 0)
            {
                await Task.Delay(delay);
            }

            // Queue for server processing
            _receiveBuffer.Enqueue(packetData);
            _dataAvailable.Release();

            return count;
        }

        public async Task<int> ReceiveAsync(byte[] buffer, int offset, int count)
        {
            if (!_connected) throw new InvalidOperationException("Not connected");

            await _dataAvailable.WaitAsync();
            if (_receiveBuffer.TryDequeue(out var data))
            {
                int copyCount = Math.Min(data.Length, count);
                Array.Copy(data, 0, buffer, offset, copyCount);
                return copyCount;
            }
            return 0;
        }

        public void MarkConnected() => _connected = true;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _dataAvailable.Dispose();
        }

        private bool ShouldDrop(double percent, Random random, object randomLock)
        {
            if (percent <= 0) return false;
            lock (randomLock) { return random.NextDouble() * 100 < percent; }
        }

        private bool ShouldCorrupt(double percent, Random random, object randomLock)
        {
            if (percent <= 0) return false;
            lock (randomLock) { return random.NextDouble() * 100 < percent; }
        }

        private void Corrupt(byte[] data, Random random, object randomLock)
        {
            if (data.Length == 0) return;
            lock (randomLock)
            {
                int pos = random.Next(0, data.Length);
                data[pos] ^= (byte)(1 << random.Next(0, 8));
            }
        }

        private int CalculateDelay(int latencyMs, int jitterMs, Random random, object randomLock)
        {
            if (latencyMs <= 0) return 0;
            int jitter = 0;
            if (jitterMs > 0)
            {
                lock (randomLock) { jitter = random.Next(-jitterMs, jitterMs + 1); }
            }
            return Math.Max(0, latencyMs + jitter);
        }
    }

    /// <summary>
    /// Local simulation statistics.
    /// </summary>
    public sealed class LocalSimulationStats
    {
        public bool IsRunning { get; set; }
        public TimeSpan Uptime { get; set; }
        public int ActiveConnections { get; set; }
        public long PacketsSent { get; set; }
        public long PacketsReceived { get; set; }
        public long PacketsDropped { get; set; }
        public long PacketsCorrupted { get; set; }
        public long PacketsDelayed { get; set; }
        public long BytesSent { get; set; }
        public long BytesReceived { get; set; }
        public int OutboundQueueSize { get; set; }
        public int InboundQueueSize { get; set; }
    }
}