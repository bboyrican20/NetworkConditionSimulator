# Network Condition Simulator - ROB RUN Research Tool

A professional Windows application for controlled network condition testing, designed for investigating the alleged item duplication exploit in ROB RUN through network manipulation.

## Features

### Network Condition Simulation
- **Latency Injection** (0-5000ms base delay)
- **Jitter** (±0-5000ms variance on latency)
- **Packet Loss** (0-100% random drop)
- **Packet Corruption** (0-100% bit-flip errors)
- **Connection Interruption** (periodic block/restore cycles)

### Dual Backend Architecture
1. **WinDivert Backend** (Full Features) - Kernel-level packet filtering for true latency, jitter, loss, corruption
2. **Windows Firewall Backend** (Fallback) - Connection interruption only, no driver required

### Safety Features
- **Emergency Restore** button - Instantly restores all network settings
- **Administrator enforcement** - Runs with required privileges
- **Automatic cleanup** on application close
- **Real-time monitoring** - Live packet/byte statistics

### Research Tools
- **Auto port detection** - Finds ROB RUN game ports via netstat
- **Custom WinDivert filters** - Target specific game traffic
- **Comprehensive logging** - Timestamped, color-coded log
- **Built-in research notes** - Technical documentation included

## Requirements

- **Windows 10/11** (x64)
- **Administrator privileges** (required for network modification)
- **.NET 8 Runtime** (included in self-contained build)
- **WinDivert driver** (for full features - auto-installed via NuGet)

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

### Option 3: Clean Build
```powershell
.\build.ps1 -Clean -Run
```

## Usage Guide

### 1. Launch as Administrator
- Right-click `NetworkConditionSimulator.exe` → "Run as Administrator"
- Or run `build.ps1 -Run` from elevated PowerShell

### 2. Select Network Adapter
- Choose your active adapter (Ethernet/WiFi) from dropdown
- Click "Detect Ports" to auto-find ROB RUN connections
- Start ROB RUN game first for best detection

### 3. Configure Network Conditions

| Parameter | Range | Description |
|-----------|-------|-------------|
| **Latency** | 0-5000ms | Base delay added to each packet |
| **Jitter** | 0-5000ms | Random variance ±ms on latency |
| **Packet Loss** | 0-100% | Percentage of packets randomly dropped |
| **Corruption** | 0-100% | Percentage of packets with bit errors |
| **Interrupt** | On/Off | Periodic connection block/restore |
| **Interval** | 1-300s | Time between interruption cycles |
| **Duration** | 100ms-Interval | How long connection stays blocked |

### 4. Choose Backend
- **WinDivert (Recommended)**: Full feature support, requires driver
- **Firewall Only**: Connection interruption only, no driver needed

### 5. Start Simulation
- Click **START** to apply conditions
- Monitor live statistics in the Monitoring panel
- Check Log tab for detailed activity

### 6. Emergency Restore
- Click **EMERGENCY RESTORE** anytime to instantly revert all changes
- Also triggers on application close if simulation active

## Research Methodology

### Testing Protocol for Duplication Investigation

1. **Baseline Capture**
   - Start game, join server
   - Run Wireshark capture (filter: game ports)
   - Document normal inventory operations

2. **Incremental Testing**
   ```
   Test 1: Latency only (100ms → 500ms → 1000ms → 2000ms)
   Test 2: Jitter only (±50ms → ±200ms → ±500ms)
   Test 3: Packet Loss (0.5% → 1% → 5% → 10%)
   Test 4: Connection Interrupt (100ms/10s → 500ms/5s → 1000ms/3s)
   Test 5: Combined conditions
   ```

3. **Duplication Verification**
   For each suspected duplication:
   - ✅ **Relog** - Item persists after disconnect/reconnect
   - ✅ **Trade Test** - Transfer to alt account succeeds
   - ✅ **Drop Test** - Can drop and pickup duplicated item
   - ✅ **Server Query** - Inventory API shows increased count
   - ✅ **Cross-Client** - Visible on different device/client

