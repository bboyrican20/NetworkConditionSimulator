# Changelog

All notable changes to Network Condition Simulator will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [2.0.0] - 2026-11-29 - Major Safety & Reliability Refactor

### Added
- **LocalSimulationService** - Isolated localhost mock client/server backend (DEFAULT)
  - No administrator privileges required
  - No kernel driver required
  - No system-wide firewall modifications
  - Configurable latency, jitter, packet loss, corruption, interruption
  - Rejects external destinations by default (compile-time enforced)
  - Repeatable test scenarios with measurable results
  - Statistics tracking: packets sent/received/dropped/corrupted/delayed, bytes
- **ApplicationState** - Centralized state machine
  - States: Idle, Starting, Running, Stopping, Recovering, Failed, Disposed
  - Prevents invalid transitions
  - UI synchronization via INotifyPropertyChanged
- **ConfigurationValidator** - Centralized configuration validation
  - Validates all simulation parameters
  - Cross-field validation (jitter ≤ latency, duration < interval)
  - Backend-specific requirements
  - Authorized destination checking (mandatory for local sim)
  - LocalSimulationConfig nested validation via Validator.TryValidateObject
- **DiagnosticService** - Structured diagnostic logging
  - Timestamped events with severity levels (Info, Warning, Error, Critical)
  - Thread-safe with concurrent queue
  - Log file rotation (configurable size and count)
  - Exception details with stack traces
  - Export to JSON, CSV, or Text
  - Resource usage statistics
  - Sensitive data redaction (passwords, tokens, keys)
- **RecoveryService** - Centralized emergency recovery
  - Tracks owned firewall rules and processes
  - Verifies cleanup results before reporting success
  - Never claims success when verification fails
  - Detailed recovery status reporting
  - Orphaned rule cleanup with pattern matching
- **DependencyVerificationService** - Native binary safety
  - File existence and size verification (unusual sizes = ERROR)
  - Digital signature verification (Authenticode) - REQUIRED for verification
  - SHA256 hash verification against known good releases (placeholder)
  - OS compatibility checks (Windows 10+ x64)
  - Publisher trust validation (Reqrypt Inc., Basil Hendroff, WinDivert)
  - Missing/untrusted signatures = backend NOT verified
- **SimulationConfiguration** - Shared configuration model
  - Safe defaults for local simulation
  - Validated loading/saving
  - Backend-specific configurations
- **Automated Test Suite** (NetworkConditionSimulator.Tests) - **106 tests**
  - Configuration validation tests (23)
  - Application state machine tests (19)
  - Local simulation behavior tests (15) (+5 safety tests for localhost isolation)
  - Recovery service tests (9)
  - Diagnostic service tests (12)
  - Dependency verification tests (6)
  - Cancellation and cleanup tests (8)
  - Error recovery tests (9)
  - **Total: 106 tests passing**

### Changed
- **MainForm.cs** - Complete rewrite with new architecture
  - Local simulation as DEFAULT backend
  - ApplicationState integration for UI synchronization
  - ConfigurationValidator integration
  - DiagnosticService for all logging
  - RecoveryService for emergency restore
  - DependencyVerificationService for WinDivert validation
  - Proper async/await throughout
  - Removed silent exception swallowing (fixed empty catch blocks)
  - Added export diagnostics button
  - Added resource usage indicators
  - Added backend status indicators
  - **Removed game port detection / external packet targeting**
  - Driver status shows "N/A (Local Sim - No Driver Required)" for local sim
- **Program.cs** - Safety-first startup
  - Removed mandatory admin requirement
  - Global exception handling (UI, non-UI, task scheduler)
  - Startup dependency validation (OS version, .NET runtime)
  - Crash logging with stack traces
  - DiagnosticService initialization first
  - **Fixed empty catch block at Clipboard.SetText (line 219)**
