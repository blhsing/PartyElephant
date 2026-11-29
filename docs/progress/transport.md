# Transport + cloud: progress

Owner: transport module (`src/PartyElephant.Cloud/**`, `src/PartyElephant.Server/Transport/**`, `web/play/js/net/**`,
`deploy/**`, PROTOCOL §4–§5). Last updated 2026-11-29.

## Done

- **Azure app `PartyElephant.Cloud`** (net10.0): serves `web/play` (copied to `play/` in the output) under
  `/PartyElephant`, `wss /api/host` (one host per room, room secret takeover, optional host key), `wss /api/play`,
  signaling + message relay, `/api/health`, `/api/room/{code}`. In memory only, bounded queues, token-bucket rate
  limits, size limits, idle timeout, no message contents in logs. Workstation GC (shared plan).
- **Deployed** to `https://test-officialwebsite.azurewebsites.net/PartyElephant/` (virtual application
  `/PartyElephant` → `site\partyelephant-app`, httpPlatformHandler). The deploy added only that virtual application;
  `/relay/health` and `/MusicGenerator/` answered 200 before and after.
- **Laptop transports** (`Server/Transport/`): `CloudHostLink` (host socket, backoff, status), `RelayPhoneTransport`
  ("relay"), `WebRtcPhoneTransport` ("webrtc", SIPSorcery 10.0.17), `LocalPlayEndpoint` (dev `/api/play`),
  `AddPhoneTransports(config)` + `MapPhoneDevEndpoint()`. Already wired by the server in `Hosting/PlatformWiring.cs`.
- **Phone module** `web/play/js/net/connection.js` (API in PROTOCOL §5.1) and diagnostics page
  `web/play/js/net/test.html`.
- **Harness** `deploy/harness` (console; compiles the Transport sources directly): `selftest` (20 checks: HTTP
  endpoints, 409 second host, 4404 no host, relay phone, WebRTC phone with SIPSorcery as the offerer, 60 KB
  messages, unreliable inputs, channel survives its signaling socket closing, disconnects) and `laptop` (echo
  laptop for browser tests).

## Verified

- `selftest` ALL PASS against a local Cloud and against Azure (2026-11-29).
- Real Chromium (Claude Browser pane) running `connection.js`, local Cloud and Azure (`&base=` Azure): relay first,
  direct WebRTC ~0.5 s later, relay detached; echo median 13–16 ms direct, 149 ms relay-only through Azure;
  120/120 inputs direct, 30/s throttle on relay; forced direct failure → relay → direct again; laptop killed →
  offline (noHost) → laptop back → relay → direct.
- Server-like replace (`bye{replaced}` + `Close()` on the old path right after `hello` on the new one, as
  `GameHost` does): the phone keeps the new path; selftest checks the old relay socket gets `_bye` and stays open.
- Azure host socket held open 6.5 min and a phone relay socket ~5 min without reconnects (httpPlatformHandler's
  4-minute requestTimeout does not cut WebSockets).
- `src/PartyElephant.Server` builds with the Transport folder (private output, 2026-11-29).

## Not verified / known limits

- Real phones (Android Chrome, iPhone Safari, captive-portal mini-browsers) on the Windows hotspot
  (192.168.137.0/24): not tested. Use `…/PartyElephant/js/net/test.html?room=CODE` with the harness laptop or the
  real server.
- Phone on another network (mobile data) reaching the laptop through STUN: not tested (only same-machine peers).
  No TURN server: phones behind symmetric NAT stay on the relay.
- Windows firewall inbound UDP 47810–47909 for the server: network module (not done here).
- SIPSorcery adds ~15 ms per direction on Windows (timer granularity inside its SCTP stack; measured on
  localhost; not fixable via its public API). 60 KB messages take ~0.5 s round trip over the data channel.
- 36 simultaneous phones: not load-tested.

## How to resume

- Compile checks: `dotnet build src/PartyElephant.Cloud -o %TEMP%\pe_transport_cloud`,
  `dotnet build deploy/harness/PeHarness.csproj -o %TEMP%\pe_transport_harness`.
- Local stack: run `%TEMP%\pe_transport_cloud\PartyElephant.Cloud.exe --urls http://127.0.0.1:5233`, then
  `PeHarness.exe selftest --cloud http://127.0.0.1:5233/PartyElephant`, or `PeHarness.exe laptop --cloud … --room
  ABC234` and open `http://127.0.0.1:5233/PartyElephant/js/net/test.html?room=ABC234`.
- Azure: `PeHarness.exe selftest` (default cloud = Azure).
- Deploy: `powershell -NoProfile -ExecutionPolicy Bypass -File deploy\deploy-azure.ps1` (full; stops only this app's
  process) or `-StaticOnly` (web/play only, no restart). Token via `deploy\Get-AzureToken.ps1` (local `az`, else
  the Azure CLI on room b through `.local\roomb.ps1`, run in the signed-in session by a short-lived scheduled task).
