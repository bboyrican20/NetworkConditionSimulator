using System;
using System.IO;
using FluentAssertions;
using NetworkConditionSimulator.Models;
using NetworkConditionSimulator.Services;
using Xunit;

namespace NetworkConditionSimulator.Tests
{
    public class DependencyVerificationTests
    {
        private readonly string _testDir;

        public DependencyVerificationTests()
        {
            _testDir = Path.Combine(Path.GetTempPath(), "NetworkSimulator_DepTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_testDir);
        }

        [Fact]
        public void Verify_LocalSimulation_ReturnsUnsupported()
        {
            // Act
            var result = DependencyVerificationService.Verify(SimulationBackend.LocalSimulation, _testDir);

            // Assert
            result.Should().NotBeNull();
            result.Backend.Should().Be(SimulationBackend.LocalSimulation);
            result.VerificationState.Should().Be(VerificationState.Unsupported);
            result.IsVerified.Should().BeFalse(); // Unsupported != Verified
            result.Errors.Should().BeEmpty();
            result.Infos.Should().Contain(i => i.Contains("no native dependencies"));
        }

        [Fact]
        public void Verify_WinDivert_MissingFiles_ReturnsNotVerified()
        {
            // Act
            var result = DependencyVerificationService.Verify(SimulationBackend.WinDivert, _testDir);

            // Assert
            result.Should().NotBeNull();
            result.Backend.Should().Be(SimulationBackend.WinDivert);
            result.IsVerified.Should().BeFalse();
            result.Errors.Should().Contain(e => e.Contains("NOT FOUND"));
        }

        [Fact]
        public void Verify_WinDivert_WithDummyFiles_ChecksSizes()
        {
            // Arrange - create dummy files with wrong sizes
            File.WriteAllBytes(Path.Combine(_testDir, "WinDivert.dll"), new byte[100]); // Too small
            File.WriteAllBytes(Path.Combine(_testDir, "WinDivert64.sys"), new byte[100]); // Too small

            // Act
            var result = DependencyVerificationService.Verify(SimulationBackend.WinDivert, _testDir);

            // Assert
            result.IsVerified.Should().BeFalse();
            result.Errors.Should().Contain(e => e.Contains("unusual"));
        }

        [Fact]
        public void Verify_WinDivert_WithReasonableSizes_PassesSizeCheck()
        {
            // Arrange - create files with reasonable sizes
            File.WriteAllBytes(Path.Combine(_testDir, "WinDivert.dll"), new byte[200_000]); // ~200KB
            File.WriteAllBytes(Path.Combine(_testDir, "WinDivert64.sys"), new byte[50_000]); // ~50KB

            // Act
            var result = DependencyVerificationService.Verify(SimulationBackend.WinDivert, _testDir);

            // Assert
            result.Errors.Should().NotContain(e => e.Contains("size"));
            // May still fail on signature/hash but size check should pass
        }

        [Fact]
        public void Verify_GetSummary_ReturnsFormattedString()
        {
            // Arrange
            var result = DependencyVerificationService.Verify(SimulationBackend.LocalSimulation, _testDir);

            // Act
            var summary = result.GetSummary();

            // Assert - new format uses VerificationState enum
            summary.Should().Contain("Backend: LocalSimulation");
            summary.Should().Contain("Verification State: Unsupported");
            summary.Should().Contain("Errors: 0");
            summary.Should().Contain("Warnings: 0");
        }

        [Fact]
        public void Verify_OSVersion_ChecksMinimum()
        {
            // This test depends on the actual OS, but we can verify it runs
            var result = DependencyVerificationService.Verify(SimulationBackend.LocalSimulation, _testDir);

            // Should have OS info in infos
            result.Infos.Should().Contain(i => i.Contains("OS Version"));
        }

        [Fact]
        public void Verify_64BitOS_ChecksArchitecture()
        {
            var result = DependencyVerificationService.Verify(SimulationBackend.LocalSimulation, _testDir);

            if (Environment.Is64BitOperatingSystem)
            {
                result.Infos.Should().Contain(i => i.Contains("64-bit OS confirmed"));
            }
            else
            {
                result.Errors.Should().Contain(e => e.Contains("32-bit OS not supported"));
            }
        }
    }
}