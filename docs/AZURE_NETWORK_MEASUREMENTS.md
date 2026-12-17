# Azure network measurements (work item 0)

Work item 0 of [AZURE_GAME_SERVER_PLAN.md](AZURE_GAME_SERVER_PLAN.md): measure how phones reach the Azure app before the
online game server moves there. Measured on 2026-12-17.

**Scope (user, 2026-12-17):** company Wi-Fi is not open to employees' phones, so phones reach the online game over
**mobile data or home internet only**. Intranet paths for phones are out of scope. aiservices is measured only for the
intranet bridge (sign-in, voices).

## Summary
- **Region:** `test-officialWebSite` runs in **Japan East**, on the plan `test-officialWebSiteAppService`: S1 (Standard),
  1 worker. WebSockets are on, Always On is on, ARR affinity is on, HTTP/2 is off. That plan holds only this one site;
  the other apps (`/`, `/MeetingPal`, `/MusicGenerator`, and others, 15 virtual applications in all) are virtual
  applications inside it.
- **The network is fine. The instance is the problem.** From Taiwan mobile data, the WebSocket round trip is 48–52 ms at
  best and about 67–69 ms typical (p50). WebSocket upgrades succeed. The bad cases (p90 about 285–305 ms, peaks of
  0.6–1.9 s, 4–13 stalls over 300 ms in 30 s) line up with the instance's own freezes. During the runs, the Cloud app's
  `hostLag` monitor logged 24 freezes over 200 ms in 5 minutes, up to 652 ms (worst per minute: 200–890 ms).
- **aiservices through Skyhigh:** WebSocket upgrades are refused (HTTP 400 from the Skyhigh Secure Web Gateway).
  The HTTP echo works, with p50 84 ms. There is no direct route out. The intranet bridge must use the HTTP transport,
  as the tunnel already does.
- **Go/no-go:** the network says go: a real WebSocket at about 70 ms from mobile data. The shared instance's freezes say
  "load relief first" (work item 1). Without it, every game would see a stall over 300 ms every few seconds.

## Results

### Phones (from `/_probe/reports`)
| When (UTC) | Network | Client | WS connect | WS p50 / p90 / max | Stalls > 300 ms | Lost | HTTP p50 / p90 / max |
|---|---|---|---|---|---|---|---|
| 02:31 | Mobile data | Android 10, Chrome 158 | 1078 ms | 67 / 305 / 815 ms | 13 | 0 / 599 | 165 / 304 / 1177 ms |

Server side for that run: client network `42.72.60.x` (a Taiwan mobile carrier), 2 X-Forwarded-For hops (the App Service
front end only, no proxy), HTTP/1.1. The instance froze 24 times over 200 ms in the 5 minutes before the report.

### This laptop (`tools/probe/probe-client.mjs`, Node 26)
| Run (UTC) | WS connect | WS min / p50 / p90 / p99 / max | Stalls > 300 ms | Lost | HTTP p50 / p90 / max |
|---|---|---|---|---|---|---|
| 02:25 | 425 ms | 51 / 69 / 285 / 524 / 633 ms | 4 | 0 / 514 | 88 / 247 / 1313 ms |
| 02:27 | 354 ms | 52 / 163 / 712 / 1787 / 1920 ms | 13 | 0 / 504 | 184 / 880 / 1508 ms |

- **No company proxy on this laptop:** no `HTTP(S)_PROXY` (only `NO_PROXY=127.0.0.1,localhost`), WinHTTP is "Direct
  access", the WinINet proxy is off (`ProxyEnable 0`), and git has no `http.proxy`.
- **The laptop is on the same mobile network:** Azure saw it from `42.72.60.x`, the same network as the phone. It is on
  Wi-Fi `10.240.218.7`, most likely a phone hotspot, so its numbers are mobile-data numbers too.
- **The second run was hit by the instance:** `hostLag` logged 18 freezes from 02:26:50 to 02:27:39, up to 652 ms at
  02:27:38.9.
- Node's timers on Windows fire about every 58 ms rather than every 50 ms, so the laptop sent about 510 pings in 30 s
  instead of 600. The phone's browser sent 599.

