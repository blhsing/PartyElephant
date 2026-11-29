# Party Elephant — network module

Owner: network module (`src/PartyElephant.Net/**`, `src/PartyElephant.Server/Portal/**`). See PLAN §6 for the
design goals. This file says how it works, what each OS expects from the captive portal, and what has and has not
been verified on hardware.

## 1. Pieces

| Piece | Where | What |
|---|---|---|
| `NetworkControl` (implements `INetworkControl`) | `Net/NetworkControl.cs` | Mobile Hotspot, upstream switching, internet check, status loop, cleanup |
| `HotspotController` | `Net/Hotspot/` | WinRT `NetworkOperatorTetheringManager` wrapper (no elevation needed) |
| `UserHotspotBackup` | `Net/Hotspot/` | the user's own hotspot settings saved to disk before the game changes them |
| `WlanClient`, `WlanProfileXml` | `Net/Upstream/` | Native Wifi API (wlanapi.dll) to join a phone's hotspot with a temporary profile |
| `AdapterCatalog` | `Net/Upstream/` | upstream candidates, adapter → connection profile, kind (USB/Bluetooth phone, Wi-Fi, Ethernet) |
| `InternetProbe` | `Net/Upstream/` | NCSI-like reachability check bound to the upstream adapter |
| `ArpTable` | `Net/Upstream/` | IP → MAC fallback for `MacForIp` |
| `NetworkSetup`, `NetworkSetupCli`, `HostsIcsFile`, `SetupState` | `Net/Setup/` | one-time elevated setup + uninstall, dry run |
| `CaptiveProbes` | `Net/CaptiveProbes.cs` | probe hostnames + exact "online" answers (shared by setup and portal) |
| Captive portal | `Server/Portal/` | `ICaptiveClients`, handler, own Kestrel listener on :80, `NetworkServerModule` |

## 2. Hotspot

- Sharing source = the chosen upstream's Windows *connection profile*
  (`NetworkOperatorTetheringManager.CreateFromConnectionProfile`). Automatic mode uses Windows' internet profile,
  never an excluded adapter (`NetworkOptions.ExcludedAdapterPatterns`, default `DeskFerry`, `tun2socks`).
- Start: validate (SSID 1–32 UTF-8 bytes; WPA2 passphrase 8–63 printable ASCII; error values are i18n keys
  `net.err.*`), check tethering capability, **save the user's current hotspot SSID/passphrase/band/on-off and the
  "turn off when idle" setting to `%LOCALAPPDATA%\PartyElephant\hotspot-restore.json`**, disable the 5-minute idle
  timeout, configure the AP, start (3 tries).
- Stop / dispose: stop, put the user's settings back, delete the backup. If the process was killed, the next
  `NetworkControl` finds the backup and restores it on stop/dispose; or run
  `PartyElephant.Server.exe --pe-net-setup restore-hotspot` (not elevated).
- `RestartHotspotAsync(config)` applies a new name/password (every phone must rejoin; PLAN §6 says the host
  confirms first).
- A 3 s monitor loop tracks state and client count and **restarts the hotspot when it stops on its own** (back-off up
  to 60 s), which covers the channel move when the Wi-Fi client switches network, and Windows' own timeouts.
- **Client limit**: Windows reports `MaxClientCount = 8` on this laptop (Windows default). PLAN wants up to 36
  phones. The setup can raise `HKLM\SYSTEM\CurrentControlSet\Services\icssvc\Settings\WifiMaxPeers` (opt-in,
  `NetworkOptions.SetupMaxClients` / `--max-clients N`, previous value recorded and restored by uninstall). Whether
  the MT7925 driver honours more than 8 is **not verified**.

## 3. Upstream (internet sharing)

