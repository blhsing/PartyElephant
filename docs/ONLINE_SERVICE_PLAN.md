# Party Elephant Online: plan (rev. 2, not built)

## Context
Coworkers should be able to practice and play on their own, before the Christmas party (5 pm on 2026-12-18), without the host laptop. An always-on
online game plays every minigame in rotation, with a ranking and podium per rotation and no gift exchange. Players sign in as TMC employees and play under
their real names. Their avatar, kart, preferences and play history are stored centrally and reused by the party laptop. Its writer-backed hosts can then talk
about each player's record. The user (employee 902216, ben_hsing@tmcnet.com.tw) is the only admin.

## Addresses and hosting
- **Internet:** `https://test-officialwebsite.azurewebsites.net/PartyElephant/`, the existing Azure app.
  - **With `?room=CODE`:** today's laptop rooms (relay plus WebRTC), unchanged.
  - **Without a room code:** the online game. The page is still served by Azure; the online API, WebSocket and admin traffic is forwarded through the tunnel.
- **Intranet:** `http://aiservices/PartyElephant/`, the same page and the same online game, served directly. Not listed in the aiservices portal.
- **The online service runs on aiservices itself.** It is a Windows service (`PartyElephantOnline`, self-contained .NET 10, a free host port such as `18130`,
  installed like `AIServicesPortal/deploy/directory-lookup/Install-DirectoryLookup.ps1`: `D:\PartyElephantOnline\app`, secrets and data under
  `C:\ProgramData\AIServices\PartyElephantOnline\`). It does not run in k8s or docker.
  - **Intranet entry:** an IIS app `/PartyElephant` (`AnonymousApp`) on aiservices, reusing the AppFront proxy, which already bridges WebSockets (one entry
    in `Install-AppFront.ps1`).
  - **Internet entry:** the service opens the InternetTunnel itself (`Tmc.InternetTunnel.Client`: `AddInternetTunnel()` / `UseInternetTunnelOrigin()`) to the
    Azure front. The front logic (YARP plus the tunnel listener, from `AIServicesPortal/src/InternetTunnel/Front`) is built into `PartyElephant.Cloud`, so
    `/PartyElephant` stays one Azure app. It routes `online/*`, `admin/*` and `api/online/*` (HTTP and WebSocket) through the tunnel and keeps the existing
    routes. Tunnel key: a new inventory row "PartyElephant prod internet tunnel key".
  - **Why aiservices:** it can reach DirectoryLookup (`172.16.10.192:18700`, the host is allowed) and the Qwen3-TTS service (aiml03:8190) directly, so no
    bridge is needed.
  - **Watch:** aiservices had only about 4 GB of free RAM and no GPU. The service targets under 400 MB and is CPU-only; the 60 Hz sim is about 1–2 ms per tick
    for 36 karts.

## Work items
1. **`PartyElephant.Online`** (new project, `net10.0`).
   - It runs one perpetual `Session` on a 60 Hz loop, reusing `GameHost`'s tick and publish logic without photos, hotspot, display socket or DPAPI.
   - It serves:
     - a phone WebSocket transport (modelled on `DevLink/DevPhoneTransport.cs`), for direct intranet and tunnelled internet connections;
     - the static page, for the intranet;
     - `api/online/*`: sign-in, profile and prefs, the TV-view feed, the speech clips;
     - the admin UI.
   - Data is SQLite under ProgramData. Installed by `deploy/online/Install-Online.ps1`, over remoting with the "aiservices local administrator" inventory row,
     like DirectoryLookup.
2. **Perpetual mode in Core** (`SessionOptions.Perpetual`; `Session.Flow.cs`, `Session.Players.cs`, `Session.Bots.cs`):
   - **Pauses:** no pause for a disconnect, a hidden page, host focus or a manual pause. Graphics adjustments and the settings sheet keep their current holds
     and limits (60 s per opening, 120 s per round, others may skip after 15 s).
   - **Leaving and rejoining:** a disconnect or quit mid-round removes the player from that round with no pause. A rejoin or new join is `Late` until the next
     minigame.
   - **Rotation:** one pass of all enabled minigames, then a timed podium of about 20 s, then a new rotation with scores reset. The ranking covers everyone who
     played at least one round. No White Elephant.
   - **Flow:**
     - The rotation auto-starts with at least one human and idles with none.
     - **Practice cap:** ends when everyone is Ready or the cap runs out. The cap is an admin setting, default 1 minute.
     - **Minimum players:** an admin setting, default 8. When fewer humans are online, bots on the lowest skill (Easy) fill the empty seats. Each joining
       human takes a bot's seat at the next minigame, and a leaving human's seat is refilled by a bot from the next minigame. Bots aren't recorded or ranked
       in the player store; they do appear on the rotation's podium as bots.
     - Departed players are pruned between rounds.
3. **The online page** (`web/play`, online mode when there is no `?room`):
   - **Sign-in:** the TMC form (employee ID or e-mail plus password, the ImageEditor flow), then the lobby or wait screen, then play.
   - **Device choice:**
     - **Desktop browsers** (non-mobile user agent or no touch) open the **TV broadcast view** (a spectator view; no sign-in needed to watch, or the admin's
       choice).
     - **Mobile:** a "Watch the TV view instead" switch lets someone spectate instead of playing.
   - **Rally, Pop and Sizzle:** the existing phone views.
   - **Glide, Trapdoor Twirl and Bumper Bash:** new **landscape JS game views** that redraw the TV screen of each game on the phone. They use the phone 3D stack
     (`gl3d.js`, `glb.js`, `models3d.js`, `bakeStatic`), with phone-sized copies of the TV's GLBs and textures and a `PhoneView()` added to each sim. The
     **semi-transparent controls** sit at the bottom-left and bottom-right, reusing the landscape controller overlay now being built for laptop mode.
4. **The browser TV broadcast view** (`web/play/js/tv/`): a shared spectator camera, standings, minimap and tickers, and the hosts' captions and voice.
   - Rally and Pop reuse `rally3d`/`pop3d` with a broadcast camera (the same director and framing rules as the TV, simplified).
   - Sizzle, Glide, Trapdoor and Bumper use their new views in spectator mode.
   - Lobby, results, ranking and podium are drawn as TV-style screens.
   - This is not the Godot TV: Godot can't export C# to the web, and streaming it would need a GPU and add about 200 ms of lag.
   - **Graphics settings:** it renders with WebGL on the viewer's own GPU, so it gets its own graphics settings.
     - **Levels:** the phone's levels (Basic, Low, Standard, High) plus resolution scale. Auto-detected at first load with `gpucaps`, then saved per browser.
     - **Watcher-only:** changing them in the TV view never pauses the game, because a watcher isn't a player.
     - **Auto step-down:** an fps monitor drops a level on a weak GPU, with a toast.
     - **Desktop extras:** on top of High, if the GPU allows: higher-resolution textures (TV-resolution copies where available), more distant karts and
       effects, shadows, and an "Ultra" level that is desktop-only.
5. **TMC sign-in** (`GameSettings.RequireTmcAuth`: off by default; seeded on for the user's install and for the online service).
   - **Verification:** the service sends the credentials to DirectoryLookup `/directory/v1/verify` with its own client key (`-Clients ...partyelephant`, inventory
     row "aiservices directory lookup key (partyelephant)").
   - **Session cookie:** signed, HttpOnly, 60 days. Throttling follows ImageEditor. Passwords are never stored or logged.
   - **Real names:** in TMC mode the name box is replaced by the AD `displayName` (shortened only for display if it's too wide).
   - **The party laptop's host app:** in TMC mode its phones sign in through the online service's `api/online/auth` (via Azure).
6. **Player store** (SQLite):
   - **Data:** employee ID → name, avatar, car, paint, talent, language, graphics level, voice mute; per round: game, place, points, date, source (online or
     party).
   - **Prefs:** load at sign-in and are written on change.
   - **History for the hosts:** `PlayerHistoryBook` / `FactsSheet` (`Core/Broadcast/`) gain the record. The party laptop pulls profiles and history
     (`api/online/host/*`, host key) and uploads the party's results.
7. **Hosts online:**
   - **Lines:** the `Director` pacing (airtime budget, two hosts' turns) with canned `TemplateLines` and `EvergreenBank` lines.
   - **Speech:** generated directly on aiml03 with a new TTS key. Name-free lines are rendered once and cached; named lines get a live deadline, falling back
     to the nameless line or silence.
   - **Playback:** phones and the TV view play the clips with a mute toggle (online mode only; the phone's no-sound rule otherwise stays).
   - **The paid writer:** off by default. The admin can switch it on to add generated banter and player-record talk. Its endpoints are reached through the host's
     outbound proxy (Skyhigh `192.9.200.22:9090`). Keys are kept in a ProgramData file readable only by the service; they are never shown in the UI.
8. **Admin UI** (`/PartyElephant/admin`; TMC sign-in; `Admins: ["902216"]`):
   - **Live view:** minigame, phase, players and pings.
   - **Players:** history, prefs, ban.
   - **Rotation settings:** minigames, minimum players (default 8; Easy bots fill the gap), practice cap (default 1 min), laps, podium time.
   - **Writer:** on or off.
   - **Controls:** skip or next, reset.
   - **Health:** DirectoryLookup, TTS, the writer and the tunnel.
   - **Export:** CSV.

## Order (the party is 2026-12-18 17:00; the party laptop build freezes about 12:00 that day from a tested commit and is never touched by online work)
- **Phase 1 (12-16 → 12-17):**
  - the Core perpetual mode and tests;
  - `PartyElephant.Online` on aiservices (intranet first);
  - TMC sign-in;
  - the player store;
  - the minimal admin page;
  - Rally, Pop and Sizzle playable online;
  - canned host voice.
  - Then the Azure tunnel route.
- **Phase 2 (12-17):**
  - the landscape views for Glide, Trapdoor and Bumper (each joins the online rotation when ready);
  - the browser TV broadcast view;
  - the writer toggle;
  - the party laptop's profile and history sync and TMC mode.
- **In parallel now:** landscape controllers for laptop mode (in progress), which become the online overlay.

## Needs from the user
- **New inventory rows:** "PartyElephant prod internet tunnel key", "aiservices directory lookup key (partyelephant)" and "Qwen3-TTS speech service key
  (PartyElephant)".
- **Server changes:** permission to run the installers on aiservices (a Windows service, a firewall rule and an IIS app) and to update `Install-AppFront.ps1`
  and the DirectoryLookup clients.
- **Azure:** permission to redeploy `/PartyElephant` with the tunnel front built in (the relay and laptop rooms keep working).

## Verification
- **Core tests:** a disconnect mid-round means removal with no pause; a rejoin is Late until the next round; a timed podium and reset follow each rotation;
  graphics and settings holds still work; departed players are pruned.
- **Soak:** 24 h on the intranet with bots plus scripted phones (`web/test` live harness), watching RAM under 400 MB, the tick time, and socket churn through
  AppFront and the tunnel.
- **Sign-in:** a real login on phones (Chrome, Safari, LINE in-app, the hotspot portal), a wrong password and throttling; the name appears.
- **Addresses:** both answer: the intranet `aiservices/PartyElephant/` and Azure `/PartyElephant/` (no room). `?room=` still reaches the laptop.
- **Views:** a desktop browser opens the TV view, and phones switch to it on request. Glide, Trapdoor and Bumper play in landscape with the overlay controls.
- **Hosts:** cached and live name clips, mute, and the writer toggle.
- **Admin:** only 902216 gets in.