### aiservices through Skyhigh (`tools/probe/aiservices-ws-check.ps1`)
```
HTTP via Skyhigh: 20/20 answered, min 82 ms, p50 84 ms, p90 100 ms, max 258 ms; via=1.1 192.9.200.22 (Skyhigh Secure Web Gateway 12.2.25.58768)
WebSocket via Skyhigh: FAILED after 256 ms: WebException (400)
WebSocket direct (no proxy): no answer within 15 s
```
This confirms the earlier finding: Skyhigh refuses WebSocket upgrades, and aiservices has no direct internet route.
The intranet bridge (DirectoryLookup, TTS) has to use the HTTP transport. Its round trip, about 84 ms, doesn't matter
for sign-in or prefetched voices.

## The probe

- **Page:** <https://test-officialwebsite.azurewebsites.net/PartyElephant/_probe/>
- **Reports:** <https://test-officialwebsite.azurewebsites.net/PartyElephant/_probe/reports> (JSON, the last 200, kept
  in memory only, so a restart or deploy clears them)
- **Code:** `src/PartyElephant.Cloud/Probe.cs` and `probe.html` (embedded in the app).

**What the page does:**
- It runs a 30 s WebSocket test (`/_probe/ws`, echo) at 20 pings/s, measuring the connect time, whether the upgrade
  succeeded, the round trips (min, p50, p90, p99, max), lost pings, and stalls. A stall is a run of pings over 300 ms
  or lost.
- If the WebSocket fails (refused, closed early, or no echo within 5 s), it runs the same test over plain HTTP:
  `POST /_probe/http` echo, at most 4 requests in flight. A checkbox runs the HTTP test after a working WebSocket too.
- It shows a verdict and big numbers, has a "Copy results" button, and posts the results to `/_probe/report`.

**What a report holds:** it is anonymous, with no names. It has the network the user picked ("Mobile data", "Home Wi-Fi"
or "Other"), the user agent, the numbers, and what the server saw: the client address masked to its network (`a.b.c.x`),
the `Via` header, the number of X-Forwarded-For hops, the HTTP version, and the instance's `hostLag` snapshot.

**Cost:** it runs only while a page is open. Limits:
- at most 30 probe sockets at once, each for at most 90 s;
- messages of 512 bytes at most;
- reports of 8 KB at most, and 60 reports a minute.

The probe doesn't touch the rooms' relay or the tunnel.

## Instructions for the user
1. On a phone, **turn off Wi-Fi** (to test mobile data), or connect to home Wi-Fi, and open
   <https://test-officialwebsite.azurewebsites.net/PartyElephant/_probe/>.
2. Pick the network, tap **Start the 30-second test**, and keep the screen on.
3. The results are sent on their own. If the page says it couldn't send them, tap **Copy results** and paste them to
   me.
4. Useful runs: each phone on mobile data and on home Wi-Fi; iPhone and Android; and a run in the evening, when other
   apps on the plan may be busier.

**From a computer:**
```
node tools/probe/probe-client.mjs https://test-officialwebsite.azurewebsites.net/PartyElephant/ 30 --report "Home Wi-Fi"
powershell -NoProfile -ExecutionPolicy Bypass -File tools\probe\azure-site-info.ps1        # region, plan, site settings (read-only)
powershell -NoProfile -ExecutionPolicy Bypass -File tools\probe\aiservices-ws-check.ps1    # aiservices via Skyhigh (needs .local\roomb.ps1)
```

## Still to measure
- **Home internet:** no "Home Wi-Fi" report yet.
- **iPhone (Safari):** no report yet.
- **East Asia (Hong Kong) vs Japan East:** the base round trip from Taiwan mobile data to Japan East is about 50 ms,
  already within the game's budget, so a region move matters less than the instance's freezes. It is worth measuring
  only if a new plan is created anyway, by deploying the probe to a free test site in East Asia.
- **After load relief (work item 1):** run the probe again. Target: p90 under 120 ms and no stall over 300 ms in 30 s.