- **Phone Wi-Fi hotspot** (`UsePhoneUplinkAsync`): record the Wi-Fi client's current profile → stop the game hotspot
  → write a temporary WLAN profile `PartyElephant-Uplink-<hash of SSID>` (manual connect, WPA2-PSK; retried as
  WPA3-SAE) → `WlanConnect` → wait for the SSID (fails fast when the attempt drops back to disconnected) → delete the
  previous phone's profile → wait for DHCP → internet check → rebind the hotspot to the new profile and restart it
  (the radio follows the phone's channel, so phones drop briefly and rejoin). On failure: delete the new profile,
  reconnect the previous network, restart the hotspot on it, throw `NetworkOperationException(net.problem.phoneWifiFailed)`.
  Only profiles with the `PartyElephant-Uplink-` prefix are ever written or deleted (enforced in `WlanClient`); the
  user's saved profiles are untouched. Stale ones from a crash are deleted at startup.
- **Adapter** (`UseAdapterUplinkAsync`): USB tethering (RNDIS / NCM / Apple Mobile Device Ethernet), Bluetooth PAN,
  Ethernet, or the Wi-Fi adapter's current network (venue Wi-Fi). Leaving a phone hotspot deletes our profile and
  reconnects the user's previous Wi-Fi profile. The hotspot is only restarted if the sharing source changed.
- `UseAutomaticUplinkAsync` (extra): back to Windows' default internet connection.
- `ListUpstreamCandidates()` (extra): adapters for the network menu (filter drivers, WAN miniports, the driver's
  virtual Wi-Fi ports and excluded tunnels are hidden).
- `PlanPhoneUplink(ssid, password)` (extra): dry run of the phone join — profile XML (key redacted), steps, the
  equivalent `netsh wlan` commands.
- **Routing loop rule (PLAN §6)**: the provider phone must leave the game hotspot and play over mobile data (relay
  path). If it stays on the game Wi-Fi it shares the laptop's internet back to the laptop. The module cannot see
  this directly; the phone UI must tell the provider to switch, and the server should not mark the provider as
  joined on the portal.
- **Internet check**: every 20 s and on network change, through the upstream's IPv4 (socket bound to it, so a tunnel
  adapter cannot mask a dead upstream): `http://www.msftconnecttest.com/connecttest.txt` = `Microsoft Connect Test`
  (+ DNS `dns.msftncsi.com` = `131.107.255.255`), fallback `http://connectivitycheck.gstatic.com/generate_204` = 204.
  A redirect / other body ⇒ `net.problem.upstreamCaptive` (e.g. venue Wi-Fi sign-in). The laptop's own resolver
  uses `hosts`, not `hosts.ics`, so the hijack below does not affect this check.

## 4. Captive portal

Probe hostnames resolve to `192.168.137.1` for hotspot clients through `hosts.ics` (§5). The portal answers on
`0.0.0.0:80`, only for requests to the hotspot address or from `192.168.137.0/24`:

- room code set and phone **not joined** → `302 Location: https://test-officialwebsite.azurewebsites.net/PartyElephant/?room=CODE`
  (+ tiny HTML with a meta refresh). Every OS treats that as a captive portal and opens its sign-in popup on the
  game page. Also for `http://192.168.137.1/` typed by hand.
- phone **joined** (server called `ICaptiveClients.MarkJoined(ip)`) → the exact online answer below, so the OS marks
  the network as working (no "no internet" warning, no auto-switch to mobile data, iOS "Done" button).
- no room code → online answer for everyone.
- `Cache-Control: no-store` on all answers. A joined IP whose MAC changed (DHCP reuse) counts as not joined.
- Optional `AppendClientToken`: redirect gets `&cp=TOKEN`; the page can hand it back and the server calls
  `MarkJoinedByToken` (for phones whose hotspot IP the server cannot see, i.e. relay connections). Off by default.

### Probe table

Only hostnames that exist purely for probing are hijacked; general names (`www.google.com`, `clients3.google.com`,
`www.apple.com`) are **not**, because a hijacked name is unreachable for every hotspot client on every port.

