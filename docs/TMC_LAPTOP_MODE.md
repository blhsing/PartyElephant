# TMC mode on the party laptop

Items 5 and 6 of `docs/ONLINE_SERVICE_PLAN.md`, for the laptop's host app (TV Godot app, LAN server, phone page). The names and the host
API come from `docs/ONLINE_CONTRACT.md`.

## The setting
- **`GameSettings.RequireTmcAuth`** (bool, default **false**): phones joining this laptop sign in with their TMC account, play under their AD
  name, get their online profile preset, and their round results are uploaded.
- **Off means today's party, unchanged:**
  - a phone's `hello` is handled exactly as before, and the `welcome` has no new fields;
  - nothing is sent to the online service, and no results are queued;
  - `playerhistory.json` keeps its old shape;
  - the server tests check all of this (`ServerTmcTests.Off_*`).
- **Where to change it:**
  - **TV:** Settings, Display & sound, "TMC sign-in" ("Require sign-in"). The host can switch it at any time, including mid-party.
  - **Switching off mid-party:** every phone still at the sign-in form joins at once with a typed name; its waiting `hello` is replayed.
  - **When phones cannot sign in:** the TV offers the switch itself (see "When the service cannot be reached").
- **Kept on this machine:** like the language and the hotspot, the setting belongs to the machine, so a resumed autosave never changes it
  (`WithMachinePreferencesFrom`).
- **Reset to defaults** turns it off.
- **`GameSettings.OnlineServiceUrl`** (null = `https://test-officialwebsite.azurewebsites.net/PartyElephant/`): the base address of the host
  API. It is settings.json only (no UI), for the intranet address `http://aiservices/PartyElephant/` if ever needed.

## Seeding (one install only)
TMC sign-in is turned on **once**, at the first start after a marker is placed on the machine. It is never hard-coded for every install.
- **Markers:** either one works.
  - The environment variable `PARTYELEPHANT_SEED_TMC_AUTH=1` (or `true`), for the user that runs the game.
  - An empty file `seed-tmc-auth` in the data folder, `%LOCALAPPDATA%\PartyElephant\seed-tmc-auth`. Create it as the user who runs the game (a sandboxed tool may see a
    virtualized `%LOCALAPPDATA%`).
- **What it does:** at start, the server sees a marker and `TmcAuthSeeded` false. It then writes `RequireTmcAuth = true` and
  `TmcAuthSeeded = true` into settings.json (`SettingsSeeds`; the log says "TMC sign-in turned on by this install's first-run marker").
- **Afterwards:** the marker can stay. Because `TmcAuthSeeded` is set, switching TMC sign-in off in Settings stays off across restarts.
- **For the user's laptop:**

  ```powershell
  New-Item -ItemType File -Force "$env:LOCALAPPDATA\PartyElephant\seed-tmc-auth"
  ```

  Run it before the party build's first start, then enter the host key once in Settings (below).

## The host key
- **Header:** `X-PE-Host-Key` is the secret `Host:Key` from the online service's `secrets.json`.
- **Entering it:** Settings, Display & sound, "Online host key", then Save. It is never shown again. "Test" asks the service a harmless
  `players?ids=0`.
- **Storage:** the server encrypts it with DPAPI (current Windows user) in `onlinehostkey.dat` in the data folder. It never goes to a display
  or a phone.
- **Override:** the environment variable `PARTYELEPHANT_ONLINE_HOST_KEY`, for a test machine. Never commit the key.

## Joining in TMC mode (phone protocol, `docs/PROTOCOL.md` §2)
1. **The phone's `hello`** may carry `auth`, the laptop's sign-in token (kept in `localStorage` as `prefs.tmcAuth`).
   - **A valid token:** the player is `playerKey = "tmc:" + employeeId`.
   - **A registered player of this game:** a phone whose own key already belongs to one is let in as before. Nobody who joined before the
     switch is locked out.
   - **Anyone else:** gets `{t:'tmcNeeded', expired?}` and no `welcome`; the phone shows the sign-in screen.
2. **Sign-in:** the phone sends `{t:'tmcSignin', account, password}` (employee ID or e-mail).
   - **The check:** the server calls `POST api/online/host/auth/verify {account, password}`. The password is never logged or kept.
   - **Throttling:** 5 tries a minute per phone, 6 per 5 minutes per account.
   - **The answer:** `{t:'tmcSignin', ok:true, token, name}`, or `{ok:false, error}` with `error` one of `badLogin`, `unreachable`,
     `notConfigured` (no host key), `hostKey` (key refused), `throttled`, `invalid`, `busy`, `off`.
   - **The token:** HMAC-SHA256 with a per-install secret (`tmctoken.key`, made on first use), valid 60 days. The phone saves it and says
     `hello` again.
3. **The player:**
   - **Name:** the AD `displayName`, fitted to the name width budget (`TmcNames.Fit`). A mixed name keeps its Chinese part; else
     "Given F.", the given name, or the name cut short. A clash gets the last digits of the employee ID.
   - **No typing:** the name is never typed; `setName` from a TMC player is ignored. The `welcome` says `tmc: true`, and the join screen
     shows the name with a lock instead of the name box (no "That's me").
   - **Reconnects:** the phone's own key is added to the player's keys, so a reconnect still finds them if TMC sign-in is switched off later.