- **MainForm.Designer.cs** - Enhanced UI
  - Backend selector dropdown (Local/WinDivert/Firewall)
  - Local simulation configuration panel
  - Resource usage group (memory, threads, handles)
  - Driver verification status with tooltip
  - Admin status indicator
  - Export diagnostics button
  - Emergency restore with verification feedback
- **WinDivertSimulator.cs** - Safety improvements
  - Full IDisposable pattern with finalizer
  - ReaderWriterLockSlim for handle synchronization
  - SortedSet priority queue for delayed packets
  - Comprehensive bounds checking in GetPayloadOffset
  - All P/Invoke methods have SetLastError=true
  - Config validation in UpdateConfig with ArgumentOutOfRangeException
  - Tasks initialized in Start() not constructor
  - _cts no longer readonly (fixed CS0191)
- **LocalSimulationService.cs** - Empty catch block fixed
  - Proper error logging in Task.WhenAll.WaitAsync catch
  - Added _packetsSent, _bytesSent, _packetsDroppedOutbound counters
  - RecordOutboundDrop() method for outbound drop tracking
  - GetStats() aggregates inbound + outbound drops
- **NetworkConditionSimulator.csproj** - Modern .NET 8
  - Nullable reference types enabled
  - Compiler warnings enabled (WarningLevel 5)
  - Unused package references removed
  - WinDivert binaries marked as optional (Condition="Exists()")
  - Debug symbols embedded for crash reports
  - Test project excluded from main build
- **.github/workflows/build.yml** - CI/CD pipeline
  - Test project restore in both build and test jobs
  - Proper artifact uploads (exe only, full with driver)
  - Test results (TRX) uploaded as artifacts

### Fixed
- CS0191: readonly _cts field reassignment in Dispose
- Task.WaitAll overload ambiguity
- Unused variable 'corrupted' warning
- WinDivert NuGet package doesn't exist - removed PackageReference
- Struct layout/P/Invoke mismatches for WinDivert 2.2.0
- Build failures on GitHub Actions (environment differences)
- Emergency restore now verifies outcome before reporting success
- Firewall cleanup now only affects rules created by this application
- Configuration validation prevents invalid application states
- Background operations no longer freeze UI
- Automatic safety timeouts on all blocking operations
- Meaningful error messages for all failure modes
- **CS8602/CS8604 nullable warnings - added null checks**
- **CS1998 missing await - added await Task.Yield()**
- **CS0117/CS0426 type resolution - qualified with namespace**
- **Empty catch blocks in LocalSimulationService.cs:154 and Program.cs:219**

### Security
- Default backend changed to local simulation (no admin, no driver, no firewall)
- WinDivert binary verification before loading (signatures REQUIRED)
- Sensitive data redaction in logs
- No credentials or tokens ever stored or logged
- Emergency restore verified cleanup
- Privilege minimization by default
- **Local simulation rejects ALL external destinations**
- **Game targeting / external packet controls REMOVED**

---

## Version History Summary

| Version | Date | Type | Key Changes |
|---------|------|------|-------------|
| 2.0.0 | 2026-11-29 | Major | Complete safety/refactor, local sim default, 106 tests, signature verification, empty catch blocks fixed, game targeting removed, PacketLossPercent default=0 |
| 1.0.0 | 2024-12-01 | Initial | WinDivert backend, firewall fallback, basic features |

---

## Upgrade Notes

### From 1.x to 2.0
- **Breaking**: Default backend is now Local Simulation (was WinDivert)
- **Breaking**: Admin no longer required by default
- **New**: Backend selection via dropdown in UI
- **New**: Configuration validation with detailed errors
- **New**: Export diagnostics capability
- **New**: Emergency restore with verification
- **New**: WinDivert signature verification (binaries without valid signatures will not load)
- **Removed**: Game port auto-detection, external packet targeting
- **Config**: Existing configs will work but should be re-validated

### Migration Steps
1. Rebuild with `.\build.ps1 -Clean`
2. Run tests with `.\build.ps1 -Test`
3. Launch application - Local Simulation selected by default
4. For system-wide testing, select WinDivert backend and run as Admin (requires verified binaries)