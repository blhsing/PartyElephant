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

`NetworkStatus.Source` says which PLAN §6 alternative is in use: `Laptop` (A), `Phone` (B) or `None`.

**Alternative A — the laptop's own connection (default).** With no explicit choice the hotspot shares Windows'
internet connection, preferring the laptop's own Wi-Fi or Ethernet over a tethered phone, so A is what you get when
the laptop is online at startup. `UseLaptopConnectionAsync` (op `useLaptop`) returns to it from B.
- `ScanWifiAsync` (op `wifiScan`): `WlanScan`, wait 4 s, `WlanGetAvailableNetworkList` + `WlanGetNetworkBssList`
  merged per SSID: signal, band/channel of the strongest access point, security (`open`/`wpa2`/`wpa3`/`owe`/
  `enterprise`), `saved` (user has a Windows profile), `connected`, `needsSignIn` (unknown until joined; true for the
  current network when the internet check sees a sign-in page). Does not change the connection.
- `JoinWifiAsync(ssid, password?)` (op `wifiJoin`): if the user has a saved profile for the SSID, connect with it
  unchanged (if that fails and a password was given, fall back to a temporary profile); otherwise a temporary
  `PartyElephant-Uplink-<hash>` profile (WPA2 → WPA3 retry, WPA3-only, open, OWE as the scan reports). Enterprise
  (802.1X) networks are refused (`net.err.wifiEnterprise`); a secured network without a saved profile needs a
  password (`net.err.passwordRequired`). The temporary profile is deleted when the game switches away or exits;
  saved profiles are never modified or deleted. `PlanWifiJoin` is the dry run.
- Limits detected and reported: upstream on 5 GHz → notice `net.problem.upstream5GHz` (phones without 5 GHz cannot
  join), 6 GHz → `net.problem.upstream6GHz`; hotspot fails to start while the upstream is on a 5 GHz radar channel
  (52–144, or channel unknown) → `net.problem.dfsChannel` (suggest a 2.4 GHz network) and the switch rolls back;
  sign-in page → `net.problem.upstreamCaptive` (sign in on the laptop first); hotspot restarted after the upstream
  moved channel → notice `net.problem.hotspotRestarted` for 60 s.

**Rollback.** Every switch (A↔B, between Wi-Fi networks, to/from an adapter) first records the current upstream and
Wi-Fi profile. If joining, DHCP or the hotspot start on the new upstream fails, it deletes or restores our temporary
profile, reconnects the previous Wi-Fi profile, restores the upstream and restarts the hotspot there, then throws
`NetworkOperationException` with the problem key. Adapter switches only change anything once the new adapter has a
connection. Leaving a phone's hotspot reconnects the network the laptop was on before the first switch; if there is
none to return to (and no other connection comes up), the phone's hotspot is kept and the switch is refused.

**Alternative B — a player's phone:**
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
- `UseAutomaticUplinkAsync` (extra): alias of `UseLaptopConnectionAsync`.
- `ListUpstreamCandidates()` (extra): adapters for the network menu (filter drivers, WAN miniports, the driver's
  virtual Wi-Fi ports and excluded tunnels are hidden).
- `PlanPhoneUplink(ssid, password)` (extra): dry run of the phone join — profile XML (key redacted), steps, the
  equivalent `netsh wlan` commands.
- **Routing loop rule (PLAN §6)**: the provider phone must leave the game hotspot and play over mobile data (relay
  path). If it stays on the game Wi-Fi it shares the laptop's internet back to the laptop. The module cannot see
  this directly; the phone UI must tell the provider to switch, and the server should not mark the provider as
  joined on the portal.
- **Internet check**: every 20 s and on network change, through the upstream's IPv4 (socket bound to it, so a tunnel
  adapter cannot mask a dead upstream): `http://www.gstatic.com/generate_204` = 204, then
  `http://www.msftconnecttest.com/connecttest.txt` = `Microsoft Connect Test`, then `http://www.google.com/generate_204`
  (+ DNS `dns.msftncsi.com` = `131.107.255.255`). A redirect / other body ⇒ `net.problem.upstreamCaptive` (e.g. venue
  Wi-Fi sign-in). **The laptop's own DNS client also reads `hosts.ics`** (verified: with setup v1 installed,
  `www.msftconnecttest.com` and `connectivitycheck.gstatic.com` resolved to 192.168.137.1 on the laptop), so the
  check uses hosts that are never hijacked and skips any probe name that resolves into the hotspot subnet.
