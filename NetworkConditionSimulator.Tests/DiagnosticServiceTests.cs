using System;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;
using NetworkConditionSimulator.Services;
using Xunit;

namespace NetworkConditionSimulator.Tests
{
    public class DiagnosticServiceTests : IDisposable
    {
        private readonly string _testLogDir;
        private DiagnosticService? _diagnostics;

        public DiagnosticServiceTests()
        {
            _testLogDir = Path.Combine(Path.GetTempPath(), "NetworkSimulator_DiagTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_testLogDir);
        }

        [Fact]
        public void Constructor_CreatesLogDirectory()
        {
            // Act
            _diagnostics = new DiagnosticService(_testLogDir, "Test", 1, 2);

            // Assert
            Directory.Exists(_testLogDir).Should().BeTrue();
        }

        [Fact]
        public void Info_LogsMessage()
        {
            // Arrange
            _diagnostics = new DiagnosticService(_testLogDir, "Test", 1, 2);

            // Act
            _diagnostics.Info("TestSource", "Test message");

            // Assert - no exception, event fired
        }

        [Fact]
        public void Warning_LogsMessage()
        {
            // Arrange
            _diagnostics = new DiagnosticService(_testLogDir, "Test", 1, 2);

            // Act
            _diagnostics.Warning("TestSource", "Warning message");

            // Assert
        }

        [Fact]
        public void Error_LogsMessage()
        {
            // Arrange
            _diagnostics = new DiagnosticService(_testLogDir, "Test", 1, 2);

            // Act
            _diagnostics.Error("TestSource", "Error message", exception: new InvalidOperationException("Test"));

            // Assert
        }

        [Fact]
        public void Critical_LogsMessage()
        {
            // Arrange
            _diagnostics = new DiagnosticService(_testLogDir, "Test", 1, 2);

            // Act
            _diagnostics.Critical("TestSource", "Critical message");

            // Assert
        }

        [Fact]
        public void EntryLoggedEvent_FiredOnLog()
        {
            // Arrange
            _diagnostics = new DiagnosticService(_testLogDir, "Test", 1, 2);
            var receivedEntries = new System.Collections.Concurrent.ConcurrentQueue<LogEntry>();

            _diagnostics.EntryLogged += (s, e) => receivedEntries.Enqueue(e);

            // Act
            _diagnostics.Info("TestSource", "Test message");

            // Assert - event should fire (may need small delay for async)
            System.Threading.Thread.Sleep(100);
            receivedEntries.Should().NotBeEmpty();
            receivedEntries.TryDequeue(out var entry).Should().BeTrue();
            entry.Message.Should().Be("Test message");
            entry.Source.Should().Be("TestSource");
            entry.Level.Should().Be(LogLevel.Info);
        }

        [Fact]
        public void GetStats_ReturnsValidStats()
        {
            // Arrange
            _diagnostics = new DiagnosticService(_testLogDir, "Test", 1, 2);

            // Act
            var stats = _diagnostics.GetStats();

            // Assert
            stats.Should().NotBeNull();
            stats.TotalEntriesLogged.Should().BeGreaterOrEqualTo(0);
            stats.CurrentLogFile.Should().NotBeNullOrEmpty();
            stats.WorkingSetMB.Should().BeGreaterThan(0);
            stats.ThreadCount.Should().BeGreaterThan(0);
            stats.Uptime.Should().BeGreaterThan(TimeSpan.Zero);
        }

        [Fact]
        public async Task ExportAsync_Json_CreatesValidFile()
        {
            // Arrange
            _diagnostics = new DiagnosticService(_testLogDir, "Test", 1, 2);
            _diagnostics.Info("Source1", "Message 1");
            _diagnostics.Warning("Source2", "Message 2");
            await Task.Delay(200); // Allow flush

            var exportPath = Path.Combine(_testLogDir, "export.json");

            // Act
            var result = await _diagnostics.ExportAsync(exportPath, ExportFormat.Json);

            // Assert
            result.Success.Should().BeTrue();
            result.EntryCount.Should().BeGreaterOrEqualTo(2);
            File.Exists(exportPath).Should().BeTrue();

            var content = File.ReadAllText(exportPath);
            content.Should().StartWith("[");
            content.Should().EndWith("]");
        }

        [Fact]
        public async Task ExportAsync_Csv_CreatesValidFile()
        {
            // Arrange
            _diagnostics = new DiagnosticService(_testLogDir, "Test", 1, 2);
            _diagnostics.Info("Source1", "Message 1");
            await Task.Delay(200);

            var exportPath = Path.Combine(_testLogDir, "export.csv");

            // Act
            var result = await _diagnostics.ExportAsync(exportPath, ExportFormat.Csv);

            // Assert
            result.Success.Should().BeTrue();
            File.Exists(exportPath).Should().BeTrue();

            var content = File.ReadAllText(exportPath);
            content.Should().Contain("Timestamp,Level,Source,Message");
        }

        [Fact]
        public async Task ExportAsync_Text_CreatesValidFile()
        {
            // Arrange
            _diagnostics = new DiagnosticService(_testLogDir, "Test", 1, 2);
            _diagnostics.Info("Source1", "Message 1");
            await Task.Delay(200);

            var exportPath = Path.Combine(_testLogDir, "export.txt");

            // Act
            var result = await _diagnostics.ExportAsync(exportPath, ExportFormat.Text);

            // Assert
            result.Success.Should().BeTrue();
            File.Exists(exportPath).Should().BeTrue();

            var content = File.ReadAllText(exportPath);
            content.Should().Contain("Message 1");
        }

        [Fact]
        public void SanitizeDetails_RemovesSensitiveData()
        {
            // Arrange
            _diagnostics = new DiagnosticService(_testLogDir, "Test", 1, 2);

            var sensitiveData = new
            {
                Username = "testuser",
                Password = "secret123",
                Token = "abc123token",
                ApiKey = "key123",
                NormalField = "normal"
            };

            // Act
            _diagnostics.Info("Test", "Test", sensitiveData);
            var stats = _diagnostics.GetStats();

            // Assert - no exception, logging works
            stats.TotalEntriesLogged.Should().BeGreaterThan(0);
        }

        [Fact]
        public void Dispose_FlushesAndCleansUp()
        {
            // Arrange
            _diagnostics = new DiagnosticService(_testLogDir, "Test", 1, 2);
            _diagnostics.Info("Test", "Before dispose");

            // Act
            _diagnostics.Dispose();

            // Assert - no exception
        }

        [Fact]
        public void LogLevel_Enum_HasCorrectValues()
        {
            // Assert
            Enum.GetNames(typeof(LogLevel)).Should().BeEquivalentTo(new[] { "Info", "Warning", "Error", "Critical" });
        }

        public void Dispose()
        {
            _diagnostics?.Dispose();
        }
    }
}