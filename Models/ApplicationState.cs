using System;
using System.ComponentModel;

namespace NetworkConditionSimulator.Models
{
    /// <summary>
    /// Centralized application state machine.
    /// Prevents invalid transitions and keeps UI synchronized with actual state.
    /// </summary>
    public sealed class ApplicationState : INotifyPropertyChanged
    {
        private State _currentState = State.Idle;
        private string _statusMessage = "Idle";
        private Exception? _lastError;
        private bool _isTransitioning;

        /// <summary>
        /// Current application state.
        /// </summary>
        public State CurrentState
        {
            get => _currentState;
            private set
            {
                if (_currentState != value)
                {
                    var previous = _currentState;
                    _currentState = value;
                    OnPropertyChanged(nameof(CurrentState));
                    OnPropertyChanged(nameof(CanStart));
                    OnPropertyChanged(nameof(CanStop));
                    OnPropertyChanged(nameof(CanEmergencyRestore));
                    OnPropertyChanged(nameof(IsRunning));
                    OnPropertyChanged(nameof(IsTerminal));
                    StateChanged?.Invoke(this, new StateChangedEventArgs(previous, value));
                }
            }
        }

        /// <summary>
        /// Human-readable status message.
        /// </summary>
        public string StatusMessage
        {
            get => _statusMessage;
            private set
            {
                if (_statusMessage != value)
                {
                    _statusMessage = value;
                    OnPropertyChanged(nameof(StatusMessage));
                }
            }
        }

        /// <summary>
        /// Last error that caused a transition to Failed state.
        /// </summary>
        public Exception? LastError
        {
            get => _lastError;
            private set
            {
                _lastError = value;
                OnPropertyChanged(nameof(LastError));
                OnPropertyChanged(nameof(HasError));
            }
        }

        /// <summary>
        /// Whether an error has occurred.
        /// </summary>
        public bool HasError => _lastError != null;

        /// <summary>
        /// Whether the application is actively simulating.
        /// </summary>
        public bool IsRunning => CurrentState == State.Running;

        /// <summary>
        /// Whether the application is in a terminal state (Failed or Disposed).
        /// </summary>
        public bool IsTerminal => CurrentState == State.Failed || CurrentState == State.Disposed;

        /// <summary>
        /// Whether START action is allowed.
        /// </summary>
        public bool CanStart => CurrentState == State.Idle && !_isTransitioning;

        /// <summary>
        /// Whether STOP action is allowed.
        /// </summary>
        public bool CanStop => CurrentState == State.Running && !_isTransitioning;

        /// <summary>
        /// Whether EMERGENCY RESTORE action is allowed.
        /// </summary>
        public bool CanEmergencyRestore => CurrentState != State.Idle && CurrentState != State.Disposed && !_isTransitioning;

        /// <summary>
        /// Event raised when state changes.
        /// </summary>
        public event EventHandler<StateChangedEventArgs>? StateChanged;

        /// <summary>
        /// Standard property changed notification.
        /// </summary>
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Attempts to transition to Starting state.
        /// </summary>
        /// <returns>True if transition succeeded.</returns>
        public bool TryStart(string? message = null)
        {
            if (_isTransitioning) return false;

            lock (this)
            {
                if (!CanStart) return false;
                _isTransitioning = true;
            }

            try
            {
                CurrentState = State.Starting;
                StatusMessage = message ?? "Starting simulation...";
                LastError = null;
                return true;
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        /// <summary>
        /// Transitions to Running state after successful start.
        /// </summary>
        public void ConfirmRunning(string? message = null)
        {
            if (CurrentState != State.Starting)
                throw new InvalidOperationException($"Cannot confirm running from {CurrentState} state");

            CurrentState = State.Running;
            StatusMessage = message ?? "Simulation running";
        }

        /// <summary>
        /// Attempts to transition to Stopping state.
        /// </summary>
        /// <returns>True if transition succeeded.</returns>
        public bool TryStop(string? message = null)
        {
            if (_isTransitioning) return false;

            lock (this)
            {
                if (!CanStop) return false;
                _isTransitioning = true;
            }

            try
            {
                CurrentState = State.Stopping;
                StatusMessage = message ?? "Stopping simulation...";
                return true;
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        /// <summary>
        /// Transitions to Idle after successful stop.
        /// </summary>
        public void ConfirmStopped(string? message = null)
        {
            if (CurrentState != State.Stopping)
                throw new InvalidOperationException($"Cannot confirm stopped from {CurrentState} state");

            CurrentState = State.Idle;
            StatusMessage = message ?? "Idle";
        }

        /// <summary>
        /// Attempts emergency restore transition.
        /// </summary>
        /// <returns>True if transition succeeded.</returns>
        public bool TryEmergencyRestore(string? message = null)
        {
            if (_isTransitioning) return false;

            lock (this)
            {
                if (!CanEmergencyRestore) return false;
                _isTransitioning = true;
            }

            try
            {
                CurrentState = State.Recovering;
                StatusMessage = message ?? "Emergency restore in progress...";
                return true;
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        /// <summary>
        /// Transitions to Idle after successful emergency restore.
        /// </summary>
        public void ConfirmRestored(string? message = null)
        {
            if (CurrentState != State.Recovering)
                throw new InvalidOperationException($"Cannot confirm restored from {CurrentState} state");

            CurrentState = State.Idle;
            StatusMessage = message ?? "Restored - Idle";
            LastError = null;
        }

        /// <summary>
        /// Transitions to Failed state with error details.
        /// </summary>
        public void Fail(Exception error, string? context = null)
        {
            _isTransitioning = false; // Allow transition from any state
            CurrentState = State.Failed;
            LastError = error;
            StatusMessage = $"Failed: {context ?? error.Message}";
        }

        /// <summary>
        /// Transitions to Disposed state (terminal).
        /// </summary>
        public void Dispose()
        {
            if (CurrentState == State.Disposed) return;
            CurrentState = State.Disposed;
            StatusMessage = "Disposed";
        }

        /// <summary>
        /// Attempts to recover from Failed state to Idle.
        /// </summary>
        public bool TryRecover(string? message = null)
        {
            if (CurrentState != State.Failed) return false;
            if (_isTransitioning) return false;

            lock (this)
            {
                _isTransitioning = true;
            }

            try
            {
                CurrentState = State.Idle;
                StatusMessage = message ?? "Recovered - Idle";
                LastError = null;
                return true;
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    /// <summary>
    /// Application state enumeration.
    /// </summary>
    public enum State
    {
        /// <summary>
        /// Initial state, ready to start.
        /// </summary>
        Idle,

        /// <summary>
        /// Starting simulation, validating configuration, initializing backend.
        /// </summary>
        Starting,

        /// <summary>
        /// Actively simulating network conditions.
        /// </summary>
        Running,

        /// <summary>
        /// Gracefully stopping simulation, cleaning up resources.
        /// </summary>
        Stopping,

        /// <summary>
        /// Emergency restore in progress - forcing cleanup.
        /// </summary>
        Recovering,

        /// <summary>
        /// An error occurred, simulation cannot continue.
        /// </summary>
        Failed,

        /// <summary>
        /// Application is shutting down, all resources released.
        /// </summary>
        Disposed
    }

    /// <summary>
    /// Event arguments for state change notifications.
    /// </summary>
    public sealed class StateChangedEventArgs : EventArgs
    {
        public State PreviousState { get; }
        public State NewState { get; }

        public StateChangedEventArgs(State previous, State current)
        {
            PreviousState = previous;
            NewState = current;
        }
    }
}