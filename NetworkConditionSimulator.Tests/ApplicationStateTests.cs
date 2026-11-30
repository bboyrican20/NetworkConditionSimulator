using System;
using FluentAssertions;
using Xunit;

namespace NetworkConditionSimulator.Tests
{
    public class ApplicationStateTests
    {
        [Fact]
        public void InitialState_IsIdle()
        {
            // Arrange & Act
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();

            // Assert
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Idle);
            state.CanStart.Should().BeTrue();
            state.CanStop.Should().BeFalse();
            state.CanEmergencyRestore.Should().BeFalse();
            state.IsRunning.Should().BeFalse();
            state.IsTerminal.Should().BeFalse();
            state.HasError.Should().BeFalse();
        }

        [Fact]
        public void TryStart_FromIdle_TransitionsToStarting()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();

            // Act
            var result = state.TryStart("Test start");

            // Assert
            result.Should().BeTrue();
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Starting);
            state.StatusMessage.Should().Be("Test start");
            state.CanStart.Should().BeFalse();
        }

        [Fact]
        public void TryStart_FromRunning_ReturnsFalse()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();
            state.TryStart();
            state.ConfirmRunning();

            // Act
            var result = state.TryStart();

            // Assert
            result.Should().BeFalse();
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Running);
        }

        [Fact]
        public void ConfirmRunning_FromStarting_TransitionsToRunning()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();
            state.TryStart();

            // Act
            state.ConfirmRunning("Running now");

            // Assert
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Running);
            state.StatusMessage.Should().Be("Running now");
            state.IsRunning.Should().BeTrue();
            state.CanStop.Should().BeTrue();
            state.CanEmergencyRestore.Should().BeTrue();
        }

        [Fact]
        public void ConfirmRunning_FromInvalidState_Throws()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();

            // Act & Assert
            state.Invoking(s => s.ConfirmRunning()).Should().Throw<InvalidOperationException>();
        }

        [Fact]
        public void TryStop_FromRunning_TransitionsToStopping()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();
            state.TryStart();
            state.ConfirmRunning();

            // Act
            var result = state.TryStop("Stopping now");

            // Assert
            result.Should().BeTrue();
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Stopping);
            state.StatusMessage.Should().Be("Stopping now");
            state.CanStop.Should().BeFalse();
        }

        [Fact]
        public void TryStop_FromIdle_ReturnsFalse()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();

            // Act
            var result = state.TryStop();

            // Assert
            result.Should().BeFalse();
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Idle);
        }

        [Fact]
        public void ConfirmStopped_FromStopping_TransitionsToIdle()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();
            state.TryStart();
            state.ConfirmRunning();
            state.TryStop();

            // Act
            state.ConfirmStopped("Stopped");

            // Assert
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Idle);
            state.StatusMessage.Should().Be("Stopped");
            state.CanStart.Should().BeTrue();
        }

        [Fact]
        public void TryEmergencyRestore_FromRunning_TransitionsToRecovering()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();
            state.TryStart();
            state.ConfirmRunning();

            // Act
            var result = state.TryEmergencyRestore("Emergency!");

            // Assert
            result.Should().BeTrue();
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Recovering);
            state.StatusMessage.Should().Be("Emergency!");
            // CanEmergencyRestore is true in Recovering state (not Idle or Disposed)
            state.CanEmergencyRestore.Should().BeTrue();
        }

        [Fact]
        public void TryEmergencyRestore_FromIdle_ReturnsFalse()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();

            // Act
            var result = state.TryEmergencyRestore();

            // Assert
            result.Should().BeFalse();
        }

        [Fact]
        public void ConfirmRestored_FromRecovering_TransitionsToIdle()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();
            state.TryStart();
            state.ConfirmRunning();
            state.TryEmergencyRestore();

            // Act
            state.ConfirmRestored("Restored");

            // Assert
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Idle);
            state.StatusMessage.Should().Be("Restored");
            state.HasError.Should().BeFalse();
        }

        [Fact]
        public void Fail_FromAnyState_TransitionsToFailed()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();
            var error = new InvalidOperationException("Test error");

            // Act
            state.Fail(error, "Test context");

            // Assert
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Failed);
            state.LastError.Should().Be(error);
            state.HasError.Should().BeTrue();
            state.StatusMessage.Should().Contain("Test context");
            state.IsTerminal.Should().BeTrue();
        }

        [Fact]
        public void TryRecover_FromFailed_TransitionsToIdle()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();
            state.Fail(new Exception("Error"));

            // Act
            var result = state.TryRecover("Recovered");

            // Assert
            result.Should().BeTrue();
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Idle);
            state.HasError.Should().BeFalse();
            state.StatusMessage.Should().Be("Recovered");
        }

        [Fact]
        public void TryRecover_FromIdle_ReturnsFalse()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();

            // Act
            var result = state.TryRecover();

            // Assert
            result.Should().BeFalse();
        }

        [Fact]
        public void Dispose_TransitionsToDisposed()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();

            // Act
            state.Dispose();

            // Assert
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Disposed);
            state.IsTerminal.Should().BeTrue();
        }

        [Fact]
        public void Dispose_FromDisposed_NoEffect()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();
            state.Dispose();

            // Act
            state.Dispose(); // Should not throw

            // Assert
            state.CurrentState.Should().Be(global::NetworkConditionSimulator.Models.State.Disposed);
        }

        [Fact]
        public void StateChangedEvent_FiredOnTransition()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();
            global::NetworkConditionSimulator.Models.State? previous = null;
            global::NetworkConditionSimulator.Models.State? current = null;

            state.StateChanged += (s, e) =>
            {
                previous = e.PreviousState;
                current = e.NewState;
            };

            // Act
            state.TryStart();
            state.ConfirmRunning();

            // Assert
            previous.Should().Be(global::NetworkConditionSimulator.Models.State.Starting);
            current.Should().Be(global::NetworkConditionSimulator.Models.State.Running);
        }

        [Fact]
        public void PropertyChanged_FiredForCanStartCanStopCanEmergencyRestore()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();
            var changedProperties = new System.Collections.Generic.List<string>();

            state.PropertyChanged += (s, e) =>
            {
                changedProperties.Add(e.PropertyName!);
            };

            // Act
            state.TryStart();
            state.ConfirmRunning();
            state.TryStop();
            state.ConfirmStopped();

            // Assert
            changedProperties.Should().Contain(nameof(global::NetworkConditionSimulator.Models.ApplicationState.CanStart));
            changedProperties.Should().Contain(nameof(global::NetworkConditionSimulator.Models.ApplicationState.CanStop));
            changedProperties.Should().Contain(nameof(global::NetworkConditionSimulator.Models.ApplicationState.CanEmergencyRestore));
            changedProperties.Should().Contain(nameof(global::NetworkConditionSimulator.Models.ApplicationState.IsRunning));
        }

        [Fact]
        public void ConcurrentTransitions_Prevented()
        {
            // Arrange
            var state = new global::NetworkConditionSimulator.Models.ApplicationState();

            // Act - Try to start twice rapidly
            var result1 = state.TryStart();
            var result2 = state.TryStart();

            // Assert
            result1.Should().BeTrue();
            result2.Should().BeFalse(); // Second should fail
        }
    }
}