4. **Profile sync (`GET api/online/host/players?ids=<employeeId>`):** fetched right after a successful sign-in, or at `hello` when there is
   no fresh copy.
   - **Avatar:** taken if the player has none yet and nobody holds it; then they join at once, else they pick one.
   - **Kart:** the paint, talent and car are preset as the player's "last pick" (`Session.PresetKart`); choices made in this party win.
   - **History:** the round history is counted into an `OnlineRecord` and kept in `PlayerHistoryBook` by employee ID (saved in
     `playerhistory.json` under `online`). The TV gets the event `onlineHistory`, and the hosts ask for the roster's records again.
5. **The hosts:** the display command `playerHistory` attaches the online record to a TMC player's `PlayerRecord` (`online`).
   - **What the writer gets:** `FactsSheet` passes it as `online_record` / `線上紀錄`: rounds played (and online), round wins, top-three
     finishes, the most played and the best minigame, and when they last played.
   - **Evidence:** it counts for win and podium claims.
   - **"First time playing":** said only when there is neither a local nor an online record.

## When the service cannot be reached
- **On the phone:** a clear message under the form. Service errors say to ask the host to turn TMC sign-in off. A sign-in with no answer
  in 20 s reads as unreachable.
- **On the TV:** the event `tmcProblem {kind: unreachable | hostKey | notConfigured}`, at most once a minute per kind.
  - **What the host sees:** an error toast, plus a dialog: "Turn TMC sign-in off?"
  - **Repeats:** asked at most once per kind every 10 minutes.
  - **"Turn TMC sign-in off":** sets `RequireTmcAuth = false`, and the waiting phones join at once.
- **What keeps working:** profiles and uploads never block anything. A failed profile fetch only means no presets; uploads wait on disk.

## Results upload (`POST api/online/host/results`)
- **When:** at each round's end (`roundResults`), if the round had at least one TMC player and is not a demo.
- **What:** the server writes one JSON file per round to `online-outbox\` in the data folder. It never writes from the game loop.

  ```json
  {"source":"party","gameId":"20261218-170512","rounds":[{"key":"20261218-170512-r3","round":3,"game":"rally",
    "at":"2026-12-18T17:31:02+08:00","field":12,"players":[{"employeeId":"100200","name":"王小明","place":2,"points":8}]}]}
  ```

  - **`field`:** everyone placed in the round, bots included.
  - **`players`:** only TMC players.
  - **`key`:** the same for a re-recorded round, so the service can dedupe; a 409 counts as done.
- **Sending:** a background worker sends the files oldest first.
  - **Success:** 2xx or 409 deletes the file.
  - **Retry:** a network error, a timeout, 401, 403, 408, 429 or 5xx is retried after 5 s, doubling up to 5 minutes.
  - **Refused:** any other 4xx moves the file to `online-outbox\rejected\`.
  - **After a restart:** the worker resumes with whatever is left (it only starts when something is queued).
- **The TV:** Settings shows how many results wait.

## Expected host API shapes
The contract names the endpoints only. These are the shapes the laptop sends and reads; the parser is tolerant.
- **`POST /api/online/host/auth/verify`**
  - **Request:** `{account, password}`.
  - **Answer:** 200 `{ok:true, employeeId, name}`.
  - **Wrong password:** `{ok:false}`, or 401/403 with a JSON `{ok:false}` body.
  - **Wrong host key:** 401/403 without that body.
  - **Too many tries:** 429.
- **`GET /api/online/host/players?ids=a,b`**
  - **Answer:** `{players:[{employeeId, name, prefs:{avatar, car, paint, talent, lang, ...}, history:[{game, place, points, field, at, source}]}]}`.
  - **Also accepted:** a bare array, `history:{rounds:[...]}`, `id` / `displayName` / `minigame` / `rank` / `players` / `date` aliases, and
    numbers as strings.
- **`POST /api/online/host/results`**: the body above. Answer 2xx, or 409 when the round is already there.

## Files
- **Core:**
  - `Settings/GameSettings.cs`, `Settings/SettingsSeeds.cs`, `Players/TmcNames.cs`;
  - `Broadcast/PlayerHistory.cs` (`OnlineRecord`, `OnlineRound`, the book's online part), `Broadcast/FactsSheet.cs`;
  - `Session/Session.Pick.cs` (`PresetKart`).
- **Server:**
  - `Game/GameHost.Tmc.cs`;
  - `Online/OnlineHostApi.cs` (interface, JSON, HTTPS client), `Online/HostKeyStore.cs`, `Online/TmcTokens.cs`, `Online/OnlineOutbox.cs`;
  - hooks in `GameHost.cs`, `GameHost.Phone.cs` and `GameHost.Display.cs`;
  - display commands `onlineStatus`, `onlineKey {key}` and `onlineTest`.
- **TV:**
  - `Screens/SettingsPanel.cs` (the TMC sign-in section);
  - `Screens/AnnouncerScreen.cs` (`tmcProblem`);
  - `Broadcast/BroadcastController*.cs` (`onlineHistory`);
  - strings in `game/i18n`.
- **Phone:**
  - `js/tmcsignin.js`: the shared form. The online page (`js/online/`) can use it with its own `submit`, which posts to
    `api/online/auth/signin`.
  - `js/screens-join.js` (`tmcScreen`, the TMC join card), `js/app.js` (messages, `auth` in `hello`), `css/app.css`, `i18n`.
- **Tests:**
  - `tests/PartyElephant.Tests/ServerTmcTests.cs`, with a fake online API: off is unchanged; sign-in success and failure; throttling; the
    fallback; profile presets; the upload, its retry and the disk queue; the facts sheet; the parsers.
  - `web/test/tmcsignin-test.mjs`.
