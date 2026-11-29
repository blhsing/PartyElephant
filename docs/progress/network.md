# Progress — network module

Owner files: `src/PartyElephant.Net/**`, `src/PartyElephant.Server/Portal/**`, `docs/NETWORK.md`, this file.
Design and verification details: `docs/NETWORK.md`.

## Done

- `NetworkControl` implements `INetworkControl` (contract unchanged): hotspot start/stop/restart via WinRT tethering
  API, validation, client count, status loop with auto-restart, user hotspot settings saved to disk and restored
  (also after a kill), idle timeout disabled/restored, internet check bound to the upstream, `MacForIp`
  (tethering clients → ARP fallback).
- Upstreams: phone Wi-Fi hotspot via temporary WLAN profile (prefix-guarded; stale sweep; return to previous
  network), any adapter (USB/Bluetooth phone, Ethernet, venue Wi-Fi), automatic. Extras: `RestartHotspotAsync`,
  `UseAutomaticUplinkAsync`, `ListUpstreamCandidates`, `PlanPhoneUplink` (dry run), `CheckInternetAsync`,
  `RunElevatedUninstallAsync`, `HotspotClients`.
- Elevated setup/uninstall (`--pe-net-setup`, hosted by the server exe): hosts.ics block + backup, program-scoped
  firewall rules for the hotspot subnet (TCP 80, UDP 47810–47909), optional `WifiMaxPeers`; state record; dry run;
  `restore-hotspot` recovery verb.
- Captive portal: `ICaptiveClients` (MarkJoined/MarkLeft/MarkJoinedByToken/RoomCode/Problem), handler with probe
  table, own Kestrel listener on :80 (bind failure reported, server unaffected), `MapCaptivePortal` mount mode,
  `NetworkServerModule` (auto-discovered; off with `--no-network`, and in `--dev` unless `--network`).
- docs/NETWORK.md, PROTOCOL.md "Network" section.
- PLAN §6 alternative A (lead request): `InternetSource` + optional `NetworkStatus` fields (`Source`,
  `UpstreamBand`, `UpstreamChannel`, `Notices`) and default-bodied interface methods `UseLaptopConnectionAsync`,
  `ScanWifiAsync`, `JoinWifiAsync` added to the lead's contract (additive only); Wi-Fi scan (available + BSS list);
  join with saved profile or temporary one; unified capture/rollback for every switch; 5/6 GHz, DFS,
  hotspot-restarted notices; GameHost ops `useLaptop`, `wifiScan`, `wifiJoin` (additive change in
  `Game/GameHost.Display.cs`, reported to core-server). Fixed WLAN fixed-buffer string reads (garbage after NUL).

## Verified / not verified

See NETWORK.md §7 (verified on this laptop) and §8 (needs real phones / UAC).

## Test side effects on this laptop (2026-11-29) — tell the user

- A run of my private server build (`%TEMP%\pe_network\server\PartyElephant.Server.exe --pe-net-setup plan`, before
  the switch was handled) started the full server for ~60 s: the hotspot came on as "PartyElephant", port 80 was
  bound, and the process was killed by the timeout before cleanup. Restored by hand afterwards: hotspot off, SSID
  `BLHSING-PX13 4584`, band Auto, idle timeout on. **Not restorable: the user's original hotspot password** (it was
  never logged); the password is now the game-generated `bz5hb26z` (changeable in Settings › Mobile hotspot). This
  is what led to `UserHotspotBackup`.
- That run also triggered Windows Firewall's prompt; two inbound **Block** rules named `partyelephant.server.exe`
  (TCP+UDP, Public profile) now exist for that temp exe path only. Removing needs admin:
  `netsh advfirewall firewall delete rule name=partyelephant.server.exe program="C:\Users\blhsi\AppData\Local\Temp\pe_network\server\PartyElephant.Server.exe"`
- The same run wrote the server's normal data dir `%LOCALAPPDATA%\PartyElephant` (settings/log) and tried the
  Azure cloud link once.
- Windows ICS created `C:\Windows\System32\drivers\etc\hosts.ics` itself during the hotspot tests (normal ICS
  behaviour, not written by the game).

## How to resume

- Compile: `dotnet build src/PartyElephant.Net/PartyElephant.Net.csproj -o %TEMP%\pe_network\net`.
- Scratch harness (not in repo): `%TEMP%\pe_network\harness` (`unit`, `info`, `internet`, `portal --any`, `scan`, `status`, `plan-join SSID [PASS]`, `raw`,
  `setup-dry`, `plan-phone SSID PASS`, `hotspot-test`, `crash-start`/`crash-recover`, `cli <args>`).
- Next: hands-on list in NETWORK.md §8, first the hosts.ics survival test.

## Update — provider phone direct path, setup v2 (2026-11-29 evening)

- WebRTC firewall rule now `remoteip=LocalSubnet` (still program + UDP range scoped); portal rule unchanged
  (hotspot subnet). Setup record has `FirewallScopeVersion` (now 2), `WebRtcRemote`, `PortalRemote`; older installs
  report `SetupDone=false` + `net.problem.setupOutdated`; re-running setup replaces rules by name and the block.
- `NetworkStatus.UpstreamAddress` (CIDR) when `Source = Phone`.
- Found: the laptop's DNS client also reads hosts.ics. The v1 setup (run elevated by someone at 19:43, with
  `--max-clients 36`) made `www.msftconnecttest.com` etc. resolve to 192.168.137.1 on the laptop itself, which broke
  the game's internet check and can break Windows' own NCSI. Fixed in v2: Windows NCSI and Firefox names removed
  from the hijack list, internet check uses non-hijacked hosts and skips locally hijacked names, portal always
  answers "online" to the laptop itself. **The installed v1 setup should be repaired (re-run setup) soon.**
