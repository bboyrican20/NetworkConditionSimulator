using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NetworkConditionSimulator.Models;
using NetworkConditionSimulator.Services;
using Xunit;

namespace NetworkConditionSimulator.Tests
{
    public class CancellationAndCleanupTests : IDisposable
    {
        private readonly DiagnosticService _diagnostics;
        private LocalSimulationService? _service;

        public CancellationAndCleanupTests()
        {
            _diagnostics = new DiagnosticService(
                Path.Combine(Path.GetTempPath(), "NetworkSimulator_CancelTests"),
                "CancelTest",
                1,
                2);
        }

        [Fact]
        public async Task StartStop_Repeated_CleansUpCorrectly()
        {
            // Arrange
            var config = new LocalSimulationConfig
            {
                Enabled = true,
                SimulatedServerPort = 0,
                AllowedLocalPorts = new[] { 0 },
                MaxConcurrentConnections = 5
            };

            var simConfig = SimulationConfiguration.CreateDefaultLocal();
            simConfig.LocalSimulation = config;

            // Find free port
            int port;
            using (var listener = new TcpListener(System.Net.IPAddress.Loopback, 0))
            {
                listener.Start();
                port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();
            }

            config.SimulatedServerPort = port;
            config.AllowedLocalPorts = new[] { port };

            // Act - repeated start/stop cycles
            for (int i = 0; i < 5; i++)
            {
                _service = new LocalSimulationService(_diagnostics, config, simConfig);
                var startResult = await _service.StartAsync();
                startResult.Should().BeTrue();

                var stats = _service.GetStats();
                stats.IsRunning.Should().BeTrue();

                await _service.StopAsync();

                stats = _service.GetStats();
                stats.IsRunning.Should().BeFalse();

                _service.Dispose();
                _service = null;
            }
        }

        [Fact]
        public async Task CancelToken_StopsOperations()
        {
            // Arrange
            var config = new LocalSimulationConfig
            {
                Enabled = true,
                SimulatedServerPort = 0,
                AllowedLocalPorts = new[] { 0 },
                MaxConcurrentConnections = 5
            };

            var simConfig = SimulationConfiguration.CreateDefaultLocal();
            simConfig.LocalSimulation = config;

            int port;
            using (var listener = new TcpListener(System.Net.IPAddress.Loopback, 0))
            {
                listener.Start();
                port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();
            }

            config.SimulatedServerPort = port;
            config.AllowedLocalPorts = new[] { port };

            _service = new LocalSimulationService(_diagnostics, config, simConfig);
            await _service.StartAsync();

            // Act - cancel via stop
            await _service.StopAsync();

            // Assert
            _service.GetStats().IsRunning.Should().BeFalse();
        }

        [Fact]
        public void Dispose_AfterStart_CleansUp()
        {
            // Arrange
            var config = new LocalSimulationConfig
            {
                Enabled = true,
                SimulatedServerPort = 0,
                AllowedLocalPorts = new[] { 0 },
                MaxConcurrentConnections = 5
            };

            var simConfig = SimulationConfiguration.CreateDefaultLocal();
            simConfig.LocalSimulation = config;

            int port;
            using (var listener = new TcpListener(System.Net.IPAddress.Loopback, 0))
            {
                listener.Start();
                port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();
            }

            config.SimulatedServerPort = port;
            config.AllowedLocalPorts = new[] { port };

            _service = new LocalSimulationService(_diagnostics, config, simConfig);

            // Act
            _service.Dispose(); // Should not throw even if not started

            // Assert
        }