| OS / vendor | Probe URL (HTTP) | Online answer | Status |
|---|---|---|---|
| Android (AOSP / GMS), ChromeOS; Samsung outside China | `http://connectivitycheck.gstatic.com/generate_204` | `204`, empty body | well documented |
| Android (older / some builds) | `http://connectivitycheck.android.com/generate_204` | `204` | documented |
| Android fallbacks (not hijacked) | `http://www.google.com/gen_204`, `http://play.googleapis.com/generate_204`, HTTPS `https://www.google.com/generate_204` | 204 | the HTTP primary decides "portal"; the HTTPS probe passes through ICS to the real internet |
| iOS / iPadOS / macOS | `http://captive.apple.com/hotspot-detect.html` (also random paths on captive.apple.com) | `200` `<HTML><HEAD><TITLE>Success</TITLE></HEAD><BODY>Success</BODY></HTML>` | well documented |
| Windows 10/11 NCSI | `http://www.msftconnecttest.com/connecttest.txt`; portal page opened at `/redirect` | `200` `Microsoft Connect Test` | well documented; DNS probe `dns.msftncsi.com → 131.107.255.255` is left alone |
| Windows 7/8 | `http://www.msftncsi.com/ncsi.txt` | `200` `Microsoft NCSI` | documented |
| Firefox | `http://detectportal.firefox.com/success.txt`, `/canonical.html` | `success\n`; canonical meta-refresh page | documented |
| Xiaomi / Redmi / POCO (MIUI, HyperOS) | `http://connect.rom.miui.com/generate_204` (also `connectivitycheck.mi.com`) | `204` | widely reported |
| Huawei (EMUI / HarmonyOS) | `http://connectivitycheck.platform.hicloud.com/generate_204`, `connectivitycheck.cbg-app.huawei.com` | `204` | reported |
| Honor (MagicOS) | `http://connectivitycheck.platform.hihonor.com/generate_204` | `204` | reported |
| OPPO / realme (ColorOS), OnePlus | `http://conn1.oppomobile.com/generate_204`, `conn2…`, `connectivitycheck.oneplus.com` | `204` | reported |
| vivo / iQOO | `http://wifi.vivo.com.cn/generate_204` | `204` | reported |
| Samsung (some regions) | `captive.samsung.com` | `204` (any unknown path on a probe host gets 204) | reported |
| Linux NetworkManager | `http://nmcheck.gnome.org/check_network_status.txt`, `connectivity-check.ubuntu.com` | `NetworkManager is online\n` | documented |

Caveats: a phone with **Private DNS / DoH forced** (Android "Private DNS: hostname", some browsers) bypasses
`hosts.ics` and reaches the real probe server, so it gets no popup but still has internet via ICS; players then use
the address on the TV. Some Samsung/Xiaomi builds re-probe every few seconds; harmless.