4. **Documentation**
   - Record exact network conditions
   - Capture Wireshark pcap
   - Screenshot inventory before/after
   - Note exact action sequence

### Distinguishing Visual Glitch vs Real Duplication

| Indicator | Visual Glitch | Real Duplication |
|-----------|---------------|------------------|
| Relog | Disappears | Persists |
| Trade to alt | Fails/vanishes | Succeeds, both have item |
| Drop & pickup | Can't pickup ghost | Can pickup, count increases |
| Server API | Shows 1 | Shows 2+ |
| Restart client | Resets | Persists |

## Technical Architecture

### WinDivert Implementation
```
Packet Flow:
1. WinDivert driver intercepts matching packets (filter)
2. Userspace service receives packet via WinDivertRecv()
3. Apply conditions:
   - Loss: Random drop
   - Corruption: Bit-flip in payload
   - Latency: Queue with release timer
   - Interrupt: Drop all during block window
4. Recalculate checksums (WinDivertHelperCalcChecksums)
5. Reinject via WinDivertSend()
```

### Filter Syntax Examples
```bash
# Game ports 7777-7778 TCP/UDP
outbound && (tcp.DstPort >= 7777 && tcp.DstPort <= 7778 || udp.DstPort >= 7777 && udp.DstPort <= 7778)

# Specific process (requires PID)
outbound && tcp.DstPort == 7777

# All game traffic bidirectional
(outbound || inbound) && (tcp.Port == 7777 || udp.Port == 7777)
```

## Troubleshooting

### WinDivert Not Starting
```
Error: "The system cannot find the file specified"
Fix: 
1. Ensure running as Administrator
2. Check WinDivert64.sys in output directory
3. Install WinDivert: `dotnet add package WinDivert`
4. Check antivirus not blocking driver
```

### "Access Denied" on netsh
```
Fix: Run as Administrator (required for firewall rules)
```

### No Game Ports Detected
```
1. Start ROB RUN and join a server
2. Click "Detect Ports" again
3. Manually enter filter if needed
4. Check Windows Firewall allows game
```

### Simulation Not Affecting Game
```
1. Verify correct adapter selected
2. Check filter matches game traffic (Wireshark)
3. Try bidirectional filter (inbound + outbound)
4. Ensure WinDivert backend selected
```

## Legal & Ethical Notice

⚠️ **IMPORTANT LEGAL WARNING**

This tool is for **educational and defensive research purposes only**:

- ✅ Authorized penetration testing with written permission
- ✅ CTF competitions and security research
- ✅ Network engineering education
- ✅ Game development testing (your own game)

- ❌ Testing on live game servers without permission
- ❌ Exploiting duplication for unfair advantage
- ❌ Distributing exploit methods
- ❌ Selling cheat tools or methods
- ❌ Interfering with other players' experience

**Responsible Disclosure**: If you discover a genuine vulnerability, report it to the game developers through official channels.

## Project Structure

```
NetworkConditionSimulator/
├── NetworkConditionSimulator.csproj   # Project file
├── Program.cs                         # Entry point
├── MainForm.cs                        # Main UI logic
├── MainForm.Designer.cs               # UI designer
├── WinDivertSimulator.cs              # WinDivert backend
├── ResearchNotes.md                   # Technical documentation
├── app.manifest                       # Admin manifest
├── build.ps1                          # Build script
└── README.md                          # This file
```

## References

- [WinDivert Documentation](https://reqrypt.org/windivert-doc.html)
- [Clumsy Network Emulator](https://jagt.github.io/clumsy/)
- [ROB RUN Steam Page](https://store.steampowered.com/app/4262460/ROB_RUN/)
- [ROB RUN IL2CPP SDK](https://github.com/InsideExploit/rob-run-sdk)
- [Unity Networking Overview](https://docs.unity.com/multiplayer/)

## License

MIT License - See LICENSE file for details.

---

**Built for network engineering research and defensive security testing.**