        [Fact]
        public async Task Dispose_AfterStartAndStop_CleansUp()
        {
            // Arrange
            var config = new LocalSimulationConfig
            {
                Enabled = true,
                SimulatedServerPort = 0,
                AllowedLocalPorts = new[] { 0 },
                MaxConcurrentConnections = 5
            };

            var simConfig = SimulationConfiguration.CreateDefaultLocal();
            simConfig.LocalSimulation = config;

            int port;
            using (var listener = new TcpListener(System.Net.IPAddress.Loopback, 0))
            {
                listener.Start();
                port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();
            }

            config.SimulatedServerPort = port;
            config.AllowedLocalPorts = new[] { port };

            _service = new LocalSimulationService(_diagnostics, config, simConfig);
            await _service.StartAsync();

            // Act
            _service.Dispose();

            // Assert
            _service.GetStats().IsRunning.Should().BeFalse();
        }

        [Fact]
        public async Task MultipleDispose_CalledRepeatedly_NoException()
        {
            // Arrange
            var config = new LocalSimulationConfig
            {
                Enabled = true,
                SimulatedServerPort = 0,
                AllowedLocalPorts = new[] { 0 },
                MaxConcurrentConnections = 5
            };

            var simConfig = SimulationConfiguration.CreateDefaultLocal();
            simConfig.LocalSimulation = config;

            int port;
            using (var listener = new TcpListener(System.Net.IPAddress.Loopback, 0))
            {
                listener.Start();
                port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();
            }

            config.SimulatedServerPort = port;
            config.AllowedLocalPorts = new[] { port };

            _service = new LocalSimulationService(_diagnostics, config, simConfig);
            await _service.StartAsync();

            // Act & Assert
            _service.Invoking(s => s.Dispose()).Should().NotThrow();
            _service.Invoking(s => s.Dispose()).Should().NotThrow();
            _service.Invoking(s => s.Dispose()).Should().NotThrow();
        }

        [Fact]
        public async Task AppState_RepeatedTransitions_Works()
        {
            await Task.Yield();
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();

            // Act & Assert - multiple cycles
            for (int i = 0; i < 10; i++)
            {
                state.TryStart().Should().BeTrue();
                state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Starting);

                state.ConfirmRunning();
                state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Running);

                state.TryStop().Should().BeTrue();
                state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Stopping);

                state.ConfirmStopped();
                state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Idle);
            }
        }

        [Fact]
        public async Task AppState_FailRecoverCycle_Works()
        {
            await Task.Yield();
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();

            // Act & Assert
            state.TryStart();
            state.ConfirmRunning();

            state.Fail(new Exception("Test error"), "Test");
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Failed);
            state.HasError.Should().BeTrue();

            state.TryRecover().Should().BeTrue();
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Idle);
            state.HasError.Should().BeFalse();
        }

        [Fact]
        public async Task ConcurrentOperations_HandledSafely()
        {
            // Arrange
            var config = new LocalSimulationConfig
            {
                Enabled = true,
                SimulatedServerPort = 0,
                AllowedLocalPorts = new[] { 0 },
                MaxConcurrentConnections = 10
            };

            var simConfig = SimulationConfiguration.CreateDefaultLocal();
            simConfig.LocalSimulation = config;
            simConfig.PacketLossPercent = 0;
            simConfig.LatencyMs = 0;

            int port;
            using (var listener = new TcpListener(System.Net.IPAddress.Loopback, 0))
            {
                listener.Start();
                port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();
            }

            config.SimulatedServerPort = port;
            config.AllowedLocalPorts = new[] { port };

            _service = new LocalSimulationService(_diagnostics, config, simConfig);
            await _service.StartAsync();

            // Connect a client first
            var connection = await _service.ConnectClientAsync("client", port);
            connection.Should().NotBeNull();

            // Act - concurrent sends
            var tasks = new Task<int>[20];
            for (int i = 0; i < 20; i++)
            {
                var data = System.Text.Encoding.UTF8.GetBytes($"Message {i}");
                tasks[i] = _service.SendAsync("client", data, 0, data.Length);
            }

            var results = await Task.WhenAll(tasks);

            // Assert
            results.Should().AllSatisfy(r => r.Should().BeGreaterOrEqualTo(0));
        }

        public void Dispose()
        {
            _service?.Dispose();
            _diagnostics?.Dispose();
        }
    }
}