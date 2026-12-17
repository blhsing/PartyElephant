# Plan: run the online game server on Azure (option 4)

Status: plan only, nothing built. Written 2026-12-17.

## Decisions (user, 2026-12-17)
1. **Internet players come first:** the game server moves to Azure; office players accept the longer path.
2. **No new Azure plan:** the game server runs inside the existing `PartyElephant.Cloud` app on the shared plan (S1, 1 vCPU, 1.75 GB), so the plan's load must come down (see "Load relief").
3. **Player data moves to Azure:** the store lives with the game server; the intranet bridge only carries sign-in (DirectoryLookup) and voices (TTS).

## Why
Today the online game runs on aiservices (`PartyElephantOnline`, `127.0.0.1:18130`). Internet players reach it through a long path:

```
phone ──internet──► Azure app (static page, front door) ──tunnel over HTTPS via Skyhigh (TLS-inspected)──► aiservices game server
```

Measured on 2026-12-16 and 2026-12-17:
- **Intranet round trip:** p50 3 ms.
- **Through Azure:** best 122 ms, p50 136–220 ms, p90 190–620 ms.
- **Azure stalls:** 1–4 s about every 10–15 s, caused by the overloaded shared App Service plan.
- **Skyhigh:** adds about 42 ms to every first-seen URL. Its TLS inspection strips WebSocket upgrades, so the tunnel has to use HTTP long-poll.
- **This laptop to Azure:** best 50 ms, average 104 ms.

Running the game loop on Azure removes the tunnel and Skyhigh from every game message. An internet player's round trip would become their own ping to Azure, about 50–100 ms, using a real WebSocket.

## The trade-off
- **Intranet players get slower.** Today they get 3 ms. Afterwards they cross the company's internet egress to Azure, and every player hears the same game, so there is no way to keep a 3 ms path for them. The cost depends on how company Wi-Fi phones reach the internet: a direct NAT egress would mean about 50–100 ms, but if Wi-Fi traffic also goes through Skyhigh with inspection, WebSockets from the office would break exactly as the tunnel's did. **Measure this before deciding** (work item 0).
- **Who plays online?** Coworkers practising, from the office (intranet) or from home (internet). If most practice happens in the office, the current design (server on the intranet) is the better default, and the real fix is the Azure plan (option 1).
- **The party itself is unaffected either way.** Party mode runs on the host laptop.

## Architecture
```
phones / TV view ──WebSocket (wss)──► Azure: PartyElephant game server (new dedicated App Service plan, single instance)
                                          │  game loop, sessions, rotation, hosts director, TV feed, admin
                                          │
                                          └──"intranet bridge" (aiservices opens it outbound, HTTP transport via Skyhigh;
                                              requests flow Azure → aiservices over it)
                                                 ├─ DirectoryLookup /verify   (TMC sign-in; not real-time)
                                                 ├─ Qwen3-TTS on aiml03       (host voices; prefetched, cached on Azure)
                                                 └─ player store on aiservices (prefs, history; async writes)
```

### What moves to Azure
- **Online game host:** `OnlineGameHost`, the 60 Hz perpetual loop, the WebSocket `/online/ws`, the TV feed, the hosts' Director, the API and admin. This is the existing `PartyElephant.Online` app, hosted on Azure instead of as a Windows service.
- **Static files:** the phone page, models and audio (the Cloud app serves these today).
- **One instance only:** the game state lives in memory. Use no scale-out, ARR affinity on, WebSockets on, Always On, and a health check that doesn't recycle mid-game.

