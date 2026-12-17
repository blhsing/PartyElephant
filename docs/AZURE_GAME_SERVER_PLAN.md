# Plan: run the online game server on Azure (option 4)

Status: plan only, nothing built. Written 2026-12-17.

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

### What stays on the intranet, reached through an intranet bridge
- **DirectoryLookup** (TMC sign-in). Called a few times per player; its latency doesn't matter.
- **Qwen3-TTS** (aiml03, shared in production). Lines are generated ahead of time; clips are cached on Azure's disk and served from there.
- **Player store** (names, avatars, karts, history): keep the SQLite file on aiservices, so employees' data stays inside the company. Azure keeps a write-behind queue (results, prefs) and a read cache (profile at sign-in). An outage of the store must never stall the game loop.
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
1. **Azure plan and site (½ day):** create the dedicated plan and site, with WebSockets, Always On, ARR affinity, one instance, a health check and a deploy script (like `deploy/deploy-azure.ps1`).
2. **Host `PartyElephant.Online` on App Service (½ day):** configuration via App Settings/Key Vault in place of the Windows-service `secrets.json`, data paths, and logs.
3. **Intranet bridge (1 day):** the reversed tunnel roles, the allow-listed proxy on aiservices (DirectoryLookup, TTS, store), key auth, timeouts, and health lines on the admin page.
4. **Store over the bridge (½ day):** a write-behind queue on Azure with retry, a profile read cache, and a migration-free cutover (the SQLite file stays where it is).
5. **TTS over the bridge (¼ day):** prefetch and cache on Azure; the Director's deadline fallback stays as it is.
6. **Routing and cutover (¼ day):** redirect the old online entry points; the phone and TV pages get the new WebSocket base URL from `/api/online/config`.
7. **Tests and soak (½ day):** run the existing online tests against the Azure host; a 1-hour soak with bots and scripted phones from outside and inside the company network; bridge outage drills (directory, TTS and store down, with the game continuing).

**Total: about 3.5–4 days**, after work item 0 says go. Don't start before the party (12-18 17:00): it touches the online service only, but the risk and effort aren't worth it this week.

## Risks
- **Company Wi-Fi inspection** breaking WebSockets for office players (work item 0).
- **Single-instance hosting:** a platform restart drops the running rotation. The perpetual game survives it (players rejoin; the rotation resets), but it is visible.
- **Bridge outage:** sign-ins and new voices stop, but the game continues for signed-in players with cached clips and canned captions.
- **Cost** of a dedicated plan.
- **Data location:** with the player store kept on aiservices, employee data stays inside the company; only transient game state lives on Azure.

## Decisions for you
1. Should office players keep 3 ms, with the server on the intranet (today's design plus the Azure plan fix), or should internet players come first (this plan)? Work item 0's numbers will tell how much each side gains or loses.
2. Spend on a dedicated Azure plan, and which region?
3. Keep the player data on aiservices (recommended) or move it to Azure?
