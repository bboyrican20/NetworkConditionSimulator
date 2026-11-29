# ROB RUN Network Research - Technical Notes

## Game Information
- **Game**: ROB RUN (Steam App ID: 4262460)
- **Engine**: Unity (IL2CPP backend) - [Confirmed via SDK dump](https://github.com/InsideExploit/rob-run-sdk)
- **Genre**: Multiplayer Survival
- **Networking**: Likely Unity Netcode/Transport or custom TCP/UDP

---

## Theoretical Exploit Mechanism: Network Desynchronization Duplication

### How Item Duplication via Network Manipulation Works (THEORETICAL)

**Core Concept**: The exploit exploits a **race condition** between client-side prediction and server-authoritative inventory validation.

```
Normal Flow:
1. Client: "Move Item A from Slot 1 to Slot 2" → Local prediction (instant UI update)
2. Client → Server: Send inventory action packet (sequence #N)
3. Server: Validate action, update authoritative state
4. Server → Client: Acknowledge (ACK) + Updated inventory state
5. Client: Reconcile - if match, keep; if mismatch, rollback to server state

Exploit Flow (Lag Switch / Packet Loss):
1. Client: "Move Item A from Slot 1 to Slot 2" → Local prediction
2. Client → Server: Send action packet (sequence #N) 
3. [LAG SWITCH ACTIVATES - Connection interrupted]
4. Server: NEVER receives packet #N
5. Client: Local prediction shows item in Slot 2 (Slot 1 now empty)
6. [LAG SWITCH DEACTIVATES - Connection restored]
7. Client: Resends packet #N (or sends new action #N+1)
8. Server: Receives action, processes it
9. Server → Client: ACK + "Item moved to Slot 2"
10. Client: Already shows item in Slot 2 → No rollback needed
11. **BUT**: If client also had a pending "drop item" or "trade" action
    that WAS acknowledged during the lag window...
```

### Specific Duplication Scenarios (THEORETICAL - Not Verified)

#### Scenario A: "Ghost Item" Duplication
1. Player has **Item X** in backpack (Slot 5)
2. Lag switch activates → Connection blocked
3. Player moves Item X from Slot 5 → Slot 6 (client predicts)
4. Player moves Item X from Slot 6 → Slot 5 (client predicts, back to original)
5. Lag switch deactivates
6. Server receives: "Move Slot5→Slot6" then "Move Slot6→Slot5"
7. Server processes both → Item ends in Slot 5
8. **Exploit**: If player *also* opened a trade window / chest / drop action
   during the lag window that the server DID process...
   - Server sees: Item moved to chest (ACKed)
   - Client sees: Item still in backpack (never got rollback)
   - Result: Item exists in BOTH places

#### Scenario B: Transaction Replay (Sequence Number Confusion)
1. Client sends "Drop Item" (seq #100)
2. Lag switch blocks ACK from server
3. Client times out, resends "Drop Item" (seq #101 - new sequence)
4. Server receives #100, processes drop, sends ACK #100
5. Server receives #101, thinks it's NEW drop, processes again
6. Result: Item dropped twice (or duplicated in inventory if rollback fails)

#### Scenario C: State Divergence (Inventory vs World)
1. Lag switch activates
2. Player drops item on ground (client predicts: item on ground, removed from inv)
3. Server never gets drop packet
4. Player picks up DIFFERENT item (server processes this)
5. Lag switch deactivates
6. Server receives original drop packet → spawns item on ground
7. Player now has: original item (never dropped on server) + new item + ground item

---

## ⚠️ VERIFICATION STATUS

**ALL ABOVE SCENARIOS ARE THEORETICAL AND UNVERIFIED**

| Scenario | Verified? | Evidence |
|----------|-----------|----------|
| Ghost Item Duplication | ❌ No | Theoretical only |
| Transaction Replay | ❌ No | Theoretical only |
| State Divergence | ❌ No | Theoretical only |

**No actual duplication has been observed or verified using this tool.**

---

## Why Ethernet vs WiFi Matters (THEORETICAL)

| Factor | Ethernet | WiFi |
|--------|----------|------|
| **Bufferbloat** | Lower, predictable | Higher, variable |
| **Packet Loss** | Rare (<0.1%) | Common (1-5%) |
| **Jitter** | <1ms | 5-50ms |
| **Interrupt Control** | Precise (driver level) | Unreliable (OS manages) |
| **NAT Behavior** | Consistent | May renegotiate on reconnect |

**Theoretical Explanation**: 
- WiFi's natural packet loss/jitter may **mask** the exploit's artificial interruption
- Ethernet's stability makes the "lag window" more detectable by anti-cheat
- Some lag switch tools work at **NDIS driver level** (Ethernet) vs **user-space** (WiFi)
- WiFi power management may interfere with precise timing

---

## Server-Side Detection Vectors (KNOWN FROM INDUSTRY)

Games detect lag switching via:
1. **Sequence Gap Analysis**: Missing sequence numbers = lag switch
2. **RTT Anomaly Detection**: Sudden 5000ms+ RTT spikes
3. **Action Rate Limiting**: Too many inventory actions per second
4. **State Hash Verification**: Periodic inventory checksums
5. **Replay Validation**: Server replays client actions in order

---

## Controlled Testing Methodology

### Distinguishing Visual Glitch vs Real Duplication (VERIFIED METHODOLOGY)

| Test | Visual Glitch | Real Duplication |
|------|---------------|------------------|
| **Relog** | Item disappears | Item persists |
| **Trade to alt** | Fails / vanishes | Succeeds, both have item |
| **Drop & pickup** | Can't pickup ghost | Can pickup, count increases |
| **Server inventory API** | Shows 1 | Shows 2+ |
| **Restart game client** | Resets | Persists |
| **Different client (Steam Deck)** | N/A | Shows duplicated count |

### Safe Testing Protocol (RECOMMENDED)

1. **Use test account** - Never main account
2. **Private server / offline mode** if available
3. **Record everything** - Video + network capture (Wireshark)
4. **Test incremental conditions**:
   - 100ms latency → 500ms → 1000ms → 2000ms
   - 0% loss → 1% → 5% → 10%
   - No interrupt → 100ms/5s → 500ms/5s → 1000ms/3s
5. **Document exact steps** that produce duplication
6. **Verify server-side** via trade/drop/relog
7. **Report findings** to developers via responsible disclosure

---

## Windows Network Simulation Tools Comparison

| Tool | Latency | Jitter | Packet Loss | Connection Interrupt | Kernel Mode | Cost |
|------|---------|--------|-------------|---------------------|-------------|------|
| **Clumsy** | ✅ | ✅ | ✅ | ❌ | User (WinDivert) | Free |
| **WinDivert (custom)** | ✅ | ✅ | ✅ | ✅ | Kernel | Free |
| **netsh QoS** | Limited | ❌ | ❌ | ❌ | Kernel | Built-in |
| **Windows Firewall** | ❌ | ❌ | ❌ | ✅ | Kernel | Built-in |
| **TMeter** | ✅ | ✅ | ✅ | ✅ | Kernel | Free |
| **NetLimiter** | ✅ | ✅ | ✅ | ✅ | Kernel | Paid |
| **Hardware Lag Switch** | ✅ | ✅ | ✅ | ✅ | Physical | $20-50 |
| **Local Simulation (This Tool)** | ✅ | ✅ | ✅ | ✅ | User (Mock) | Free |

### Recommended Approach for Research

1. **Start with Local Simulation** (Safe, no admin, isolated localhost)
2. **Validate with Clumsy** (GUI, easy, uses WinDivert)
3. **Build custom WinDivert tool** for precise control (this project - WinDivert backend)
4. **Validate with Wireshark** - capture actual packets
5. **Test against local server** if game supports hosted games

---

## Local Simulation Implementation (VERIFIED WORKING)

For isolated localhost testing without system modifications:

```csharp
// LocalSimulationService - No Admin, No Driver, No Firewall
var config = new LocalSimulationConfig
{
    Enabled = true,
    SimulatedServerPort = 7777,
    AllowedLocalPorts = new[] { 7777, 7778, 7779 },
    MaxConcurrentConnections = 10,
    RejectExternalDestinations = true
};

var simConfig = new SimulationConfiguration
{
    Backend = SimulationBackend.LocalSimulation,
    LatencyMs = 100,
    JitterMs = 20,
    PacketLossPercent = 1.0,
    LocalSimulation = config
};

var service = new LocalSimulationService(diagnostics, config, simConfig);
await service.StartAsync();

// Connect test client
var client = await service.ConnectClientAsync("test_client", 7777);

// Send/receive with simulated conditions
await service.SendAsync("test_client", data, 0, data.Length);
await service.ReceiveAsync("test_client", buffer, 0, buffer.Length);
```

### Packet Delay Algorithm (Local Simulation)
```csharp
// Per-packet delay with jitter
int baseDelay = latencyMs;
int jitter = random.Next(-jitterMs, jitterMs);
int totalDelay = Math.Max(0, baseDelay + jitter);

// Store packet + release time in priority queue
var releaseTime = DateTime.UtcNow.AddMilliseconds(totalDelay);
delayQueue.Enqueue(new DelayedPacket(packet, releaseTime));

// Background thread releases packets when time arrives
```

### Packet Loss Algorithm (Local Simulation)
```csharp
// Random drop based on percentage
if (random.NextDouble() * 100 < packetLossPercent)
{
    // Drop packet (don't deliver)
    PacketsDropped++;
    return 0;
}
```

---

## Legal & Ethical Notes

⚠️ **IMPORTANT**: 
- This research is for **educational/defensive purposes only**
- Testing on live servers violates most games' ToS
- Duplication exploits harm game economy and other players
- Report findings to developers via responsible disclosure
- Do not distribute or sell exploit methods

---

## Known Limitations

1. **Local Simulation** only works for localhost traffic - cannot affect real network connections
2. **WinDivert Backend** requires Administrator and kernel driver installation
3. **Firewall Backend** only supports connection interruption, not latency/jitter/loss
4. **No verified duplication** has been observed with this tool
5. **Game-specific behavior** may vary - research applies to theoretical Unity networking
6. **Anti-cheat systems** may detect and block network manipulation attempts

---

## Next Steps for Investigation

1. [ ] Identify ROB RUN's game port(s) and protocol (TCP/UDP)
2. [ ] Capture baseline network traffic (Wireshark)
3. [ ] Map inventory action packets (move, drop, trade, chest)
4. [ ] Test each network condition incrementally using Local Simulation
5. [ ] Document exact packet sequences for any observed anomalies
6. [ ] Analyze server reconciliation logic (if possible via SDK)
7. [ ] Report to developers with reproduction steps

---

## References

- [ROB RUN Steam Page](https://store.steampowered.com/app/4262460/ROB_RUN/)
- [ROB RUN IL2CPP SDK](https://github.com/InsideExploit/rob-run-sdk)
- [Clumsy Network Emulator](https://jagt.github.io/clumsy/)
- [WinDivert Documentation](https://reqrypt.org/windivert-doc.html)
- [Unity Networking Overview](https://docs.unity.com/multiplayer/)
- [Lag Switch Detection Methods](https://roblox-glitches.fandom.com/wiki/Lag_Switch)