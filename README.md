# Network Condition Simulator - Research Tool

A professional Windows application for controlled network condition testing, designed for network engineering research and defensive security testing.

## Features

### Network Condition Simulation
- **Latency Injection** (0-5000ms base delay)
- **Jitter** (±0-5000ms variance on latency)
- **Packet Loss** (0-100% random drop)
- **Packet Corruption** (0-100% bit-flip errors)
- **Connection Interruption** (periodic block/restore cycles)

### Three Simulation Backends
1. **Local Simulation (Default, Safe)** - Isolated localhost mock client/server environment
   - No administrator privileges required
   - No kernel driver
   - No system-wide firewall modification
   - Configurable latency, jitter, packet loss, connection failures
   - Rejects external destinations
   - Repeatable test scenarios with measurable results

2. **WinDivert Backend** - Kernel-level packet filtering for true system-wide manipulation
   - Full packet manipulation (latency, jitter, loss, corruption)
   - Requires Administrator privileges and WinDivert driver
   - Real network traffic interception

3. **Windows Firewall Backend** - Connection interruption only
   - No driver required
   - Requires Administrator privileges
   - Limited to connection blocking

### Safety Features
- **Emergency Restore** button - Instantly restores all network settings with verification
- **Administrator enforcement** - Only required for system-wide backends
- **Automatic cleanup** on application close
- **Real-time monitoring** - Live packet/byte statistics
- **Configuration validation** - Prevents invalid parameters before execution
- **Structured diagnostic logging** - Timestamped, exportable, with log rotation
- **Dependency verification** - Checks WinDivert binary authenticity

### Research Tools
- **Auto port detection** - Finds game ports via netstat
- **Custom WinDivert filters** - Target specific traffic
- **Comprehensive logging** - Timestamped, color-coded log
- **Built-in research notes** - Technical documentation included
- **Export diagnostics** - JSON, CSV, or text format

## Requirements

- **Windows 10/11** (x64)
- **Administrator privileges** (required only for WinDivert/Firewall backends)
- **.NET 8 Runtime** (included in self-contained build)
- **WinDivert driver** (for WinDivert backend only - optional)

## Installation

### Option 1: Build from Source
```powershell
cd C:\WINDOWS\system32\NetworkConditionSimulator
.\build.ps1
```

### Option 2: Quick Build & Run
```powershell
.\build.ps1 -Run
```

### Option 3: Clean Build with Tests
```powershell
.\build.ps1 -Clean -Test
```

