using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using FluentAssertions;
using NetworkConditionSimulator.Models;
using NetworkConditionSimulator.Services;
using Xunit;

namespace NetworkConditionSimulator.Tests
{
    public class LocalSimulationTests : IDisposable
    {
        private readonly DiagnosticService _diagnostics;
        private LocalSimulationService? _service;

        public LocalSimulationTests()
        {
            _diagnostics = new DiagnosticService(
                Path.Combine(Path.GetTempPath(), "NetworkSimulator_Tests"),
                "Test",
                1,
                2);
        }

        [Fact]
        public async Task StartAsync_ValidConfig_StartsSuccessfully()
        {
            // Arrange
            var config = new LocalSimulationConfig
            {
                Enabled = true,
                SimulatedServerPort = 0, // Auto-assign
                AllowedLocalPorts = new[] { 0 }, // Will be updated
                MaxConcurrentConnections = 5
            };

            var simConfig = SimulationConfiguration.CreateDefaultLocal();
            simConfig.LocalSimulation = config;

            // Find a free port
            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();

                config.SimulatedServerPort = port;
                config.AllowedLocalPorts = new[] { port };

                _service = new LocalSimulationService(_diagnostics, config, simConfig);

                // Act
                var result = await _service.StartAsync();

                // Assert
                result.Should().BeTrue();
                _service.GetStats().IsRunning.Should().BeTrue();
            }
        }