- **`UpstreamAddress`** (status, when `Source = Phone`): the laptop's own address on the upstream link in CIDR form,
  e.g. `192.168.43.7/24` on an Android hotspot or `172.20.10.2/28` on an iPhone tether. The transport can prefer it
  for the provider phone's direct WebRTC channel (that phone is on its own hotspot / tether, not the game hotspot).

## 4. Captive portal

Probe hostnames resolve to `192.168.137.1` for hotspot clients through `hosts.ics` (§5). The portal answers on
`0.0.0.0:80`, only for requests to the hotspot address or from `192.168.137.0/24`:

- room code set and phone **not joined** → `302 Location: https://test-officialwebsite.azurewebsites.net/PartyElephant/?room=CODE`
  (+ tiny HTML with a meta refresh). Every OS treats that as a captive portal and opens its sign-in popup on the
  game page. Also for `http://192.168.137.1/` typed by hand.
- phone **joined from its real browser** (server called `ICaptiveClients.MarkJoined(ip, popup: false)`: a direct
  WebRTC `hello` with `client = browser` from that hotspot IP) → the exact online answer below, so the OS marks the
  network as working (no "no internet" warning, no auto-switch to mobile data).
- phone **joined only from the sign-in popup** (`hello` `client = portal`, `MarkJoined(ip, popup: true)`) → its
  Android-style probes (every host except Apple's) **keep getting the redirect for as long as the popup plays**
  (`CaptivePortalOptions.KeepPopupPhonesCaptive`, default on). Reason (bug seen on a real Android phone, 2026-11-30):
  Android's sign-in popup (CaptivePortalLogin) re-probes on its page loads and listens for the network becoming
  "validated"; the first `204` closes the popup by itself, which killed the game page and its WebRTC channel a few
  tens of seconds after joining, and a validated network never shows the popup again (the IP stayed "joined", so
  even a Wi-Fi rejoin got `204`). A captive network keeps the popup open (it binds its process to the hotspot, so the
  page's direct channel and its internet via ICS still work) and keeps the "Sign in to Wi-Fi network" notification,
  which reopens it after the player backs out. Cost: while captive, Android routes *other* apps over mobile data and
  shows the network as "no internet". Apple probes are kept captive too (`KeepApplePopupCaptive`, default on, 2026-12-07):
  an iPhone sheet re-probes while the game page loads, and a `Success` answer made it show Apple's white "Success" page instead of the game. Once only the real browser is connected, Apple gets `Success` again.
- the phone's **last** direct connection closes (popup dismissed, tab closed, phone left) → forgotten
  (`MarkLeft`), so the next probe (Wi-Fi rejoin, Android revalidation) redirects and the popup reopens on the game.
  Several connections from one IP: any real browser ⇒ online, only popups ⇒ captive.
- no room code → online answer for everyone.
- `Cache-Control: no-store` on all answers. A joined IP whose MAC changed (DHCP reuse) counts as not joined.
- Way back in without the popup: the address and room code on the TV in any browser (mobile data ⇒ relay path).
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

iOS first asks DNS for the HTTPS record of `captive.apple.com`; the answer is a CNAME to `captive.g.aaplimg.com`, and the sign-in sheet then fetched the probe from that name's real address, i.e. Apple's own `Success` page, never touching the game (packet capture, 2026-12-07). `captive.g.aaplimg.com` is therefore hijacked too (needs the network setup to be re-run: full installer or `--pe-net-setup install`).
| Windows 10/11 NCSI | `http://www.msftconnecttest.com/connecttest.txt` | `200` `Microsoft Connect Test` | **not hijacked** (the laptop itself would lose its own internet detection); Windows PCs get no popup |
| Windows 7/8 | `http://www.msftncsi.com/ncsi.txt` | `200` `Microsoft NCSI` | **not hijacked** (same reason) |
| Firefox | `http://detectportal.firefox.com/success.txt`, `/canonical.html` | `success\n`; canonical meta-refresh page | **not hijacked** (Firefox on the laptop) |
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
2. Firewall inbound allow rules, all profiles, scoped to the server exe (an app rule also stops Windows' "allow
   access?" prompt, whose Cancel would add *block* rules that override ours):
   - `PartyElephant - captive portal (TCP 80)`: `remoteip=192.168.137.0/24`, the game hotspot only.
   - `PartyElephant - WebRTC (UDP 47810-47909)` (= transport's `PhoneTransportOptions.UdpPortMin/Max`):
     `remoteip=LocalSubnet`, i.e. the subnets of all the laptop's interfaces. That covers the game hotspot and the
     upstream link, so the internet-provider phone (on its own hotspot, or USB/Bluetooth tether, with the laptop as
     a client) reaches the laptop directly instead of through the Azure relay.
3. Optional `WifiMaxPeers` (see §2).

**Security trade-off of `LocalSubnet`.** It also includes any other network the laptop is on, e.g. a venue or
home Wi-Fi or Ethernet, so other devices on that network can send UDP to the WebRTC port range of the server exe
(TCP 80 stays hotspot-only). What protects the game there: only the server exe listens on that range; a WebRTC
session first needs the room's signaling through the Azure app (room code) and then a DTLS handshake with the
fingerprint exchanged in that signaling; anything else is dropped by the ICE/DTLS stack. Not covered: a flaw in the
WebRTC library reachable by unsolicited packets. If that is unacceptable, re-scope to the hotspot subnet plus the
phone's subnet at switch time (needs elevation each time) or keep the provider phone on the relay.

**Setup version / repair.** The record carries `FirewallScopeVersion` (current setup version, now 2: WebRTC rule on
`LocalSubnet`, and the Windows NCSI and Firefox names removed from `hosts.ics`). An install with an older record, or
with an older probe block, reports `SetupDone = false` and `net.problem.setupOutdated`. Repair = run the setup
again: it replaces the probe block, deletes our rules by name (recorded and current) and adds them with the new
scope, keeps the original backup / `WifiMaxPeers` history, and rewrites the record (version, `WebRtcRemote`,
`PortalRemote`). Uninstall deletes the rules by name, so it handles both versions.

Uninstall removes exactly that: our block from `hosts.ics` (file deleted only if we created it and nothing else is
left), the backup, the two rules by name, `WifiMaxPeers` back to its old value / deleted, the state file and the
folder if we created it and it is empty. "Restore" deliberately means removing our block rather than copying the
backup back, because Windows ICS keeps writing its own lines into `hosts.ics`.

`SetupDone` = state file present, current setup version, and `hosts.ics` contains the current block. The monitor
re-checks it: no block at all (ICS dropped it) ⇒ `net.problem.probeEntriesLost`; an older block or version ⇒
`net.problem.setupOutdated`. Either way: run the setup again.

## 6. Status and problem keys

`NetworkStatus.Notices` lists every active key, most important first; `Problem` is the first. Order:
1. failed operation: `net.problem.phoneWifiFailed`, `net.problem.wifiJoinFailed`, `net.problem.noWifiAdapter`
   (each after the previous network was restored);
2. hotspot: `net.problem.dfsChannel`, `net.problem.hotspotFailed`, `net.problem.tetheringUnavailable`;
3. upstream: `net.problem.noUpstream`, `net.problem.upstreamLost`;
4. internet: `net.problem.upstreamCaptive`, `net.problem.offline`;
5. setup: `net.problem.probeEntriesLost`, `net.problem.setupOutdated`;
6. notices: `net.problem.hotspotRestarted` (60 s), `net.problem.upstream5GHz`, `net.problem.upstream6GHz`.

`net.disabled`: the server runs without network control (`--no-network`, or `--dev` without `--network`);
`NullNetworkControl` sends it as `Problem` and nothing else.

`wifiJoin` signals: success ⇒ `Source = Laptop` and `UpstreamName` = exactly the joined SSID (kept until the next
switch). Failure ⇒ always an `event networkError` (from the server's `RunNetwork`, `error` = exception message,
which starts with the key) and, after the previous network is restored, `Problem = net.problem.dfsChannel` (hotspot
refused on a radar channel) or `net.problem.wifiJoinFailed` (everything else); bad input ⇒ `networkError` with
`error` = exactly the `net.err.*` key, `Problem` unchanged.

Portal: `ICaptiveClients.Problem = net.problem.portalPort` (port 80 busy). Input errors (`ArgumentException.Message`):
`net.err.ssidEmpty`, `net.err.ssidTooLong`, `net.err.passwordLength`, `net.err.passwordChars`,
`net.err.passwordRequired`, `net.err.wifiEnterprise`, `net.err.adapterNotFound`, `net.err.adapterExcluded`.

## 7. Verified on this laptop (2026-11-29, MT7925, Windows 11 Pro 26300)

- Tethering capability for the Wi-Fi profile: `Enabled`. Hotspot API works **unelevated**.
- Started "PartyElephant-Test" (random password): state On, `192.168.137.1` present, restart OK, stop OK. The Wi-Fi
  client stayed connected to the same AP (5 GHz ch 36) throughout.
- User's hotspot SSID/passphrase/band/off-state and idle-timeout setting restored after stop/dispose; after a
  simulated kill, restored both by `--pe-net-setup restore-hotspot` and by the next `NetworkControl`.
- `MaxClientCount` = 8 (Windows default).
- ICS DNS proxy listens on `0.0.0.0:53` and answers queries at `192.168.137.1` (real answer without our entries).
- **Windows ICS created `hosts.ics` itself** when the hotspot started (generated header "Please do not make changes",
  DHCP-lease lines like `#192.168.137.1 <host>.mshome.net # <timestamp>`). Users can read it; writing needs admin. **The laptop's own DNS client reads it too** (after the v1 setup, probe names resolved to 192.168.137.1 on the laptop), hence the reduced host list in setup v2.
- NCSI check through the bound upstream: online.
- Upstream candidates: Wi-Fi (internet), Bluetooth PAN, USB Ethernet; filter/virtual adapters and DeskFerry hidden.
- WLAN API (unelevated): interfaces, saved profiles and current connection readable. Phone-join path verified only
  up to the generated profile XML/plan (dry run); `WlanSetProfile`/`WlanConnect` were not called.
- Captive portal (loopback, test port, Host headers): all probe hosts redirect to `…/PartyElephant/?room=ABC234`
  when not joined; joined → exact online answers; no room → online; non-hotspot source → 404; busy port → portal
  problem reported and the main server keeps running.
- Elevated setup: dry run (`plan`, `uninstall --dry-run`), `status`, non-elevated `install` → exit 3; netsh
  argument quoting checked with a read-only `show rule`.
- Alternative A: status at startup = `Source Laptop`, `VenueWifi`, 5 GHz channel 36 → notice `upstream5GHz`; the
  hotspot started fine sharing this 5 GHz ch 36 (non-DFS) network. Wi-Fi scan listed 10 nearby networks with
  band/channel/security/saved flags (user's saved profile correctly detected). Join dry runs: saved network → uses
  the user's profile; WPA2 without password → `net.err.passwordRequired`; WPA3 → SAE only; open → no key; generated
  XML parses. No join, disconnect or profile write was performed.

## 8. Needs hands-on testing (real phones, UAC)

1. Run the setup once (UAC), check `hosts.ics` gets the block, then start the hotspot and see whether **ICS keeps
   our block when it rewrites the file** (connect a phone so a lease line is written). If ICS drops foreign lines,
   options: re-run setup before each game; mark the file read-only (risky: ICS may misbehave); or a server-side DNS
   responder bound to `192.168.137.1:53` (ICS binds the wildcard; untested whether a specific bind wins) or
   disabling the ICS DNS proxy. `net.problem.probeEntriesLost` flags the situation.
2. Whether the ICS DNS proxy re-reads `hosts.ics` on hotspot start or needs the sharing toggled.
3. Popup on Android (Pixel/Samsung/Xiaomi), iPhone, Windows. Android: the popup stays open for an hour with the
   network kept captive (with mobile data on and off), the direct channel stays up, the "Sign in" notification
   reopens it after Back/Home, no OEM drops the "no internet" Wi-Fi by itself (Samsung "switch to mobile data",
   Xiaomi), the player's key survives a reopened popup (WebView storage), Wi-Fi off/on reopens it; popup → Chrome
   hand-off flips the network to online. iPhone: whether the sheet stays (Done) or closes once joined, and the
   Safari hand-off.
4. Phone hotspot uplink: join, WPA3 fallback, hotspot channel move and auto-restart, return to the previous network.
5. USB and Bluetooth tethering as upstream.
6. More than 8 clients with `WifiMaxPeers` raised.
7. Firewall: phones reaching :80 and the WebRTC UDP range; the "allow access" prompt not appearing with the
   program-scoped rules.
8. `MacForIp` via tethering clients' host names.
9. Alternative A for real: joining another network (saved and temporary profile), the hotspot moving channel,
   rollback after a wrong password and after a DFS refusal (needs a router on channel 52–144), 2.4 GHz upstream,
   Ethernet upstream, sign-in (captive) venue network, leaving a phone's hotspot back to the previous network.
