# Party Elephant — architecture

[繁體中文](ARCHITECTURE.md) · **English**

This document explains how Party Elephant is put together, for developers who want to read, run or change the
code. It complements the user-facing [README](README.en.md). The binding interface contract between modules
(public APIs, file ownership, conventions) is the **engineering contract** in
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md); message formats are in [docs/PROTOCOL.md](docs/PROTOCOL.md), the
Windows network details in [docs/NETWORK.md](docs/NETWORK.md), and the feature design (the source of truth for
behaviour) in [docs/PLAN.md](docs/PLAN.md).

Contents: [1. The big picture](#1-the-big-picture) · [2. Deployment](#2-processes-and-deployment) ·
[3. A phone joins](#3-a-phone-joins) · [4. Game flow](#4-game-flow-state-machine) ·
[5. Minigame pipeline](#5-minigame-pipeline) · [6. White elephant](#6-white-elephant-turn-flow) ·
[7. Gift photos](#7-gift-photo-pipeline) · [8. Modules](#8-modules-and-ownership) ·
[9. Persistence](#9-persistence-and-data-layout) · [10. Network module](#10-network-module) ·
[11. Security and privacy](#11-security-and-privacy) · [12. Testing and tools](#12-testing-and-dev-tools)

## 1. The big picture

- **One authority.** `PartyElephant.Server` (ASP.NET Core, .NET 10) runs on the host laptop and owns the whole
  game: session, rules, scoring, the 60 Hz minigame simulations, bots, persistence, gift photos and all phone
  connections. Nothing else decides an outcome.
- **The TV is a display.** The Godot 4.7.2 .NET game (`game/`) starts the server as a child process, renders what
  the server streams over a local WebSocket and sends the host's commands back. It never computes results.
- **Phones are browsers.** The controller page (`web/play`, vanilla ES modules, no build step) is served over
  HTTPS from a small Azure app, because motion sensors and the camera need a trusted HTTPS origin. Game traffic
  goes **directly** from the phone to the laptop over a WebRTC data channel on the laptop's Wi-Fi hotspot; the Azure
  app only introduces the two, and relays when the direct channel cannot open.
- **Rules are plain C#.** `PartyElephant.Core` has no engine or web dependency, so the whole game (36 bots, four
  minigames, white elephant) runs headless in xUnit tests.

## 2. Processes and deployment

```mermaid
flowchart LR
    subgraph Laptop["Host laptop (Windows 11)"]
        direction TB
        Godot["Godot game<br/>PartyElephant.exe<br/>(TV display + host input)"]
        Server["PartyElephant.Server<br/>authoritative game, 60 Hz loop"]
        Portal["Captive portal<br/>0.0.0.0:80, hotspot only"]
        Net["PartyElephant.Net<br/>hotspot, upstream, setup"]
        Model["IS-Net model<br/>ONNX Runtime, DirectML/CPU"]
        Data[("%LOCALAPPDATA%/PartyElephant<br/>settings, saves, history, photos")]
        Godot -- "child process (Job Object)<br/>ws://127.0.0.1:47800/display" --> Server
        Server --- Portal
        Server --- Net
        Server --- Model
        Server --- Data
    end
    TV["TV<br/>(HDMI, fullscreen)"]
    Godot ==> TV
    Hotspot(("Windows Mobile Hotspot<br/>192.168.137.0/24<br/>ICS + hosts.ics"))
    Net -. controls .-> Hotspot
    Phones["Phones (up to 36)<br/>browser or sign-in popup"]
    Phones -- "Wi-Fi" --> Hotspot
    Hotspot -- "captive probe (HTTP)" --> Portal
    Phones == "WebRTC data channel<br/>UDP 47810-47909 (direct)" ==> Server
    subgraph Azure["Azure App Service /PartyElephant"]
        Cloud["PartyElephant.Cloud<br/>page + signaling + relay<br/>(stateless, in memory)"]
    end
    Upstream["Internet source<br/>A: laptop Wi-Fi / Ethernet<br/>B: a player's phone (hotspot / USB)"]
    Hotspot -- "ICS shares" --> Upstream
    Provider["Provider phone (B)<br/>on mobile data, laptop is<br/>a client of its hotspot / tether"]
    Provider -. "WebRTC direct over its own<br/>hotspot / USB link (relay as fallback)" .-> Server
    Provider --- Upstream
    Upstream --- Internet((Internet))
    Internet --- Cloud
    Phones -- "HTTPS page, wss /api/play<br/>(signaling, relay fallback)" --> Cloud
    Server -- "wss /api/host?room=CODE" --> Cloud
```

| Process | Code | Role |
|---|---|---|
| Godot game | `game/` (C#, `PartyElephant.Game`) | TV rendering, host menu (mouse/keyboard), audio (music paused while unfocused), PrtSc / Copy screen capturing the game without menus or toasts, focus pause, exact-size window icons; starts and stops the server |
| Server | `src/PartyElephant.Server` (+ `Core`, `Net`) | the game itself; display socket on `127.0.0.1:47800`; captive portal on `:80` (hotspot subnet only); WebRTC on UDP 47810–47909 (local subnets) |
| Azure app | `src/PartyElephant.Cloud` | serves `web/play` at `https://test-officialwebsite.azurewebsites.net/PartyElephant/`, WebRTC signaling, relay; stores nothing |
| Phone page | `web/play` | join, avatar picker, the four controllers, white elephant, camera upload; `js/net/connection.js` hides the transport |

**Start and stop.** The game finds the server (`--server=` / `PE_SERVER_EXE`, else `<game dir>\server\`, else
`dotnet run` in a checkout), starts it inside a Windows Job Object with `KILL_ON_JOB_CLOSE` (it dies with the game,
also on a crash) and attaches to an already running one if `/health` answers. On quit the game closes its socket,
sends Ctrl+C to the server's console (ASP.NET Core shuts down cleanly and the network module restores the user's
own hotspot settings), waits up to 12 s and kills it only if it is still running.

**One game and one server per computer.** Two copies would fight over the hotspot, port 80 and the display port.
The game holds a named mutex in the `Global\` namespace (`SingleInstance`), so the check covers every Windows
session, including a Remote Desktop login. A second launch in the same session brings the running game's window to
the front and exits; from another session it says the game is already running. A non-dev server holds
`Global\PartyElephant.Server` and a second one exits with code 4, which the game explains. Dev/test servers
(`--dev`) are exempt: they use their own data folders and ports and never touch the hotspot.

**Why Azure at all?** A page served by the laptop could not be HTTPS with a trusted certificate, and mobile
browsers only expose motion sensors and the camera to secure origins. An HTTPS page, in turn, may not open a plain
`ws://` connection to a LAN address. So the page lives on Azure and reaches the laptop over WebRTC (allowed from
HTTPS pages), with the Azure relay as fallback. As a consequence **the laptop needs internet during play** (see §10).

## 3. A phone joins

```mermaid
sequenceDiagram
    autonumber
    participant P as Phone (OS + browser)
    participant H as Hotspot / ICS DNS<br/>(hosts.ics)
    participant C as Captive portal :80<br/>(laptop)
    participant A as Azure app<br/>/PartyElephant
    participant S as Laptop server<br/>(GameHost)
    Note over S,A: At startup the server opens wss /api/host?room=CODE<br/>(header X-PE-Room-Secret), Azure answers ready
    P->>H: join Wi-Fi "PartyElephant" (WPA2)
    P->>H: DNS: captive.apple.com / connectivitycheck.gstatic.com / …
    H-->>P: 192.168.137.1 (probe hosts hijacked by hosts.ics)
    P->>C: GET probe URL
    C-->>P: 302 → https://…/PartyElephant/?room=CODE
    Note over P: OS opens its sign-in popup on the game page<br/>(or the player types the address + room code)
    P->>A: GET page (HTTPS, through ICS to the internet)
    P->>A: wss /api/play?room=CODE
    A-->>P: ready {peer, ice: STUN list}
    A->>S: open {peer, ip, ua}
    par relay path (immediately)
        P->>A: link on + msg {hello: playerKey, name?, avatarId?, lang, client}
        A->>S: msg {peer, m: hello}
        S-->>A: msg welcome + state
        A-->>P: welcome + state
    and direct path (preferred)
        P->>A: sig offer (two data channels: "msg" reliable, "in" unreliable)
        A->>S: sig offer
        S-->>A: sig answer + ICE candidates (hotspot first, then upstream link, then others)
        A-->>P: sig answer + candidates
        P->>S: DTLS/SCTP data channel over the hotspot (UDP 47810-47909)
        P->>S: hello (on the data channel)
        S-->>P: bye{replaced} to the relay path, welcome + state on the direct path
        P->>A: link off (Azure socket stays open for later signaling)
    end
    S->>C: MarkJoined(phone IP) for direct connections from 192.168.137.0/24
    P->>C: next probe
    C-->>P: exact "online" answer (204 / Success)<br/>popup shows Done, no "no internet" warning
```

- **Identity.** The phone creates a private 128-bit `playerKey` (base64url) and keeps it in `localStorage` with
  the name, avatar, language and audio/vibration preferences. Every `hello` carries it, so a phone that reconnects,
  switches relay ⇄ direct or comes back tomorrow is recognised. The key never appears in any view, history or other
  phone. Public identity is a small per-session `playerId` and a stable seat `slot` (0–35) that drives colours,
  markers and split-screen cells.
- **Sign-in popup.** The captive popup is a restricted mini-browser with its own storage; on iPhone it may lack
  motion permission or the camera. The page detects it (`client: "portal"`) and offers an "Open controller" step
  that hands the player to the real browser, carrying the key in the URL fragment (`#k=…`, never sent to a server).
  If the browser has no key, "That's me" (`claim`) matches the player by name and avatar.
- **Switching paths.** `connection.js` sends `hello` first on every new path; the server lets the newest path
  take the player over and ignores the old path's later disconnect, so a relay → direct switch never pauses the
  game. Without `RTCPeerConnection` (some popups) the phone stays on the relay. Direct-path keepalive is 3 s; no
  answer for 8 s falls back to the relay. Direct is retried **forever** (3 s, 6 s, 12 s, 24 s, then every 30 s),
  and at once on a network change (`online`, Android's Network Information `change`, or a new Azure socket). No
  rule says "not on the game Wi-Fi, so relay only". The internet-provider phone depends on this (§10).
- **Laptop candidates** (`CandidatePolicy`, `Transport/LocalInterfaces.cs`): host candidates on every interface that is
  up, ordered game hotspot (`192.168.137.0/24`) first, then the upstream link (an interface with a default gateway,
  or the provider phone's network), then the rest, plus STUN candidates. Loopback, link-local, `198.18.0.0/15` and
  tunnel/virtual adapters (Hyper-V, WSL, Docker, VPNs …) are dropped. Adapters are judged by name and type, not by
  subnet, because an iPhone hotspot's range overlaps Hyper-V's. SIPSorcery caches local addresses for the whole
  process; the server clears that cache on every address change, so addresses gained after joining a phone's hotspot
  are offered.
- **Name length.** Names must fit a width budget of 8.0 units (`NameRules.Width`: Chinese / full-width / emoji 2.5,
  narrow letters 0.5–0.7, most letters 0.95, capitals 1.15, `m w M W` 1.4). That allows 3 Chinese characters, or
  about 8 letters ("Samantha" fits, "Alexander" does not). A wider name is rejected with `nameTooLong`. `welcome`
  sends the table, so the phone shows the room left as you type. Names also shrink to fit their box on the TV and
  the phone.
- **Relay cost.** On the relay a phone's inputs are limited to 30/s and take an internet round trip (measured ≈ 150 ms
  vs ≈ 15 ms direct on this laptop).

## 4. Game flow (state machine)

All phases live in `Session` (`src/PartyElephant.Core/Session/*.cs`) and advance only in its fixed 60 Hz `Tick()`.

```mermaid
stateDiagram-v2
    direction LR
    [*] --> Lobby
    Lobby --> Practice: start (≥ 1 player)<br/>order shuffled
    Practice --> Countdown: everyone Ready<br/>or host forceStart
    Countdown --> Playing: 3 s
    Playing --> RoundResults: simulation finished<br/>(points = players beaten)
    RoundResults --> Practice: next round<br/>(4 s finale + 10 s board, or host "next")
    RoundResults --> Podium: last round<br/>or time limit reached
    Practice --> Podium: time limit, abort mode
    Countdown --> Podium: time limit, abort mode
    Playing --> Podium: time limit, abort mode<br/>(round not scored)
    Podium --> WhiteElephant: host "next"<br/>white elephant on, ≥ 2 humans
    Podium --> Finished: host "next"<br/>otherwise
    WhiteElephant --> Finished: every participant has a gift
    Finished --> Lobby: newGame (players kept)
    Finished --> [*]
    note right of Practice
        Each round builds a no-score practice sandbox of the
        minigame first; the real run starts fresh at Countdown.
        Demo mode (all players are bots) skips practice and
        loops back to a new game 8 s after the podium.
    end note
```

**Pause is orthogonal to the phase.** `Session.PauseReasons()` is recomputed every tick from: the host's manual
pause, the game window losing focus (`hostUnfocused`, Alt-Tab), and, for players who are actually in the current
minigame (or in podium / white elephant), a dropped socket (`phoneDisconnected`) or a hidden page
(`phoneHidden`, from the phone's `vis` message). While any reason holds, the session is frozen; when the last one
clears, a **3-second resume countdown** runs before ticks continue while a minigame is being played;
practice, the start countdown, round results, podium and white elephant resume at once. The host's Resume waives phones that are still
away until their next drop. Players can be kicked only while paused. Quitting never pauses. While the game window is
unfocused, the TV also pauses its music and silences effects (`AudioService`), resuming on focus.

```mermaid
stateDiagram-v2
    direction LR
    Running --> Paused: manual pause / window unfocused /<br/>active phone dropped or hidden
    Paused --> Resuming: no reason left, minigame in play<br/>(or host Resume)
    Paused --> Running: other phases: at once
    Resuming --> Running: 3 s countdown
    Resuming --> Paused: a new reason appears
```

**Other rules worth knowing** (all in Core, with tests):
- Points for a round = number of participants with a strictly worse place (ties share a place). Ranking = total
  points ▸ sum of squared round points ▸ earlier join (`Scoring`).
- Minigame order: shuffled passes over the chosen minigames, never the same one twice in a row; kept in saves
  (`MinigameOrder`). Settings changes mid-game follow PLAN §3 (rounds never below the round in progress, etc.).
- Late joiners wait for the next minigame. Bots fill `totalPlayers` live in the lobby, stay once the game started,
  and never take part in the white elephant.
- A save or the autosave restored mid-minigame restarts that round from Practice (the simulation state itself is
  not saved).

## 5. Minigame pipeline

Each minigame is three pieces behind one contract: a deterministic simulation in Core (`IMinigame`), a Godot
view (`IMinigameView`), and a phone controller (one of four control schemes).

```mermaid
flowchart LR
    subgraph Phone["Phone (web/play)"]
        Ctl["Controller<br/>Stick · StickDash · Tilt (Tilt / Stick) · PanFlick<br/>sensors.js: calibrated tilt, flick"]
        Fb["Cues + haptics<br/>(vibrate / screen glow on iPhone)"]
    end
    subgraph Srv["Laptop server (game-loop thread, 60 Hz)"]
        Inp["latest PlayerInput per player<br/>(older seq ignored)"]
        Bots["BotInput(id, rng, skill)"]
        Sim["IMinigame.Tick(inputs)<br/>deterministic, seeded"]
        Snap["Snapshot() → frame<br/>compact per-player arrays + events"]
        PF["PhoneFeedback(id)<br/>state, progress, lives, hint, haptic,<br/>level + detail (Sizzle: cook per face)"]
    end
    subgraph TV["Godot game"]
        GC["GameClient<br/>FrameReceived (latest per frame)"]
        MH["MinigameHost<br/>one view per sim run"]
        View["MinigameView<br/>MgClock interpolation,<br/>events played once"]
    end
    Ctl -- "in {sx,sy,b,tx,ty,f,seq}<br/>≤ 60/s, unreliable channel" --> Inp
    Inp --> Sim
    Bots --> Sim
    Sim --> Snap
    Sim --> PF
    PF -- "fb ≤ 20/s on change;<br/>haptics one-shot, ≥ 66 ms apart" --> Fb
    Snap -- "frame ≈ 60 Hz<br/>ws://127.0.0.1:47800/display" --> GC
    GC --> MH --> View
```

- **Simulation** (`src/PartyElephant.Core/Minigames`): `Start(players, seed, practice)`, `Tick(inputs)` at a fixed
  1/60 s, `IsFinished`, `Results` (placements with ties), `Snapshot()`, `PhoneFeedback(id)`, `BotInput(id, rng,
  skill)`, `Eliminate(id)` for quitters. Shared plumbing in `Common/SimBase.cs` (seeded RNG, elimination batches →
  ties, event log, spatial hash). Practice mode never finishes and respawns players.
- **Server loop** (`GameHost.RunLoop`): a dedicated `game-loop` thread drains queued actions (phone and host
  messages are posted to it, so `Session` is single-threaded), runs as many fixed steps as the clock demands (at most
  6 per wake, no spiral after a stall), then publishes: the session view to displays (coalesced to 50 ms), state to
  phones (≤ 10/s), autosave (≤ 1/s and on every phase change, written off-thread), frames (≥ 15 ms apart) and
  phone feedback. When a round ends, its final frame (with the `end` and last elimination events) is sent before the
  results.
- **Rendering** (`game/src/Spine/MinigameHost.cs`, `game/src/Minigames/**`): frames reach a view only if minigame
  id and practice flag match. `MgClock` maps sim ticks to local time and draws about one frame interval behind the
  newest frame, interpolating between the two latest frames (teleports snap). Frame events are consumed exactly once
  (`FrameEventTracker`) and drive particles, sounds and avatar reactions. Split-screen Sizzle uses one
  `SubViewport` per player (1×1 … 6×6) sharing a single `World3D`.

| id | Name | Screen | Control scheme | Placing |
|---|---|---|---|---|
| `sizzle` | Sizzle Cube 滋滋骰子牛 | split, one first-person cell per player | `PanFlick` (motion; swipe fallback) | finishing order (the round runs until everyone has cooked all six faces, cap 180 s); unfinished at the cap: faces cooked, then the face on the pan |
| `glide` | Glide Academy 滑翔學園 | shared tunnel | `Tilt`: each phone picks Tilt or Stick (below) | survival time; same-instant knockouts tie |
| `trapdoor` | Trapdoor Twirl 陷阱轉轉樂 | shared arena, hinged double-door traps | `StickDash` (stick + a plain **shove**, 2 s cooldown) | the go you fell in (same go = tie); survivors of go 6 tie for first |
| `bumper` | Bumper Bash 碰碰大亂鬥 | shared shrinking rink (gone at 110 s) | `StickDash` (stick + **charge-up dash**: hold A, release) | reverse elimination order |

Glide Academy's controls are chosen on each phone (`prefs.glideCtl`, in the rules sheet or by a toggle during
practice):
- **Tilt**: steer by tilting.
- **Stick**: the on-screen joystick. This is also the automatic choice when motion sensors are missing or denied.

Both are converted on the phone into the same `tx`/`ty` input, so the server and the simulation don't know or
care which one a player uses.

Measured on the development laptop (Radeon 8060S, bots): 60 fps with vsync in all four games at 4, 12 and 36
players; the largest frames at 36 players are 2.4–6.6 KB.

Recent simulation features that the frames carry (details in [PROTOCOL](docs/PROTOCOL.md) "Minigame frames"):
- **Sizzle:** the cube is a rigid body (`SizzlePhysics`: a pan with depth, oily low friction, bounce, spin); frames
  carry the cube pose `q` / `p`, the pan pose `pa` (integers ×1000), oil agitation `oi`, the pan geometry `geo`, and
  `hit` / `land` impact events. `fp` / `ft` (finishing place and time; each TV cell shows DONE + place). The phone gets `fb.level` (cook
  of the face on the pan, which drives the phone's sizzle and crackle sound; the TV plays no sizzle) and `fb.detail`
  (cook of all six faces, for the phone's CSS 3D cube).
- **Bumper:** per-ball angular velocity `wx wy wz` and state 4 = airborne. Hollow-ball physics with contact friction
  decides whether a hit pops a ball up, and a bounded arcade lift curve decides how high (typical ≈ 0.5 m, full charge
  on a rival rolling in ≈ 2–3 m). Charge `c` while A is held, `pop`/`land` events, phone state `airborne`. The TV
  adds rim posts that topple one by one, splashes and ripples, floating knocked-out balls and snow landings, all
  view-side.
- **Trapdoor:** flap angle `fa` of the double doors (open in 0.25 s at the freeze, close over 0.7 s). A player on a
  tilted flap slides toward the seam (state 4), and a fast-closing flap flings them (state 5). Shove events
  `shove`/`shoved`.
- **Glide:** the pattern banners queue and obstacles fade after passing (TV only). Knock-outs are a view-side
  rigid-body flutter that turns see-through near the camera.
- **Reconnects:** a phone that (re)connects mid-round gets its current `fb` at once, not only on the next change.

## 6. White elephant turn flow

Rules live in `Session.WhiteElephant.cs`. Participants are the humans who did not quit (bots never take part), in
reverse ranking order; there is one gift per participant, and the exchange is skipped with fewer than two humans.

```mermaid
flowchart TD
    Start([White elephant starts<br/>queue = humans, worst-ranked first]) --> Next
    Next{"Queue empty?"} -- yes --> Done([Finished: who got what → history])
    Next -- no --> Elig{"Jump-in on (default 5 s)<br/>and someone ranked higher<br/>than the next player is still waiting?"}
    Elig -- no --> Turn
    Elig -- yes --> Window["Jump-in countdown<br/>TV ring · phones: 'I'll go next!'"]
    Window -- "first tap wins<br/>(jumper's later turn is used up;<br/>skipped player stays next)" --> TurnJ["Jumper's turn"]
    Window -- "countdown ends<br/>(or host skips it)" --> Turn["Next player's turn"]
    TurnJ --> Choose
    Turn --> Choose{"Unwrap or steal?"}
    Choose -- unwrap --> Photo["Awaiting photo:<br/>any phone takes it"]
    Photo -- "photo arrives →<br/>new gift, owner = current player" --> Next
    Choose -- "steal a stealable gift" --> Steal["Gift moves to the thief<br/>stealCount++, victim's timesRobbed++"]
    Steal -- "victim takes the next turn<br/>(no jump-in window, no immediate steal-back<br/>of the gift just taken from them)" --> Choose
```

- **Stealable** = held by someone else, not the gift just taken from the current player in this chain, and not
  locked. **Steal limit** (default 2): `perOwner` locks the gift of a player who has been robbed that many times
  ("they keep whatever they hold now"); `perGift` locks a gift stolen that many times. The limit can change during
  the exchange; lowering it below a gift's count just locks it.
- **Jump-in**: eligible are players still waiting, without a gift, not quit and ranked higher than the next player.
  The server takes the first `we{act:"jump"}` it receives; others get `weJump{ok:false, reason:"taken"}`. Paused
  time does not count; a save restored mid-window restarts it.
- **Host tools**: skip the countdown, cancel a turn (back to choosing while waiting for a photo; otherwise move the
  player to the end of the queue), retake any gift's photo (the next photo from any phone replaces it), toggle
  auto-crop per gift. A player who quits leaves the queue; if they were up, the turn moves on.

## 7. Gift photo pipeline

```mermaid
flowchart LR
    Cam["Phone camera sheet<br/>getUserMedia or &lt;input capture&gt;"] --> Down["downscale ≤ 1600 px<br/>JPEG q 0.8"]
    Down -- "photo chunks ≤ 48 KB base64<br/>(any phone, ≤ 12 MB)" --> Asm["GameHost: assemble,<br/>validate, photoAck"]
    Asm --> Acc{"Session.AcceptPhoto"}
    Acc -- "retake pending" --> Ver["same gift,<br/>photoVersion++"]
    Acc -- "awaiting unwrap" --> New["new gift<br/>&lt;gameId&gt;-&lt;n&gt;"]
    Ver --> Store
    New --> Store["PhotoStore (SkiaSharp)<br/>photos/id.jpg ≤ 1600 px<br/>photos/id.thumb.jpg ≤ 320 px<br/>EXIF orientation applied"]
    Store --> Q["GiftCropper queue<br/>(own thread, below normal)"]
    Q --> Model["IS-Net general-use<br/>1024×1024 saliency mask<br/>DirectML GPU, CPU fallback"]
    Model --> Math["CropMath: largest blob, confidence ≥ 0.75,<br/>7 % margin, snap to 1:1 / 4:3 / 3:2 / 16:9 …;<br/>no crop if unsure or > 85 % of the image"]
    Math -- crop --> CStore["photos/id.crop.jpg<br/>+ .crop.thumb.jpg"]
    Math -- "no crop" --> Keep["original stays"]
    CStore --> Set["Session.SetAutoCrop<br/>(ignored if the photo changed meanwhile)<br/>cropped = true, photoVersion++"]
    Set --> Views["TV gallery / reveal card<br/>phone gallery + zoom<br/>finished screen, history"]
    Keep --> Views
    Host["Host: Show original / Use auto-crop"] -. giftCrop .-> Set
```

- The original is always kept. Views ask for `?size=thumb|full` and optionally `&crop=1|0`; `&v=photoVersion`
  defeats caches after a retake or a crop toggle. The TV fetches from `http://127.0.0.1:47800/photos/…`; phones get
  photos as `photo` chunks over their own connection.
- The model (`models/isnet-general-use.onnx`, 179 MB, Apache-2.0, SHA-256 pinned) is not in git; `tools\fetch-models.ps1`
  downloads and verifies it, and the installer ships it. Without it, photos simply stay uncropped and the TV shows
  one notice. Measured ≈ 0.19 s per 1600×1200 photo on DirectML, ≈ 0.42 s on CPU.
- A crop that finishes after the game ended is written into that game's history record.

## 8. Modules and ownership

```mermaid
flowchart TB
    subgraph Core["src/PartyElephant.Core (net10.0, no dependencies)"]
        Contracts["Contracts<br/>IMinigame, PlayerInput, MinigameInfo, Placement"]
        Session["Session (partial)<br/>Flow · Players · Bots · Settings · WhiteElephant · Views"]
        Sims["Minigames<br/>SizzleCube · GlideAcademy (+GlideMotion) · TrapdoorTwirl · BumperBash"]
        Model2["SessionState (save graph), GameSettings,<br/>Scoring, MinigameOrder, NameRules, CoreJson, Views DTOs"]
    end
    subgraph Server["src/PartyElephant.Server (net10.0-windows)"]
        GameHost["Game/GameHost<br/>loop, phone + display protocol, haptics, photos"]
        Display["Display/<br/>/display ws, /photos, /health"]
        Transport["Transport/<br/>WebRTC (SIPSorcery), relay, CloudHostLink"]
        PortalM["Portal/<br/>captive portal :80, NetworkServerModule"]
        Persist["Persistence/<br/>DataStore, PhotoStore"]
        Photos["Photos/<br/>SaliencyModel, CropMath, GiftCropper"]
        DevLink["DevLink/<br/>dev phone socket :47801, web/play"]
    end
    subgraph NetP["src/PartyElephant.Net (net10.0-windows)"]
        Hot["Hotspot/ (WinRT tethering)"]
        Up["Upstream/ (Native Wifi, adapters, internet probe)"]
        Setup["Setup/ (elevated: hosts.ics, firewall, WifiMaxPeers)"]
    end
    CloudP["src/PartyElephant.Cloud<br/>Azure app: rooms, signaling, relay"]
    subgraph Game["game/ (Godot 4.7.2 .NET)"]
        Spine["src/Spine + src/Net<br/>App, ServerProcess, GameClient, ScreenRouter,<br/>MinigameHost, I18n, AudioService, Autoplay"]
        Screens["src/Screens + src/Ui<br/>lobby, practice, results, podium,<br/>white elephant, host menu, UI kit"]
        Views["src/Minigames<br/>four 3D views + shared Mg kit"]
        Chars["src/Characters<br/>AvatarActor, AvatarPortrait (72 avatars)"]
    end
    Web["web/play<br/>phone page; js/net/connection.js"]
    Tests["tests/PartyElephant.Tests<br/>xUnit"]
    Core --> Server
    Core --> Game
    NetP --> Server
    Server <-. "PROTOCOL §3" .-> Game
    Web <-. "PROTOCOL §2, §5" .-> Server
    Web <-. "§5" .-> CloudP
    Server <-. "§4" .-> CloudP
    Core --> Tests
    Server --> Tests
```

The Godot game references `PartyElephant.Core` only for the shared DTOs (session view, frames); it never runs
rules. Each module is owned by one engineer and its public surface is fixed in the
[engineering contract](docs/ARCHITECTURE.md) §2–§6; progress notes per module are in [docs/progress/](docs/progress/).

Other folders: `installer/` (Inno Setup script, languages, wizard art), `tools/` (`build.ps1`, `fetch-models.ps1`,
`godot/*.ps1`, `audio/` music and sound pipeline), `assets-src/` (Blender and Pillow generators for characters,
UI props, logo), `deploy/` (Azure deployment and the transport test harness), `data/avatars.json` (avatar catalogue).

## 9. Persistence and data layout

Everything a game produces stays on the laptop. Writes are atomic (temp file + rename).

```
%LOCALAPPDATA%\PartyElephant\
├─ settings.json            every host setting (GameSettings), written on every change
├─ autosave.json            the whole session (SessionState), ≤ 1/s and on every phase change
├─ saves\<name>.json        named saves (save / load / delete from the host menu)
├─ history\<gameId>.json    finished games: ranking, per-round points, settings changes, gifts, exchange log
├─ photos\<giftId>.jpg      original (≤ 1600 px)   + .thumb.jpg (≤ 320 px)
│        <giftId>.crop.jpg  auto-crop              + .crop.thumb.jpg
├─ transport.json           per-laptop room secret for the Azure host socket
├─ hotspot-restore.json     the user's own hotspot settings while the game runs (deleted on clean stop)
└─ logs\                    game_*.log (20 kept), server-yyyyMMdd.log, network-setup.log
%APPDATA%\PartyElephant\logs\engine.log      Godot engine log
%ProgramData%\PartyElephant\network-setup.json   what the one-time elevated setup changed (for exact undo)
Phone: localStorage on the Azure origin — playerKey, name, avatar, language, audio, vibration
       (the sign-in popup and the browser each have their own storage)
```

- `gameId` looks like `20261224-201500-ab12`; a gift id is `<gameId>-<n>` and doubles as the photo file name.
- Autosave restores only a started, unfinished game; a lobby autosave is not restored (phones simply rejoin).
- Demo games are never written to history.
- The uninstaller asks whether to delete this folder (default: keep).

## 10. Network module

`PartyElephant.Net` makes a Windows laptop into the party's access point. Details, probe tables and the verification
log: [docs/NETWORK.md](docs/NETWORK.md).

```mermaid
flowchart TB
    subgraph Once["Once, elevated (installer / repair)"]
        S1["hosts.ics block:<br/>phone probe hosts → 192.168.137.1<br/>(not Windows / Firefox names)"]
        S2["firewall, server exe only:<br/>TCP 80 from the hotspot subnet<br/>UDP 47810-47909 from LocalSubnet"]
        S3["WifiMaxPeers = 36<br/>(previous value recorded)"]
        S4["record setup version 2<br/>(older ⇒ setupOutdated, repair upgrades)"]
    end
    subgraph Run["Every run, not elevated"]
        B["back up the user's hotspot settings"] --> St["start Mobile Hotspot<br/>(name + password from settings)"]
        St --> Mon["monitor every 3 s:<br/>restart if it stops (backoff ≤ 60 s)"]
        St --> Chk["internet check every 20 s<br/>bound to the upstream adapter"]
        Stop["stop / quit"] --> R["restore the user's settings"]
    end
    subgraph Switch["Internet source switch (game pauses)"]
        Rec["record current upstream + Wi-Fi profile"] --> Try["A: join another Wi-Fi / adapter<br/>B: join the provider phone's hotspot<br/>(temporary profile) or USB / Bluetooth"]
        Try --> Ok{"connected, DHCP,<br/>internet, hotspot up?"}
        Ok -- yes --> Use["rebind hotspot sharing<br/>(phones may rejoin on a channel move)"]
        Ok -- no --> Back["rollback: delete our temporary profile,<br/>reconnect previous network,<br/>restart hotspot there, report problem key"]
    end
```

- **Hotspot**: WinRT `NetworkOperatorTetheringManager` (no elevation), sharing the chosen upstream's connection
  profile. Name 1–32 bytes, WPA2 passphrase 8–63 printable ASCII; changing either asks the host to confirm because
  every phone must rejoin.
- **Internet source A (default)**: the laptop's own Wi-Fi or Ethernet. The same Wi-Fi adapter stays connected and
  runs the hotspot, so the hotspot follows that network's band and channel: a 5 GHz upstream excludes 2.4 GHz-only
  phones, and DFS radar channels can stop the hotspot (both detected and explained in the network menu).
- **Internet source B**: a player's phone. The laptop joins the phone's hotspot with a temporary
  `PartyElephant-Uplink-<hash>` profile (WPA2, retried as WPA3), or uses USB / Bluetooth tethering. The provider
  phone must leave the game Wi-Fi, otherwise it would route the laptop's internet back to the laptop. Its page and
  internet run over mobile data, but its **controls still go directly to the laptop**: the laptop is a client on
  that phone's own hotspot or tether network, and the WebRTC channel runs over that local link (diagram below). The
  Azure relay is used only if that fails. The status carries `upstreamAddress` (the laptop's side of that link, e.g.
  `192.168.43.7/24` on an Android hotspot or `172.20.10.2/28` on an iPhone) for the transport.

```mermaid
sequenceDiagram
    participant PP as Provider phone<br/>(mobile data + its own hotspot)
    participant A as Azure app
    participant L as Laptop server<br/>(Wi-Fi client of that hotspot)
    Note over PP,L: The laptop joined the phone's hotspot (or USB tether): it got e.g. 192.168.43.7
    L->>L: address change: clear SIPSorcery's address cache,<br/>re-read interfaces, reconnect the Azure host socket at once
    PP->>A: signaling over mobile data (offer)
    A->>L: offer
    L-->>A: answer + host candidates: game hotspot, upstream link (192.168.43.7), STUN
    A-->>PP: answer + candidates
    PP->>L: ICE checks over the phone's own hotspot link<br/>(firewall rule: UDP 47810-47909 from LocalSubnet)
    alt checks succeed
        PP->>L: direct data channel (local, low latency)
    else browser gathers no candidate on its hotspot interface
        PP->>A: stays on the relay, retries direct every 30 s and on network changes
    end
```

  **Not tested on real phones.** The biggest risk is whether phone browsers gather a candidate on their hotspot or
  tether interface while their default route is mobile data. If they don't, the provider phone stays on the relay,
  which still works, with internet latency.
- **Safety**: only profiles with the `PartyElephant-Uplink-` prefix are ever written or deleted; the user's saved
  profiles are never modified. Every switch is rolled back on failure. Uninstall removes exactly what the setup
  recorded. Stale temporary profiles are removed at startup.
- **Captive portal**: answers only requests to the hotspot address or from `192.168.137.0/24`; not-yet-joined
  phones get the redirect, joined phones get the exact "online" answer per OS, so the popup closes cleanly and the
  phone does not switch to mobile data. The laptop's own DNS client also reads `hosts.ics`. So since setup v2 the
  Windows (NCSI) and Firefox probe names are **not** hijacked, and the portal always answers "online" to the laptop
  itself. Otherwise the laptop would lose its own internet detection. The trade-off: a Windows PC or Firefox
  joining the game hotspot gets no sign-in popup and uses the address on the TV. Phones are unaffected.
- **Setup version and repair**: the one-time setup records its version (now 2). An older install reports
  `SetupDone = false` with `net.problem.setupOutdated`, and so does a probe block that ICS dropped
  (`net.problem.probeEntriesLost`). Repairing (running the setup again) replaces the block and the rules by name.
  The internet check uses hosts that are never hijacked (`www.gstatic.com/generate_204` first) and skips any probe
  name that resolves into the hotspot subnet.

## 11. Security and privacy

- **No game data on Azure.** The Azure app keeps rooms in memory only while a laptop's host socket is open, never
  logs message contents (only a masked room code like `AB****` and connect/disconnect events), and writes nothing
  to disk. Names, scores, history and gift photos are stored only on the laptop. Note that a phone on the relay
  path sends its messages (including photo chunks) *through* Azure over TLS; they are forwarded, not stored.
- **Room code** (6 characters from a 32-letter alphabet, shown on the TV) keeps strangers on the internet out of a
  game. It is a convenience gate, not a password: anyone who can see the TV can join, and the host can pause and
  kick. Azure rate-limits sockets (per socket and per IP) and closes oversized frames.
- **Room ownership**: the laptop's host socket carries a per-laptop random secret (`transport.json`); a second host
  for a live room is refused (HTTP 409) unless it proves the same secret. An optional host key can restrict who may
  host at all (not configured at present).
- **Player key**: 128-bit, random, created on the phone, never shown to other phones, the TV, views or history.
  The popup → browser hand-off puts it in the URL *fragment*, which browsers do not send to servers.
- **Local surface**: the display socket and photo endpoint listen on `127.0.0.1` only; the dev phone port (47801)
  exists only with `--dev` and also binds to localhost. Both inbound firewall rules allow only the server
  executable. TCP 80 (captive portal) accepts only the hotspot subnet.
- **WebRTC firewall scope (`LocalSubnet`)**: UDP 47810–47909 accepts traffic from the subnets of all the laptop's
  interfaces, so the internet-provider phone can reach the laptop directly. That also includes any other network the
  laptop is on, such as a venue or home Wi-Fi: devices there can send UDP to that port range. What protects the
  game: only the server listens there, a session first needs the room's signaling through Azure (the room code) and
  then a DTLS handshake with the fingerprint exchanged in that signaling, and anything else is dropped by the
  ICE/DTLS stack. Not covered: a flaw in the WebRTC library reachable by unsolicited packets. The alternatives
  (re-scoping the rule at every switch, which needs elevation, or keeping the provider phone on the relay) are
  discussed in [docs/NETWORK.md](docs/NETWORK.md) §5.
- **Photos never leave the laptop for processing**: auto-crop runs locally on ONNX Runtime; no cloud vision.
- **System changes are reversible**: the user's own hotspot name, password, band and idle setting are backed up
  before the game changes them and restored on exit (also after a crash, on the next run or by the uninstaller).
- **Hotspot password**: random 8 characters by default (WPA2-PSK), shown as text on the TV — the room is meant to
  be open to everyone at the party.

## 12. Testing and dev tools

- `dotnet test tests/PartyElephant.Tests` — xUnit: scoring and tie-breaks, settings rules, names/avatars, bots,
  white elephant (both steal-limit scopes, no steal-back, jump-in, quitters), save/restore, whole games with 36 bots,
  the four simulations (determinism, fairness of the trapdoor brake, glide reachability), the server over fake
  transports, auto-crop maths and (when the model is present) a real crop.
- `dotnet run --project src/PartyElephant.Server -- --dev --bots 12 --no-network` + `http://localhost:47801/?room=DEV`
  — the phone page against a local server, no Azure (`Transport__EnableCloud=false`). Several players in one
  browser: `&profile=b`; simulate the popup: `&portal=ios`.
- `tools\godot\run.ps1 -GameArgs "--win --mute --dev --bots 8 --autoplay --shot-dir=…"` — builds the server and the
  game privately and plays a whole game with bots and scripted phone players (`--autoplay-humans=N`,
  `--autoplay-photos=DIR`, `--autoplay-demo`), saving screenshots. Screen helpers include `--menu-tab=…`,
  `--we-hover=N`, `--ui-click=…`, `--net-wifi-demo` and `--dev-names` (worst-case player names for layout checks).
  The full list is in the engineering contract §5.1.
- `web/play/_tools/drive.cs` — headless Edge driver for the phone page (scenario files, touch, screenshots).
- `deploy/harness` — transport self-test against a local or the live Azure app (relay, WebRTC, limits). It also has
  `candidates` (the interface/candidate policy on fake interface lists) and selftest variants that simulate a
  provider phone (`--hide-host`, `--phone-bind`, `--nostun`).

What has **not** been verified yet (real phones, the hotspot with more than 8 clients, UAC install, captive popups on
real devices) is listed in the [README](README.en.md#system-requirements-and-status) and in each progress note.