        [Fact]
        public async Task StartAsync_DisabledConfig_Throws()
        {
            // Arrange
            var config = new LocalSimulationConfig { Enabled = false };
            var simConfig = SimulationConfiguration.CreateDefaultLocal();
            simConfig.LocalSimulation = config;

            _service = new LocalSimulationService(_diagnostics, config, simConfig);

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() => _service.StartAsync());
        }

        [Fact]
        public async Task StopAsync_AfterStart_StopsCleanly()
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

            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();

                config.SimulatedServerPort = port;
                config.AllowedLocalPorts = new[] { port };

                _service = new LocalSimulationService(_diagnostics, config, simConfig);
                await _service.StartAsync();

                // Act
                await _service.StopAsync();

                // Assert
                _service.GetStats().IsRunning.Should().BeFalse();
            }
        }

        [Fact]
        public async Task ConnectClientAsync_ValidClient_ReturnsConnection()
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

            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();

                config.SimulatedServerPort = port;
                config.AllowedLocalPorts = new[] { port };

                _service = new LocalSimulationService(_diagnostics, config, simConfig);
                await _service.StartAsync();

                // Act
                var connection = await _service.ConnectClientAsync("test_client", port);

                // Assert
                connection.Should().NotBeNull();
                connection!.IsConnected.Should().BeTrue();
                connection.ClientId.Should().Be("test_client");
            }
        }

        [Fact]
        public async Task SendReceiveAsync_RoundTrip_Works()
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
            simConfig.PacketLossPercent = 0; // No loss for this test
            simConfig.LatencyMs = 0;
            simConfig.JitterMs = 0;

            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();

                config.SimulatedServerPort = port;
                config.AllowedLocalPorts = new[] { port };

                _service = new LocalSimulationService(_diagnostics, config, simConfig);
                await _service.StartAsync();

                var connection = await _service.ConnectClientAsync("test_client", port);
                connection.Should().NotBeNull();

                var sendData = System.Text.Encoding.UTF8.GetBytes("Hello, World!");
                var receiveBuffer = new byte[1024];

                // Act
                int sent = await _service.SendAsync("test_client", sendData, 0, sendData.Length);
                int received = await _service.ReceiveAsync("test_client", receiveBuffer, 0, receiveBuffer.Length);

                // Assert
                sent.Should().Be(sendData.Length);
                received.Should().Be(sendData.Length);
                System.Text.Encoding.UTF8.GetString(receiveBuffer, 0, received).Should().Be("Hello, World!");
            }
        }

        [Fact]
        public async Task PacketLoss_Simulated_PacketsDropped()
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
            // Use 0% packet loss for connection establishment, then increase for send test
            simConfig.PacketLossPercent = 0; // No loss for connection
            simConfig.LatencyMs = 0;
            simConfig.JitterMs = 0;

            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();

                config.SimulatedServerPort = port;
                config.AllowedLocalPorts = new[] { port };

                _service = new LocalSimulationService(_diagnostics, config, simConfig);
                await _service.StartAsync();

                var connection = await _service.ConnectClientAsync("test_client", port);
                connection.Should().NotBeNull();

                // Now increase packet loss for send test (100% loss)
                var highLossConfig = SimulationConfiguration.CreateDefaultLocal();
                highLossConfig.LocalSimulation = config;
                highLossConfig.PacketLossPercent = 100; // 100% loss for send
                highLossConfig.LatencyMs = 0;
                highLossConfig.JitterMs = 0;
                _service.UpdateConfig(highLossConfig);

                var sendData = System.Text.Encoding.UTF8.GetBytes("Test");
                var receiveBuffer = new byte[1024];

                // Act - send multiple packets, some should be dropped
                int totalSent = 0;
                int dropped = 0;
                for (int i = 0; i < 20; i++)
                {
                    int sent = await _service.SendAsync("test_client", sendData, 0, sendData.Length);
                    totalSent += sent;
                    if (sent == 0) dropped++;
                }

                // Assert - some packets should be dropped
                dropped.Should().BeGreaterThan(0);
                var stats = _service.GetStats();
                stats.PacketsDropped.Should().BeGreaterThan(0);
            }
        }

        [Fact]
        public async Task Latency_Simulated_DelayAdded()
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
            simConfig.PacketLossPercent = 0;
            simConfig.LatencyMs = 50; // 50ms latency
            simConfig.JitterMs = 0;

            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();

                config.SimulatedServerPort = port;
                config.AllowedLocalPorts = new[] { port };

                _service = new LocalSimulationService(_diagnostics, config, simConfig);
                await _service.StartAsync();

                var connection = await _service.ConnectClientAsync("test_client", port);
                connection.Should().NotBeNull();

                var sendData = System.Text.Encoding.UTF8.GetBytes("Latency test");
                var receiveBuffer = new byte[1024];

                // Act
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int sent = await _service.SendAsync("test_client", sendData, 0, sendData.Length);
                int received = await _service.ReceiveAsync("test_client", receiveBuffer, 0, receiveBuffer.Length);
                sw.Stop();

                // Assert
                sent.Should().Be(sendData.Length);
                received.Should().Be(sendData.Length);
                sw.ElapsedMilliseconds.Should().BeGreaterOrEqualTo(40); // At least latency - some tolerance
            }
        }

        [Fact]
        public async Task UpdateConfig_Runtime_ChangesApplied()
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
            simConfig.LatencyMs = 10;

            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();

                config.SimulatedServerPort = port;
                config.AllowedLocalPorts = new[] { port };

                _service = new LocalSimulationService(_diagnostics, config, simConfig);
                await _service.StartAsync();

                // Act - use 0% packet loss for connection, other settings can be updated
                var newConfig = SimulationConfiguration.CreateDefaultLocal();
                newConfig.LatencyMs = 200;
                newConfig.JitterMs = 50;
                newConfig.PacketLossPercent = 0; // No packet loss during connection

                _service.UpdateConfig(newConfig);

                // Assert - config should be updated
                var connection = await _service.ConnectClientAsync("test_client2", port);
                connection.Should().NotBeNull();
            }
        }

        [Fact]
        public void GetStats_ReturnsCorrectValues()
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

            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();

                config.SimulatedServerPort = port;
                config.AllowedLocalPorts = new[] { port };

                _service = new LocalSimulationService(_diagnostics, config, simConfig);

                // Act - before start
                var statsBefore = _service.GetStats();

                // Assert
                statsBefore.IsRunning.Should().BeFalse();
                statsBefore.ActiveConnections.Should().Be(0);
            }
        }

        [Fact]
        public async Task Dispose_CleansUpResources()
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

            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();

                config.SimulatedServerPort = port;
                config.AllowedLocalPorts = new[] { port };

                _service = new LocalSimulationService(_diagnostics, config, simConfig);
                await _service.StartAsync();

                // Act
                _service.Dispose();

                // Assert
                _service.GetStats().IsRunning.Should().BeFalse();
            }
        }

        [Fact]
        public async Task MultipleConnections_HandledCorrectly()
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

            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();

                config.SimulatedServerPort = port;
                config.AllowedLocalPorts = new[] { port };

                _service = new LocalSimulationService(_diagnostics, config, simConfig);
                await _service.StartAsync();

                // Act - create multiple connections
                var conn1 = await _service.ConnectClientAsync("client1", port);
                var conn2 = await _service.ConnectClientAsync("client2", port);
                var conn3 = await _service.ConnectClientAsync("client3", port);

                // Assert
                conn1.Should().NotBeNull();
                conn2.Should().NotBeNull();
                conn3.Should().NotBeNull();

                var stats = _service.GetStats();
                stats.ActiveConnections.Should().BeGreaterOrEqualTo(3);
            }
        }

        public void Dispose()
        {
            _service?.Dispose();
            _diagnostics?.Dispose();
        }
    }
}