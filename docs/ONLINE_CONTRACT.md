# Party Elephant Online: build contract (shared by all helpers)

The plan is `docs/ONLINE_SERVICE_PLAN.md`. This file fixes the names and interfaces, so parallel work fits together. Change it only through the coordinator.

## Layout
- `src/PartyElephant.Online/`: a new ASP.NET Core project, `net10.0`, self-contained `win-x64` publish. Folders:
  - `Hosting/` (`OnlineGameHost`, the 60 Hz loop)
  - `Transport/` (phone WebSocket)
  - `Auth/` (`TmcAuth`, `DirectoryClient`)
  - `Store/` (SQLite `PlayerStore`)
  - `Hosts/` (`OnlineHosts`, speech)
  - `Admin/` (admin API)
  - `TvFeed/`
  - `wwwroot-admin/`
- `tests/PartyElephant.Online.Tests/`: xUnit.
- `deploy/online/`: `Install-Online.ps1` (aiservices Windows service), `Install-OnlineFront.ps1` (IIS app plus AppFront entry), and key setup.
- Phone and TV-view code: `web/play/js/online/` (sign-in, online flow, voice player), `web/play/js/tv/` (browser TV broadcast), and per-game views
  `web/play/js/glide3d.js`, `trapdoor3d.js`, `bumper3d.js`.

## Hosting
- Windows service `PartyElephantOnline` on aiservices (`172.16.10.192`), Kestrel on `http://127.0.0.1:18130`, binary in `D:\PartyElephantOnline\app`, data,
  secrets and SQLite in `C:\ProgramData\AIServices\PartyElephantOnline\`. Secrets come from `secrets.json` there:
  - `Directory:Key`
  - `Tts:Key`
  - `Internet:Key`
  - `Writer:*`
  - `Host:Key` (for the party laptop)
  - `Cookie:Key`
- Path base `/PartyElephant`. The intranet reaches it at `http://aiservices/PartyElephant/` (IIS app, AppFront, AnonymousApp). The internet reaches it at
  `https://test-officialwebsite.azurewebsites.net/PartyElephant/` through InternetTunnel: the service is the client (`Tmc.InternetTunnel.Client`, project
  reference copied or linked from AIServicesPortal) and `PartyElephant.Cloud` is the front. `Internet:Transport` picks how each tunnel connection travels:
  `websocket`, `http` (plain HTTPS: pipelined POSTs up, long-poll GETs down, acknowledged byte offsets; `src/PartyElephant.Online/Tunnel/HttpTunnelWire.cs`)
  or `auto` (WebSocket first, then HTTP). aiservices uses `http`: its Skyhigh proxy TLS-inspects and strips WebSocket upgrades.
- **Cloud routing:** requests with `room=` in the query, and the existing `/api/host`, `/api/play`, `/api/health` and `/api/room/*` routes, stay local. Static
  `play` files stay local too. These are forwarded through the tunnel: `/online/*` (WebSocket `/online/ws`), `/api/online/*` and `/admin/*`.

## Core: perpetual mode (`src/PartyElephant.Core`)
- `SessionOptions.Perpetual: PerpetualOptions?`, null meaning off, so today's behaviour is unchanged.
- ```csharp
  public sealed record PerpetualOptions {
    public int MinPlayers { get; init; } = 8;
    public double PracticeCapSeconds { get; init; } = 60;
    public double PodiumSeconds { get; init; } = 20;
    public BotSkill FillSkill { get; init; } = BotSkill.Easy;
    public IReadOnlyList<string>? Minigames { get; init; }   // null = all registered and allowed
  }
  ```
- **Behaviour:** as in the plan, item 2. Players are tagged so Easy filler bots are excluded from records.
- **Events the store records,** raised on `Session`:
  - `RoundFinished(RoundRecord)`: minigame, participants with playerKey, place and points;
  - `RotationFinished(RotationRecord)`.
- **Mutable at runtime:** `Session.SetPerpetual(PerpetualOptions)` (the admin changes it).

## Identity
- In TMC mode a player's `playerKey` = `"tmc:" + employeeId`, and the display name is the AD `displayName`.
- The phone sends `{t:'hello', ..., auth:<token>}`. The token is a signed session cookie value, also accepted as a query param `auth=` on the WebSocket for
  browsers that drop cookies on WebSockets.