Sources: AOSP NetworkMonitor defaults; Apple/Microsoft/Mozilla probe docs; community lists, e.g.
[orzFly KB: Android captive portal](https://wiki.orzfly.com/topics/android-captive-portal),
[DEV: Building reliable captive portals](https://dev.to/shubham399/building-reliable-captive-portals-dns-hijacking-production-lessons-4g6j),
[Wikipedia: Captive portal](https://en.wikipedia.org/wiki/Captive_portal). Rows marked "reported" are from
community sources only.

## 5. One-time elevated setup

Run by `INetworkControl.RunElevatedSetupAsync()`: starts **the server exe itself** elevated (UAC prompt,
`Verb=runas`) with `--pe-net-setup install …`; with `dotnet PartyElephant.Server.dll` the dll path is passed first.
The switch is handled in `NetworkServerModule.Enabled` during module discovery (before anything starts), and
Program.cs may also call `NetworkSetupCli.TryRun(args)` first thing. Already elevated ⇒ runs in-process.

```
PartyElephant.Server.exe --pe-net-setup install|uninstall|status|plan|restore-hotspot [--dry-run]
    [--address 192.168.137.1] [--portal-port 80] [--udp 47810-47909] [--max-clients N] [--state-dir DIR] [--program EXE|any]
```

Exit codes: 0 ok, 1 failed, 2 usage, 3 not elevated. Log: `%LOCALAPPDATA%\PartyElephant\logs\network-setup.log`.

Install (each step recorded in `%ProgramData%\PartyElephant\network-setup.json`):
1. `hosts.ics`: copy an existing file to `hosts.ics.partyelephant.bak` (once), then add one marked block
   `# BEGIN/END PartyElephant captive-portal probes` with every probe host → hotspot address. Other lines kept.
2. Firewall inbound allow rules, hotspot subnet only (`remoteip=192.168.137.0/24`), all profiles, scoped to the
   server exe (an app rule also stops Windows' "allow access?" prompt, whose Cancel would add *block* rules that
   override ours):
   `PartyElephant - captive portal (TCP 80)`, `PartyElephant - WebRTC (UDP 47810-47909)` (= transport's
   `PhoneTransportOptions.UdpPortMin/Max`).
3. Optional `WifiMaxPeers` (see §2).

Uninstall removes exactly that: our block from `hosts.ics` (file deleted only if we created it and nothing else is
left), the backup, the two rules by name, `WifiMaxPeers` back to its old value / deleted, the state file and the
folder if we created it and it is empty. "Restore" deliberately means removing our block rather than copying the
backup back, because Windows ICS keeps writing its own lines into `hosts.ics`.

`SetupDone` = state file present and `hosts.ics` contains the current block. The monitor re-checks it; if ICS
dropped the block, `Problem = net.problem.probeEntriesLost` (run setup again).

## 6. Status and problem keys

`NetworkStatus.Problem` (first that applies): `net.problem.phoneWifiFailed`, `net.problem.noWifiAdapter`,
`net.problem.hotspotFailed`, `net.problem.tetheringUnavailable`, `net.problem.noUpstream`,
`net.problem.upstreamLost`, `net.problem.upstreamCaptive`, `net.problem.offline`, `net.problem.probeEntriesLost`.
Portal: `ICaptiveClients.Problem = net.problem.portalPort` (port 80 busy). Input errors (`ArgumentException.Message`):
`net.err.ssidEmpty`, `net.err.ssidTooLong`, `net.err.passwordLength`, `net.err.passwordChars`,
`net.err.adapterNotFound`, `net.err.adapterExcluded`.

## 7. Verified on this laptop (2026-11-29, MT7925, Windows 11 Pro 26300)

- Tethering capability for the Wi-Fi profile: `Enabled`. Hotspot API works **unelevated**.
- Started "PartyElephant-Test" (random password): state On, `192.168.137.1` present, restart OK, stop OK. The Wi-Fi
  client stayed connected to the same AP (5 GHz ch 36) throughout.
- User's hotspot SSID/passphrase/band/off-state and idle-timeout setting restored after stop/dispose; after a
  simulated kill, restored both by `--pe-net-setup restore-hotspot` and by the next `NetworkControl`.
- `MaxClientCount` = 8 (Windows default).
- ICS DNS proxy listens on `0.0.0.0:53` and answers queries at `192.168.137.1` (real answer without our entries).
- **Windows ICS created `hosts.ics` itself** when the hotspot started (generated header "Please do not make changes",
  DHCP-lease lines like `#192.168.137.1 <host>.mshome.net # <timestamp>`). Users can read it; writing needs admin.
- NCSI check through the bound upstream: online.
- Upstream candidates: Wi-Fi (internet), Bluetooth PAN, USB Ethernet; filter/virtual adapters and DeskFerry hidden.
- WLAN API (unelevated): interfaces, saved profiles and current connection readable. Phone-join path verified only
  up to the generated profile XML/plan (dry run); `WlanSetProfile`/`WlanConnect` were not called.
- Captive portal (loopback, test port, Host headers): all probe hosts redirect to `…/PartyElephant/?room=ABC234`
  when not joined; joined → exact online answers; no room → online; non-hotspot source → 404; busy port → portal
  problem reported and the main server keeps running.
- Elevated setup: dry run (`plan`, `uninstall --dry-run`), `status`, non-elevated `install` → exit 3; netsh
  argument quoting checked with a read-only `show rule`.

## 8. Needs hands-on testing (real phones, UAC)

1. Run the setup once (UAC), check `hosts.ics` gets the block, then start the hotspot and see whether **ICS keeps
   our block when it rewrites the file** (connect a phone so a lease line is written). If ICS drops foreign lines,
   options: re-run setup before each game; mark the file read-only (risky: ICS may misbehave); or a server-side DNS
   responder bound to `192.168.137.1:53` (ICS binds the wildcard; untested whether a specific bind wins) or
   disabling the ICS DNS proxy. `net.problem.probeEntriesLost` flags the situation.
2. Whether the ICS DNS proxy re-reads `hosts.ics` on hotspot start or needs the sharing toggled.
3. Popup on Android (Pixel/Samsung/Xiaomi), iPhone, Windows; the "joined → online" flip (iOS "Done", Android
   "connected, no internet" warning gone).
4. Phone hotspot uplink: join, WPA3 fallback, hotspot channel move and auto-restart, return to the previous network.
5. USB and Bluetooth tethering as upstream.
6. More than 8 clients with `WifiMaxPeers` raised.
7. Firewall: phones reaching :80 and the WebRTC UDP range; the "allow access" prompt not appearing with the
   program-scoped rules.
8. `MacForIp` via tethering clients' host names.
