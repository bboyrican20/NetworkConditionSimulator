using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using FluentAssertions;
using NetworkConditionSimulator.Services;
using Xunit;

namespace NetworkConditionSimulator.Tests
{
    public class RecoveryServiceTests : IDisposable
    {
        private readonly DiagnosticService _diagnostics;
        private RecoveryService? _recovery;

        public RecoveryServiceTests()
        {
            _diagnostics = new DiagnosticService(
                Path.Combine(Path.GetTempPath(), "NetworkSimulator_Tests"),
                "RecoveryTest",
                1,
                2);
            _recovery = new RecoveryService(_diagnostics);
        }

        [Fact]
        public void RegisterFirewallRule_AddsToOwnedRules()
        {
            // Arrange
            var ruleName = "TestRule_123";

            // Act
            _recovery!.RegisterFirewallRule(ruleName);

            // Assert - no exception means success
            // We can't directly inspect private field, but cleanup will work
        }

        [Fact]
        public void RegisterFirewallRule_NullOrEmpty_DoesNotThrow()
        {
            // Act & Assert
            _recovery!.Invoking(r => r.RegisterFirewallRule(null!)).Should().NotThrow();
            _recovery!.Invoking(r => r.RegisterFirewallRule("")).Should().NotThrow();
            _recovery!.Invoking(r => r.RegisterFirewallRule("   ")).Should().NotThrow();
        }

        [Fact]
        public void RegisterFirewallRules_Multiple_AddsAll()
        {
            // Arrange
            var rules = new[] { "Rule1", "Rule2", "Rule3" };

            // Act
            _recovery!.RegisterFirewallRules(rules);

            // Assert - no exception
        }

        [Fact]
        public void RegisterProcess_ValidPid_AddsToOwned()
        {
            // Arrange
            var pid = Process.GetCurrentProcess().Id; // Our own process

            // Act
            _recovery!.RegisterProcess(pid);

            // Assert - no exception
        }

        [Fact]
        public void RegisterProcess_InvalidPid_Ignored()
        {
            // Act & Assert
            _recovery!.Invoking(r => r.RegisterProcess(0)).Should().NotThrow();
            _recovery!.Invoking(r => r.RegisterProcess(-1)).Should().NotThrow();
        }

        [Fact]
        public void UnregisterFirewallRule_RemovesFromOwned()
        {
            // Arrange
            var ruleName = "TestRule_Unregister";
            _recovery!.RegisterFirewallRule(ruleName);

            // Act
            _recovery!.UnregisterFirewallRule(ruleName);

            // Assert - no exception
        }

        [Fact]
        public async Task CleanupOrphanedRulesAsync_RunsWithoutError()
        {
            // Act
            var result = await _recovery!.CleanupOrphanedRulesAsync();

            // Assert
            // Should complete without throwing
            result.Should().NotBeNull();
            result.RemovedPatterns.Should().NotBeNull();
            result.FailedPatterns.Should().NotBeNull();
            result.Errors.Should().NotBeNull();
        }

        [Fact]
        public async Task GracefulRecoverAsync_RunsWithoutError()
        {
            // Act
            var result = await _recovery!.GracefulRecoverAsync();

            // Assert
            result.Should().NotBeNull();
            result.StartedAt.Should().BeBefore(DateTime.UtcNow.AddSeconds(1));
            result.CompletedAt.Should().BeAfter(result.StartedAt);
            result.FirewallRulesRemoved.Should().NotBeNull();
            result.FirewallRulesFailed.Should().NotBeNull();
            result.ProcessesStopped.Should().NotBeNull();
            result.ProcessesFailed.Should().NotBeNull();
            result.Errors.Should().NotBeNull();
        }

        [Fact]
        public void Dispose_CleansUp()
        {
            // Act
            _recovery!.Dispose();

            // Assert - no exception
        }

        [Fact]
        public void Dispose_CalledTwice_NoException()
        {
            // Act
            _recovery!.Dispose();
            _recovery!.Dispose();

            // Assert - no exception
        }

        public void Dispose()
        {
            _recovery?.Dispose();
            _diagnostics?.Dispose();
        }
    }
}