## HTTP API (under `/PartyElephant`)
- **Auth:**
  - `POST /api/online/auth/signin {account, password}` → `{ok, employeeId, name}` plus the cookie `pe_auth` (HttpOnly, Secure when https, SameSite=Lax,
    60 days, path `/PartyElephant`);
  - `GET /api/online/auth/me`;
  - `POST /api/online/auth/signout`.
  - Every non-GET request needs the header `X-PE: 1`.
- **Profile:** `GET` / `PUT /api/online/me/prefs` with `{avatar, car, paint, talent, lang, gfx, voiceMute}`, and `GET /api/online/me/history`.
- **Config:** `GET /api/online/config` → `{tmcAuth, minigames, voice:true}`.
- **Speech:** `GET /api/online/speech/{clipId}.ogg` (Opus in Ogg; a cached clip). `GET /api/online/tv/state` is for TV-view bootstrap.
- **Host (party laptop), header `X-PE-Host-Key`:**
  - `GET /api/online/host/players?ids=` gets profiles and history;
  - `POST /api/online/host/results` uploads a party game's rounds;
  - `POST /api/online/host/auth/verify {account, password}` → `{ok, employeeId, name}` lets the laptop's phones sign in.
- **Admin (TMC cookie and employeeId in `Admins`, default `["902216"]`):**
  - `GET /api/online/admin/state`;
  - `GET` / `PUT /api/online/admin/settings` with `{minPlayers, practiceCapSeconds, podiumSeconds, minigames, rallyLaps, writerEnabled, voiceEnabled, banterQuietSeconds, banterGapSeconds, lobbyChatGapSeconds}` (the last three: the hosts' banter caps, 0 = off);
  - `POST /api/online/admin/skip`, `/reset`, `/ban {employeeId, on}`;
  - `GET /api/online/admin/players?q=` and `/admin/players/{id}`;
  - `GET /api/online/admin/export.csv`;
  - `GET /api/online/admin/health`.
- The admin UI is served at `/PartyElephant/admin/`.

## WebSocket `/PartyElephant/online/ws`
- Players speak the same phone protocol as today (`docs/PROTOCOL.md`: hello, state, input, view, fb, settings, gfxAdjust ...) plus:
  - **server → phone:** `{t:'say', seat:'pbp'|'col', clip:'<clipId>', text, ms, lang, name}`, for host voice and captions (`name`: the speaking host's display name, its voice's label in `game/data/voices.json` in the line's language, shown on the TV view's caption chip);
  - **phone → server:** `{t:'watch', on:bool}`, to become or stop being a spectator.
- The TV-view client connects with `?role=tv` and gets `{t:'tv', ...}` frames:
  - the session view;
  - the minigame's spectator view (the same view payloads as phones get, but for all karts or players, with a broadcast camera hint);
  - standings;
  - `say`.

## Phone and TV-view modes (`web/play`)
- **Online mode:** no `room` param and `/api/online/config` reachable.
- **TV view:** desktop (no touch or a non-mobile user agent), or `?tv=1`, or the phone's "Watch the TV view" switch.
- **Graphics:** the TV view has its own graphics settings (Basic, Low, Standard, High, plus desktop-only Ultra) stored under `pe.tvgfx`; they never pause the game.
- **Glide, Trapdoor and Bumper on phones:** landscape game views with the overlay controls from the landscape-controller component
  (`web/play/js/controlleroverlay.js`, being built now for laptop mode).

## Rules for every helper
- Branch from current `origin/main`. Commit in stages with messages ending `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Never push; the
  coordinator merges.
- Never print or commit secrets. Keys go in ProgramData `secrets.json` or the credentials inventory (`D:\source\credentials\README.md` on room b) only.
- The party build must not change behaviour: everything online is behind online mode or options that default off. The laptop's TMC mode is the setting
  `GameSettings.RequireTmcAuth` (default false). After any `web/play` JS or CSS change, run `node web/play/_tools/stamp.mjs`.
- The laptop is overloaded: run tests with `.local/aiml/test_remote.ps1`, Godot with `godot_remote.ps1` and Blender with `blender_remote.ps1`.