### Hosting under the decisions: inside the existing Cloud app
- **Where:** the online game host (`PartyElephant.Online` as a library) is hosted inside `PartyElephant.Cloud` at `test-officialwebsite.azurewebsites.net/PartyElephant/`. The "no room id → online" rule and the laptop rooms' relay stay in the same process. The tunnel front and the `/online` forwarding are removed once cut over.
- **Single instance:** the shared plan already runs one instance; keep it so, and turn on Always On and WebSockets for the site.
- **Player store on Azure:** SQLite on the instance's fast local disk (`D:\local`), not on the network share `D:\home`, where SQLite locking and WAL are unreliable. A consistent snapshot (SQLite backup API) is copied to `D:\home\data\PartyElephantOnline\` every 60 s and on shutdown, and restored at start when the local copy is missing (a platform move or restart). Worst case, about 60 s of results are lost after a crash. A one-time export from aiservices' `players.db` seeds it at cutover.
- **Data location:** employee names, avatars and play history then live on Azure (the user's decision). Sign-in passwords never do: they pass through the bridge to DirectoryLookup and are not stored.

### Load relief (required, since the plan isn't upgraded)
- **The cause:** the stalls come from the shared instance freezing: memory at 85–96%, CPU often at 100%. About 90% of its requests are the DeskFerry room-b relay (`/relay`, 1,000–7,200 requests/min in the root site's `w3wp`).
- **The relief:** move DeskFerry's room-b traffic to its own Go relay on the OCI VM (`217.142.228.117`, `deskferry-relay.service`), or reduce its polling rate. That removes most of the load at no cost, and helps the laptop party's Azure-relayed phones too. It needs the user's OK, since DeskFerry is the user's tool (and the coordinator uses it to reach room b).
- **Verify:** the front's `hostLag` monitor (`/_tunnel/status`, now in the Cloud app) shows the instance's freezes. Target: no freeze over 300 ms during a 1-hour soak with a game running.
- **If freezes remain:** game ticks that run late are caught up deterministically, the phones' prediction hides short gaps, and the TV view's jitter buffer absorbs them. But multi-second freezes would still be felt; then the remaining options are a cheaper dedicated plan (B1/B2) or the OCI VM (below).
- **Free alternative host:** the OCI VM. A Linux .NET host beside the DeskFerry relay; the VM shape and RAM are unknown, so check them first. It needs HTTPS for the phone page (mixed content), so it would need a domain plus Let's Encrypt, or an Azure front that proxies WebSockets, which brings Azure back into the path. Consider it only if load relief fails.

### What stays on the intranet, reached through an intranet bridge
- **DirectoryLookup** (TMC sign-in). Called a few times per player; its latency doesn't matter.
- **Qwen3-TTS** (aiml03, shared in production). Lines are generated ahead of time; clips are cached on Azure's disk and served from there.
- (The player store moves to Azure, by decision 3; see above.)
- **The bridge:** reuse the tunnel code with the roles reversed. aiservices still opens the link outbound (the only direction allowed), using the HTTP transport through Skyhigh. On Azure, a small client issues HTTP requests over it to a minimal proxy on aiservices. The proxy allows only DirectoryLookup `/verify`, the TTS speech route, and the store API, with key-authenticated, allow-listed routes. Secrets stay on aiservices where possible: the bridge carries the requests, and the aiservices side adds the Directory and TTS keys itself.

### Hosting choice on Azure
- **Recommended:** a new App Service plan for Party Elephant alone (Windows or Linux, P0v3 or P1v3 ≈ 1–2 vCPU), in the region closest to Taiwan (East Asia, Hong Kong; or Japan East).
- **Avoid** the current overloaded shared S1 plan. Its stalls would hit the game loop directly.
- **Address:** a separate site, e.g. `partyelephant-online.azurewebsites.net`. The existing `test-officialwebsite.azurewebsites.net/PartyElephant/` keeps serving laptop-mode rooms and the page, and links or redirects online players to the new site (the "no room id → online" rule stays). Alternatively, move the whole existing site to a bigger plan (option 1) and host the game loop inside the Cloud app; that is simpler, but it stays exposed to the other apps on the plan.
- **Cost:** a dedicated P0v3/P1v3 plan runs monthly. Your call; you own the subscription.

### Intranet access afterwards
- `http://aiservices/PartyElephant/` becomes a redirect to the Azure site, or is kept as a page that connects to Azure.
- If company Wi-Fi goes through Skyhigh with inspection (work item 0), browsers' WebSockets to Azure would be stripped too. The page would then need a fallback transport (long-poll over HTTPS) for office phones, or IT would need to exempt the game's Azure host. **This is the biggest risk of the plan.**

## Work items (rough effort)
0. **Measure first (½ day):** from a phone on company Wi-Fi, run a WebSocket echo to an Azure test endpoint. Check whether the upgrade survives, the round trip, and whether the traffic passes through Skyhigh inspection. Also measure the home internet path, and Azure region round trips from Taiwan (East Asia vs Japan East). **Go/no-go point.**
1. **Load relief (½ day, with the user's OK):** move DeskFerry's room-b relay traffic to the OCI Go relay (or lower its polling), then verify with `hostLag` that the shared instance stops freezing. **This is a second go/no-go point:** if the freezes remain, stop and reconsider the host.
2. **Host the online game inside `PartyElephant.Cloud` (¾ day):** load `PartyElephant.Online` as a library, configuration via App Settings in place of the Windows-service `secrets.json`, data paths and logs, Always On and WebSockets on the site, and the deploy script updated.
3. **Intranet bridge (1 day):** the reversed tunnel roles, the allow-listed proxy on aiservices (DirectoryLookup, TTS, store), key auth, timeouts, and health lines on the admin page.
4. **Store on Azure (½ day):** SQLite on `D:\local` with periodic snapshots to `D:\home`, restore at start, and a one-time import from aiservices' `players.db`; an export tool for backups.
5. **TTS over the bridge (¼ day):** prefetch and cache on Azure; the Director's deadline fallback stays as it is.
6. **Routing and cutover (¼ day):** redirect the old online entry points; the phone and TV pages get the new WebSocket base URL from `/api/online/config`.
7. **Tests and soak (½ day):** run the existing online tests against the Azure host; a 1-hour soak with bots and scripted phones from outside and inside the company network; bridge outage drills (directory, TTS and store down, with the game continuing).

**Total: about 3.5–4 days**, after work item 0 says go. Don't start before the party (12-18 17:00): it touches the online service only, but the risk and effort aren't worth it this week.

## Built: hosting, store and cutover (work items 2, 4, 6)
- **Library:** `PartyElephant.Online` is hosted by `OnlineApp.AddOnlineGame(services, config, env, directIntranet)` and
  `app.MapOnlineGame()`. The Windows service (`OnlineApp.Build`) uses both and stays the fallback host. Its settings file is now
  `appsettings.Online.json`, because a second `appsettings.json` would collide in the Cloud app's output.
- **Switch:** `Online:Mode` in the Cloud app (`src/PartyElephant.Cloud/CloudApp.cs`):
  - `tunnel` (the default) is today's forwarding.
  - `local` hosts the game in-process: `/online/ws`, `/api/online/*`, `/admin/*`, the store. The tunnel front then forwards nothing but keeps `/_tunnel/status` (hostLag).
  - `/api/health` reports `online`.
  - Cutover and rollback are one setting in `appsettings.Local.json`: `deploy\deploy-azure.ps1 -ModeOnly -OnlineMode local|tunnel`.
- **aiservices:** `Online:Game=off` keeps the Windows service up (tunnel, the bridge's aiservices end) without the game, store, API, page or admin.
- **Intranet calls:** `DirectoryClient` and the hosts' speech use the named clients `directory` and `tts`.
  - On Azure the bridge (`AddIntranetBridge`) provides them, and no Directory or TTS key is set there.
  - The Windows service registers them as direct connections.
- **Store on Azure:**
  - **Live database:** `players.db` lives in `%TEMP%\PartyElephantOnline` (`D:\local\Temp`). It survives this app's process restarts (deploys, crashes). A site restart resets it, and it does not move to another instance.
  - **Snapshots:** `StoreSnapshots` writes a SQLite-backup copy to `%HOME%\data\PartyElephantOnline\players.db` every 60 s when the store changed, and on a graceful stop.
  - **Restore:** at start, the snapshot is restored when the local copy is missing.
  - **Import:** `{data}\import\players.db` replaces the store once. The old store is kept as `players.db.before-import-*`.
  - **Back in tunnel mode:** the app snapshots a leftover local store that is newer than the share's copy.
- **Export tool (aiservices):** `PartyElephant.Online.exe export-store <file>` writes a consistent single-file copy of the live store, opened read-only.

### Cutover (coordinator)
1. **Deploy everything merged, still in tunnel mode:** `deploy\deploy-azure.ps1 -OnlineSecrets -EnableBridge -SiteSettings`.
   - `-EnableBridge` writes `Bridge:Enabled=true`, so the intranet bridge uses the tunnel key (a separate `Bridge:Key` takes precedence).
   - The app runs out-of-process (httpPlatformHandler) on `127.0.0.1:%HTTP_PLATFORM_PORT%`, so the bridge's TV pump finds the game's loopback `/online/ws?role=tv` without `Bridge:TvSourceUrl`.
   - `-OnlineSecrets` writes `Cookie:Key` and `Host:Key` from the same inventory rows as aiservices' `secrets.json`. The same cookie key keeps players signed in, and the same host key keeps the laptops working.
   - To carry the writer's `Writer:*` keys too, add `-OnlineSecretsFile <copy of aiservices' secrets.json>` and delete the copy afterwards.
   - `-SiteSettings` turns WebSockets and Always On on if they are off.
   - Check that `/api/health` shows `online = tunnel` and that play still works through the tunnel.
2. **Between rotations, stop the game on aiservices:** set `Online:Game=off` (plus the bridge mode) and restart `PartyElephantOnline`.
3. **Export the store on aiservices:** `PartyElephant.Online.exe export-store C:\ProgramData\AIServices\PartyElephantOnline\export\players.db`. Leave the original untouched; it is the rollback base.
4. **Upload the export through Kudu** to `api/vfs/data/PartyElephantOnline/import/players.db`:
   - PUT the folder `.../import/` first.
   - Optionally upload `online-settings.json` (the admin's rotation settings) to `api/vfs/data/PartyElephantOnline/online-settings.json`.
5. **Switch:** `deploy\deploy-azure.ps1 -ModeOnly -OnlineMode local`. It rewrites `web.config` unchanged so IIS restarts the app, then waits for `/api/health` to report `online = local`.
6. **Verify:**
   - `/api/online/health` answers.
   - `/_tunnel/status` shows `mode: local`, and its hostLag is watched.
   - The admin health shows store counts equal to the export, `storeSnapshot` ok, and `directory`, `tts` and `bridge` ok.
   - Kudu shows `import/players.db.imported-*`.
   - A phone signs in and plays.
   - The aiservices TV relay shows the game.

### Rollback
1. **Switch back:** `deploy\deploy-azure.ps1 -ModeOnly -OnlineMode tunnel`. At start the app copies the latest local store to `%HOME%\data\PartyElephantOnline\players.db`.
2. **To keep the results played on Azure:** download that file from Kudu (`api/vfs/data/PartyElephantOnline/players.db`) and put it in `C:\ProgramData\AIServices\PartyElephantOnline\import\players.db` on aiservices. The service imports it at start and keeps its old store as `players.db.before-import-*`.
3. **Restart the aiservices game:** remove `Online:Game=off` and restart `PartyElephantOnline`. It reconnects the tunnel within about 30 s; check `/_tunnel/status` for `connected: true`.

## Risks
- **Company Wi-Fi inspection** breaking WebSockets for office players (work item 0).
- **Single-instance hosting:** a platform restart drops the running rotation. The perpetual game survives it (players rejoin; the rotation resets), but it is visible.
- **Bridge outage:** sign-ins and new voices stop, but the game continues for signed-in players with cached clips and canned captions.
- **Cost** of a dedicated plan.
- **Data location:** with the player store kept on aiservices, employee data stays inside the company; only transient game state lives on Azure.

## Still open
- **Load relief:** OK to move DeskFerry's room-b relay to the OCI Go relay (or lower its polling)? Without it, the shared plan's freezes would hit the game loop directly.
- **Timing:** start after the party (12-18), after work items 0 and 1 pass.
