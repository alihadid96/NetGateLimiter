# NetGate Limiter

A Windows (10/11) desktop app to **set a per-device speed limit** and **disconnect
any device on demand** for an internet cafe — *without ARP spoofing*.

It does the same job as SelfishNet, but the honest, stable way: your PC acts as the
real **gateway** for the client devices, and the app shapes the traffic it is
already routing. No interception tricks, nothing that antivirus/EDR flags, and it
keeps working across reboots and on current Windows builds.

---

## The one requirement: clients must route through this PC

A program on your PC can only limit another device's speed if that device's
traffic physically passes through your PC. The app uses **WinDivert's
`NETWORK_FORWARD` layer**, which only ever sees packets this machine is *routing*
between interfaces. If the clients aren't routing through you, there's nothing to
shape — and nothing is intercepted.

Pick whichever fits your cafe:

### Option A — Second network card (recommended for wired cafes)
```
[ Internet modem/router ] --- (WAN NIC) [ YOUR PC ] (LAN NIC) --- [ switch ] --- clients
```
1. Put a second Ethernet adapter in your PC (USB-to-Ethernet is fine).
2. Control Panel → Network Connections → select **both** the WAN adapter and the
   LAN adapter → right-click → **Bridge**? *No* — instead use Internet Connection
   Sharing so the PC does NAT:
   - Right-click the **WAN** adapter → Properties → **Sharing** tab →
     "Allow other network users to connect through this computer's Internet
     connection", and choose the **LAN** adapter.
   - ICS gives the LAN side `192.168.137.1` and runs a DHCP server, so clients on
     the switch get addresses in `192.168.137.0/24` automatically.
3. Plug the cafe switch into the LAN NIC. Clients now route through your PC.
4. In the app, set **LAN subnet** to `192.168.137.0/24` and press **Start**.

### Option B — Wi-Fi hotspot (fastest to try)
1. Settings → Network & Internet → **Mobile hotspot** → On (share from your
   internet adapter).
2. Clients join that Wi-Fi. Windows hands them `192.168.137.0/24`.
3. App LAN subnet = `192.168.137.0/24` → **Start**.

> If you already run your own DHCP scope (e.g. `10.0.0.0/24`), just set the LAN
> subnet box to match it.

---

## Using the app

1. Launch **NetGate Limiter** (it self-elevates to Administrator — WinDivert needs
   it to load its driver).
2. Confirm the **LAN subnet** matches your client scope, press **Start**.
3. Devices appear as they're discovered (also press **Rescan devices** to pull the
   current ARP cache). Each row shows IP + MAC.
4. Per device:
   - **Download / Upload sliders** — cap in Mbps. `0` = unlimited.
   - **Disconnect checkbox** — cuts the device off instantly (packets dropped).
   - **Now ↓/↑** — live throughput so you can see the limit working.

Limits and blocks apply the moment you change them.

---

## Building the .exe installer

On a Windows 10/11 x64 machine:

1. Install the **.NET 10 SDK**.
2. Download **WinDivert 2.2** from <https://reqrypt.org/windivert.html>, and copy
   from its `x64` folder into `third_party\windivert\`:
   - `WinDivert.dll`
   - `WinDivert64.sys`
3. (For the installer) install **Inno Setup 6** from
   <https://jrsoftware.org/isdl.php>.
4. From an elevated *Developer PowerShell*:
   ```powershell
   .\installer\build.ps1
   ```
   - Portable build → `.\publish\NetGateLimiter.exe`
   - Installer     → `.\installer\Output\NetGateLimiter-Setup.exe`

> **Tip:** WinDivert's driver is signed by its author, which is what lets it load
> on stock Windows. Keep the shipped `WinDivert64.sys` as-is; don't recompile it.

---

## Project layout
```
NetGateLimiter/
  src/NetGateLimiter.Core/   # shaping engine (WinDivert, token bucket, discovery)
  src/NetGateLimiter.App/    # WPF management UI
  installer/                 # build.ps1 + Inno Setup script
  third_party/windivert/     # <-- you drop WinDivert.dll + WinDivert64.sys here
```

## How the shaping works (short version)
- `ShaperEngine` opens WinDivert on the forward layer and reads each routed packet.
- It checks which end is on your LAN subnet → that's the client, and the direction
  (to-client = download, from-client = upload).
- A per-client **token bucket** decides: send now, delay briefly (queued and
  released by a sender thread), or — if the device is blocked — drop.
- Everything else is reinjected untouched, so normal routing/NAT continues.

## Limits of this build (easy next steps)
- IPv4 only; IPv6 packets pass through unshaped. (Disable IPv6 on the LAN adapter,
  or extend `IpPacket`/`ShaperEngine` for v6.)
- Limits are per **IP**. If you want them pinned to **MAC** (so a device keeps its
  limit across DHCP changes), map MAC→IP from the ARP cache on each rescan.
- Settings aren't persisted yet — add a small JSON save/load in `MainWindow`.