### Option 4: Download from GitHub Releases
1. Go to [GitHub Releases](https://github.com/<your-repo>/releases)
2. Download `NetworkConditionSimulator.exe` (self-contained)
3. Run as needed (Admin only required for system-wide backends)

## Usage Guide

### 1. Launch Application
- **Local Simulation (Default)**: Double-click `NetworkConditionSimulator.exe` - no admin needed
- **System-wide Backends**: Right-click → "Run as Administrator"

### 2. Select Backend
- **Local Simulation** (Recommended for research): Safe, isolated, no system changes
- **WinDivert**: Full features, requires admin + driver
- **Windows Firewall**: Interrupt only, requires admin

### 3. Select Network Adapter (System-wide backends only)
- Choose your active adapter (Ethernet/WiFi) from dropdown
- Click "Detect Ports" to auto-find game connections
- Start target application first for best detection

### 4. Configure Network Conditions

| Parameter | Range | Description | Backends |
|-----------|-------|-------------|----------|
| **Latency** | 0-5000ms | Base delay added to each packet | WinDivert, Local |
| **Jitter** | 0-5000ms | Random variance ±ms on latency | WinDivert, Local |
| **Packet Loss** | 0-100% | Percentage of packets randomly dropped | WinDivert, Local |
| **Corruption** | 0-100% | Percentage of packets with bit errors | WinDivert only |
| **Interrupt** | On/Off | Periodic connection block/restore | All |
| **Interval** | 1-300s | Time between interruption cycles | All |
| **Duration** | 100ms-Interval | How long connection stays blocked | All |

### 5. Local Simulation Settings
- **Server Port**: Local port for mock server (default 7777)
- **Reject External Destinations**: Prevents accidental external traffic

### 6. Start Simulation
- Click **START** to apply conditions
- Monitor live statistics in the Monitoring panel
- Check Log tab for detailed activity
- Resource usage shown in real-time

### 7. Emergency Restore
- Click **EMERGENCY RESTORE** anytime to instantly revert all changes
- Also triggers on application close if simulation active
- Reports verified cleanup results

### 8. Export Diagnostics
- Click **Export Diagnostics** to save logs as JSON, CSV, or Text
- Includes all events, statistics, and resource usage

## Architecture

### Local Simulation Backend (Default)
```
┌─────────────────────────────────────────────────────────┐
│                    Application                           │
│  ┌─────────────────┐    ┌──────────────────────────┐   │
│  │  Local Client   │───▶│  LocalSimulationService  │   │
│  │  (Your Code)    │    │  ┌────────────────────┐  │   │
│  └─────────────────┘    │  │ Mock TCP/UDP Server │  │   │
│                         │  │  • Latency/Jitter   │  │   │
│                         │  │  • Packet Loss      │  │   │
│                         │  │  • Corruption       │  │   │
│                         │  │  • Interruption     │  │   │
│                         │  └────────────────────┘  │   │
│                         └──────────────────────────┘   │
│                                                          │
│  No Admin • No Driver • No Firewall • Localhost Only   │
└─────────────────────────────────────────────────────────┘
```

### WinDivert Backend
```
┌─────────────────────────────────────────────────────────┐
│                    Application (Admin)                   │
│  ┌─────────────────┐    ┌──────────────────────────┐   │
│  │ WinDivertSim    │───▶│    WinDivert Driver      │   │
│  │ (Userspace)     │    │  (WinDivert64.sys)       │   │
│  │  • Filter       │    │  • Intercepts packets   │   │
│  │  • Queue/Delay  │    │  • Passes to userspace  │   │
│  │  • Modify/Drop  │    │  • Recalculates checksum│   │
│  └─────────────────┘    └──────────────────────────┘   │
│                                                          │
│  Requires Admin • Kernel Driver • System-wide          │
└─────────────────────────────────────────────────────────┘
```

## Safety & Ethics

### Important Legal Warning

This tool is for **educational and defensive research purposes only**:

- ✅ Authorized penetration testing with written permission
- ✅ CTF competitions and security research
- ✅ Network engineering education
- ✅ Game development testing (your own game)
- ✅ Local isolated testing with the Local Simulation backend

- ❌ Testing on live game servers without permission
- ❌ Exploiting duplication for unfair advantage
- ❌ Distributing exploit methods
- ❌ Selling cheat tools or methods
- ❌ Interfering with other players' experience

**Responsible Disclosure**: If you discover a genuine vulnerability, report it to the developers through official channels.

## Project Structure

```
NetworkConditionSimulator/
├── NetworkConditionSimulator.csproj       # Main project
├── NetworkConditionSimulator.Tests/       # Automated tests
│   └── NetworkConditionSimulator.Tests.csproj
├── Program.cs                             # Entry point with global exception handling
├── MainForm.cs                            # Main UI logic with state management
├── MainForm.Designer.cs                   # UI designer with new controls
├── WinDivertSimulator.cs                  # WinDivert backend
├── Models/
│   ├── SimulationConfiguration.cs         # Shared config model
│   └── ApplicationState.cs                # State machine
├── Services/
│   ├── LocalSimulationService.cs          # Isolated localhost backend
│   ├── DiagnosticService.cs               # Centralized logging
│   ├── ConfigurationValidator.cs          # Config validation
│   ├── RecoveryService.cs                 # Emergency recovery
│   └── DependencyVerificationService.cs   # Binary verification
├── ResearchNotes.md                       # Technical documentation
├── app.manifest                           # Admin manifest
├── build.ps1                              # Build script with tests
└── README.md                              # This file
```

## Documentation

- **AUDIT_REPORT.md** - Security and safety audit findings
- **CHANGELOG.md** - Version history
- **TEST_RESULTS.md** - Test execution results
- **SAFETY_REPORT.md** - Safety analysis and recommendations

## Troubleshooting

### Local Simulation Not Starting
```
Error: "Local simulation is not enabled in configuration"
Fix: Ensure Local Simulation backend is selected in dropdown
```

### WinDivert Not Starting
```
Error: "The system cannot find the file specified"
Fix: 
1. Ensure running as Administrator
2. Check WinDivert64.sys in output directory
3. Check antivirus not blocking driver
4. Or use Local Simulation backend instead (no driver needed)
```

### "Access Denied" on netsh
```
Fix: Run as Administrator (required for firewall backend only)
```

### No Game Ports Detected
```
1. Start target application and join a server
2. Click "Detect Ports" again
3. Manually enter filter if needed
4. Check Windows Firewall allows the application
```

### Simulation Not Affecting Target
```
1. Verify correct adapter selected (system-wide backends)
2. Check filter matches target traffic (Wireshark)
3. Try bidirectional filter (inbound + outbound)
4. Ensure correct backend selected
5. For local testing, use Local Simulation backend
```

## References

- [WinDivert Documentation](https://reqrypt.org/windivert-doc.html)
- [Clumsy Network Emulator](https://jagt.github.io/clumsy/)
- [.NET 8 Documentation](https://docs.microsoft.com/dotnet/)

## License

MIT License - See LICENSE file for details.

---

**Built for network engineering research and defensive security testing.**
**Default Local Simulation backend enables safe testing without system modifications.**