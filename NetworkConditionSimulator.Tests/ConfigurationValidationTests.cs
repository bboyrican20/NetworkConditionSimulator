using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using FluentAssertions;
using NetworkConditionSimulator.Models;
using ValExc = NetworkConditionSimulator.Services.ValidationException;
using NetworkConditionSimulator.Services;
using Xunit;

namespace NetworkConditionSimulator.Tests
{
    public class ConfigurationValidationTests
    {
        [Fact]
        public void ValidLocalSimulationConfig_PassesValidation()
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeTrue();
            result.Errors.Should().BeEmpty();
        }

        [Fact]
        public void ValidWinDivertConfig_PassesValidation()
        {
            // Arrange
            var config = SimulationConfiguration.CreateWinDivert();

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeTrue();
        }

        [Fact]
        public void ValidFirewallConfig_PassesValidation()
        {
            // Arrange
            var config = SimulationConfiguration.CreateFirewallOnly();

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeTrue();
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(5001)]
        public void LatencyOutOfRange_FailsValidation(int latency)
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.LatencyMs = latency;

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeFalse();
            result.Errors.Should().Contain(e => e.Contains("Latency"));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(101)]
        public void PacketLossOutOfRange_FailsValidation(double loss)
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.PacketLossPercent = loss;

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeFalse();
            result.Errors.Should().Contain(e => e.Contains("Packet loss"));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(101)]
        public void CorruptionOutOfRange_FailsValidation(double corruption)
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.CorruptionPercent = corruption;

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeFalse();
            result.Errors.Should().Contain(e => e.Contains("Corruption"));
        }

        [Fact]
        public void JitterExceedsLatency_FailsValidation()
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.LatencyMs = 100;
            config.JitterMs = 200;

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeFalse();
            result.Errors.Should().Contain(e => e.Contains("Jitter"));
        }

        [Fact]
        public void InterruptDurationExceedsInterval_FailsValidation()
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.InterruptConnection = true;
            config.InterruptIntervalMs = 1000;
            config.InterruptDurationMs = 2000;

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeFalse();
            result.Errors.Should().Contain(e => e.Contains("duration"));
        }

        [Fact]
        public void InterruptIntervalTooShort_FailsValidation()
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.InterruptConnection = true;
            config.InterruptIntervalMs = 500; // Below 1000 minimum

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeFalse();
            result.Errors.Should().Contain(e => e.Contains("interval"));
        }

        [Fact]
        public void LocalSimulationDisabled_NoLocalConfigRequired()
        {
            // Arrange
            var config = SimulationConfiguration.CreateWinDivert();
            config.LocalSimulation.Enabled = false;

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeTrue();
        }

        [Fact]
        public void LocalSimulationEnabled_RequiresAllowedPorts()
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.LocalSimulation.AllowedLocalPorts = Array.Empty<int>();

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeFalse();
            result.Errors.Should().Contain(e => e.Contains("allowed local port"));
        }

        [Fact]
        public void LocalSimulationEnabled_ServerPortMustBeInAllowedPorts()
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.LocalSimulation.SimulatedServerPort = 9999;
            config.LocalSimulation.AllowedLocalPorts = new[] { 7777, 7778 };

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeFalse();
            result.Errors.Should().Contain(e => e.Contains("Server port must be in allowed"));
        }

        [Fact]
        public void LocalSimulation_PortOutOfRange_FailsValidation()
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.LocalSimulation.SimulatedServerPort = 80; // Below 1024

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeFalse();
        }

        [Fact]
        public void WinDivert_RequiresFilter()
        {
            // Arrange
            var config = SimulationConfiguration.CreateWinDivert();
            config.WinDivertFilter = "";

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeFalse();
            result.Errors.Should().Contain(e => e.Contains("filter"));
        }

        [Fact]
        public void FirewallOnly_WarnsWhenNoInterrupt()
        {
            // Arrange
            var config = SimulationConfiguration.CreateFirewallOnly();
            config.InterruptConnection = false;

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeTrue(); // Warning only, not error
            result.Warnings.Should().Contain(w => w.Contains("interrupt"));
        }

        [Fact]
        public void LargeQueueWithShortTimeout_Warns()
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.MaxQueueSize = 60000;
            config.OperationTimeoutMs = 5000; // Must be >= 1000 (Range attribute), but < 10000 to trigger warning

            // Act
            var result = ConfigurationValidator.Validate(config);

            // Assert
            result.IsValid.Should().BeTrue();
            result.Warnings.Should().Contain(w => w.Contains("Large queue"));
        }

        [Fact]
        public void ValidConfig_ThrowIfInvalid_DoesNotThrow()
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            var result = ConfigurationValidator.Validate(config);

            // Act & Assert
            result.Invoking(r => r.ThrowIfInvalid()).Should().NotThrow();
        }

        [Fact]
        public void InvalidConfig_ThrowIfInvalid_Throws()
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.LatencyMs = -1;
            var result = ConfigurationValidator.Validate(config);

            // Act & Assert
            result.Invoking(r => r.ThrowIfInvalid()).Should().Throw<ValExc>();
        }

        [Fact]
        public void AuthorizedDestinations_LocalOnlyFilter_Passes()
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.WinDivertFilter = "outbound && ip.dst == 127.0.0.1";

            // Act
            var result = ConfigurationValidator.ValidateAuthorizedDestinations(config);

            // Assert
            result.IsValid.Should().BeTrue();
        }

        [Fact]
        public void AuthorizedDestinations_NoAddressRestriction_Warns()
        {
            // Arrange
            var config = SimulationConfiguration.CreateDefaultLocal();
            config.WinDivertFilter = "outbound"; // No IP restriction

            // Act
            var result = ConfigurationValidator.ValidateAuthorizedDestinations(config);

            // Assert
            result.IsValid.Should().BeTrue();
            result.Warnings.Should().Contain(w => w.Contains("external"));
        }
    }
}