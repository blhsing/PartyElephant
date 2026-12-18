# Party Elephant — build plan

A bilingual (繁體中文 / English) party game of minigames for up to 36 phones, hosted on one Windows laptop
projected to a TV, with an optional post-game Christmas white elephant gift exchange.

## 1. Decisions

| Topic | Decision | Why |
|---|---|---|
| Engine | **Godot 4 (.NET edition, C#)** for everything on the TV: menus, lobby, 3D minigames, ranking, podium, white elephant gallery. | Requested: 2.5D/3D in Godot or Unreal. Godot scripts in C#, so the game stays .NET-based; Unreal is C++ and far heavier to install and build. |
| Rules and simulation | Plain C# libraries (no engine dependency): session, scoring, white elephant, and a fixed-step simulation per minigame. | Testable headless with bot players at 36; Godot renders what the simulation says. |
| Server | ASP.NET Core process on the laptop started by the game: phone connections (direct WebRTC or via Azure), captive portal, DNS responder, photos, saves. | Phones are browsers; the server is also runnable alone for development. |
| Azure app | Small ASP.NET Core app at `/PartyElephant` on the App Service MusicGenerator uses: serves the phone page over HTTPS, introduces phones to the laptop, relays when needed. | Gives a trusted HTTPS address, which motion sensors require. |
| Phones | Browser page (no install) served over **HTTPS** from Azure, so motion sensors work. | See §6. |
| Controls | Motion (tilt, flick) where the game calls for it, touch (stick, buttons) elsewhere. | Requested. |
| Minigames | Four original games with the same mechanics as the requested ones (own names, characters, art, music). | Mechanics are free to reuse; names, characters and look of existing games are not. |
| Characters | Cel-shaded chibi 3D characters assembled from parts in Blender (hair, eyes, outfit, palette), exported to Godot; the same models are rendered to portraits for the avatar picker. Free CC0 bases are used where they fit the anime look. | One source for in-game character and avatar; no image model is available. |
| Music | YuE2 on `dgx01` (reached through DeskFerry room b), instrumental takes. YuE2 weights are CC BY-NC. | Requested. |
| Sound effects | CC0 packs (e.g. Kenney) plus synthesized effects. | "Fun" and license-clean. |

## 2. Solution layout

```
PartyElephant.sln
src/PartyElephant.Core      net        domain: session, players, settings, scoring, ranking,
                                       white elephant, save model, minigame simulations
src/PartyElephant.Server    net        laptop server: WebRTC + relay client, captive portal + DNS responder,
                                       photo upload, persistence, game loop, bot players
src/PartyElephant.Net       net-windows hotspot and internet-sharing switch (elevated helper)
src/PartyElephant.Cloud     net        Azure app at /PartyElephant: phone page, signaling, relay
game/                       Godot 4 .NET project: scenes, UI theme, minigame scenes, audio; references Core
web/play                    phone controller page (HTML/JS, deployed with the Azure app), i18n, avatar portraits
assets-src/                 Blender sources and generation scripts for characters and props
tests/PartyElephant.Tests   xUnit: scoring, ranking, white elephant rules, flow, simulations
docs/                       PLAN.md, PROTOCOL.md, DESIGN.md, NETWORK.md
```

The server runs standalone with bots (`--dev --bots 12`) so rules, simulations and the phone page can be tested
without Godot or phones.

## 3. Game flow

```
Lobby ──start──▶ [ Practice ─all ready─▶ Countdown ─▶ Playing ─▶ RoundResults ] × rounds
      ──▶ Podium ──(white elephant on)──▶ WhiteElephant ──▶ Finished (history)
```

- **Lobby**: the TV shows the hotspot name and password as text (no QR codes), the direct address, the roster and
  host settings. Phones enter a name and pick an avatar (filter: sex, cute / cool / evil).
  - **Name length** is limited by display width, so every name fits every name slot on the TV and phones:
    up to 4 Chinese (full-width) characters, or about 10 English letters (wide letters and capitals count more, so
    ~8 in all caps); mixed names share the same budget. Name slots shrink their text slightly near the limit
    rather than cutting names off. The phone shows the remaining room while typing.
  - **Names are unique** within a game. The check ignores letter case, surrounding spaces and full-/half-width
    differences (so `Ben`, `ben ` and `Ｂｅｎ` clash); the phone says the name is taken as you type.
  - **Avatars are exclusive**; picking another frees the old one.
  - Players can **rename** themselves and **re-pick** their avatar any time while in the lobby; both lock when the
    game starts. A late joiner gets the same choices while waiting for the next minigame.
- **Player identity on the phone**: each phone remembers its player (a private ID, name, avatar, language, audio
  settings) and pre-fills them next time, at the next party too. If the remembered name or avatar is taken by
  someone else in this game, the phone asks for another. The phone's identity also brings a player who dropped or
  quit back as themselves within the same game.
- **Settings (host)**: minigames to play and number of rounds, optional time limit with *abort current game* or
  *let it finish*, white elephant on/off, steal limit (default 2) and whether it counts per owner or per gift,
  language, hotspot name and password.
- **Settings can change at any time**, before or during a game, from the host menu. Opening the game settings
  pauses the game; changes take effect on resume.
  - **Rounds**: can be raised or lowered, but never below the rounds already played plus the one in progress.
    Lowering it to exactly that number makes the current round the last.
  - **Minigames**: added or removed ones apply to the rounds not yet started; the remaining order is reshuffled
    from the new choice (same no-back-to-back rule). The round in progress is unaffected.
  - **Time limit**: can be added, removed, lengthened or shortened, and its *abort / let it finish* choice
    changed. If the new limit has already passed, it takes effect at once as configured.
  - **White elephant**: can be turned on or off until the podium has been shown. The steal limit can change even
    during the exchange; lowering it below a gift's steals already made just locks that gift.
  - Every change is saved, recorded in the game's history, and briefly announced on the TV.
- **Minigame order is random**: when the game starts, the chosen minigames are shuffled. If there are more rounds
  than chosen minigames, each pass through them is shuffled again, never repeating a minigame back to back. The
  order is fixed at the start and kept in saves, so a restored game continues the same order.
- **All settings persist across sessions**: every host setting (game, audio, language, hotspot, internet-sharing
  choice, window/display) is saved on the laptop as soon as it changes and restored at the next launch; a
  "reset to defaults" button restores the defaults. Phone settings persist on each phone.
- **Audio**: music and sound effects each have their own volume slider and on/off switch, on the TV (host menu,
  any time) and on every phone for that phone's own sounds. Settings are remembered.
- **Practice**: rules and controls shown on TV and phone while the minigame runs in a looping no-score sandbox.
  This is also where each phone grants motion access and calibrates. Each phone has a Ready toggle; the round
  starts when everyone is ready (host can force start).
- **Scoring**: points for a round = number of players beaten (tied players beat the same number).
  Ranking = total points ▸ sum of squared round points ▸ earlier join time.
- **Round finale**: when a minigame ends, the TV keeps it on screen for 4 s (winners cheer or taunt to the camera,
  losers nearby grieve) before the ranking board; round results last 4 + 10 s in all (the host can skip).
- **Bots**: the host can optionally set a total number of players (off by default, up to 36); bots fill the
  places humans don't take.
  - In the lobby the bot count follows live: a joining human replaces a bot, a leaving human brings one back.
  - Once the game has started, bots stay until the game ends (their points count in the ranking), so a late human
    joiner adds to the total. Raising the total mid-game adds bots as late joiners; lowering it removes bots at
    the next round break (marked as left).
  - Bot skill: Easy, Normal, Hard or Expert, set globally (default Normal) and overridable per bot from the
    roster/host menu.
  - Bots take only avatars no human uses. A human may pick an avatar a bot holds; the bot switches to another
    free one. Bots get original names and a robot badge on the TV and phones.
  - Bots never take part in the white elephant: no turns, no gifts; the exchange has one gift per human
    participant. With fewer than two humans the white elephant is skipped.
  - **Demo mode**: when every player is a bot, the game plays itself: the host can start with no phones,
    practice is skipped, every screen advances on its own, and it loops to a new game after the podium until a
    phone joins or the host intervenes. Nothing from a demo is added to history.
- **Late join**: allowed any time; the player waits for the next minigame and earns nothing for missed rounds.
- **Quit**: a player can quit at any time from their phone (with a confirmation). In a minigame in progress they
  count as eliminated at that moment. They keep the points earned so far and stay in the ranking, marked as
  having left, but play no further rounds; their avatar is released only if they quit in the lobby. A player who
  quit is skipped in the white elephant turn order. Quitting does not pause the game. If they come back on the
  same phone before the game ends, they resume as themselves from the next minigame.
- **Pause**: automatic when any active player's socket drops or their page loses focus/visibility, and when the
  game window loses focus (Alt-Tab). Manual from the host. Players can be kicked only while paused; the host menu lists kicked players, and the host can unblock them one by one (they may join again; kicked mid-game, they come back as themselves with their points).
  Resume runs a 3-second countdown while a minigame is being played; everywhere else (practice, the start countdown, results, podium, white elephant) the game carries on at once.
- **Save / restore**: the whole session is autosaved on every state change and can be saved/loaded by name at any
  time. A game restored mid-minigame restarts that minigame from Practice.
- **History**: every finished game keeps its final ranking, per-round points and gift distribution (with photos),
  reviewable from the host menu.

## 4. Minigames (first build)

| Working name | Follows | Screen | Control | Ranking |
|---|---|---|---|---|
| **Sizzle Cube 滋滋骰子牛** | Sizzling Stakes | 6×6 split (each player has a pan) | **motion**: hold the phone like a pan, flick up to flip the cube | order of finishing all six faces (the round runs until everyone finishes or 3 minutes pass; once only one cook is left, at most 10 s more, since last place scores the same either way); unfinished players by faces cooked, then progress on the current face |
| **Glide Academy 滑翔學園** | Fuzzy Flight School | **one shared screen** | **motion**: tilt to steer, or an on-screen stick | reverse elimination order (survival time); last glider flying wins |
| **Trapdoor Twirl 陷阱轉轉樂** | It's the Pits | one shared arena | touch stick + shove button (short push on nearby players, cooldown) | reverse elimination order; survivors tie for first |
| **Bumper Bash 碰碰大亂鬥** | Bumper Brawl | one shared arena | touch stick + dash | reverse elimination order |

- **Sizzle Cube**: a face cooks while it rests flat on the pan; the phone buzzes (Android) and sizzles on screen until
  that face is done, which is the cue to flick. The cube is a **real rigid body** in a frying pan with depth (flat
  floor, curved wall, rim; the cube's edge is about a quarter of the rim diameter, like a big seared steak cube in a
  real pan): gravity, oily low friction, a little bounce, spin. The phone's tilt tilts the pan (the cube slides in
  the oil when it is tipped more than a few degrees) and a flick tosses it: the pan jerks up and snaps its low side
  (the far side when level) upward, so the cube tumbles away from that side and lands on whatever face physics
  dictates — a deliberate flick gives about a quarter or half turn, tilting picks the direction. Flick too hard (or
  hard with the pan held well tipped) and the cube leaves the pan: new cube, start over.
  **Sizzle sound comes from each player's phone, not the TV**: a looping sizzle while a raw face cooks (fading
  as it nears done, silent while the cube is airborne, a harsher crackle when a face burns), following the
  phone's own sound volume/mute. The TV plays no sizzle (it keeps its other sounds and the music).
  **The phone shows the player's own TV cell live in 3D** (`web/play/js/sizzle3d.js`, plain WebGL): the same steel
  pan with the simulation's profile, oil film, searing cube, hob gauge and slot-coloured counter, and the player's
  own avatar beside the stove with the TV's moods and gestures (effort, nervous at "flip now", cheer on a landing,
  shock on a weak toss, sad when the cube is lost, victory dance when done). The server streams only that player's
  pan (`sz`, PROTOCOL "Phone views": ~30/s on the direct channel, ~20/s on the relay); the phone plays it back
  ~0.1 s late, interpolated. Assets: `web/play/sizzle3d/` (built by `_tools/build_sizzle3d.py`; ≈ 105 KB for the
  player's avatar + 30 KB shared). No WebGL, a failed download or a lost GPU context: the simple CSS cube.
  The grid grows with the player count, 1×1 up to 6×6. Each cell is a **first-person view**: the player looks down
  at their own pan with the handle pointing toward them (bottom of the cell), as if holding it; no avatar holds the
  pan. The player's avatar stands at the side of the stove, small, reacting live (trying hard while cooking,
  cheering on a good flip, dismayed when the cube flies off, celebrating when done). The pan and cube are drawn
  realistically (the rest of the stall keeps the toy style): spun-brushed stainless steel with a darker seasoned floor,
  a curved wall and rolled rim, a film of hot oil that glistens, bubbles and spits (most around a raw face searing,
  rippling when the cube lands), and a marbled steak cube whose faces sear from raw red to a golden-brown crust and,
  overcooked, to char.
- **Glide Academy controls**: each player picks on their phone (during practice, remembered) between **Tilt**
  (tilt to steer) and **Stick** (on-screen touch joystick; also the automatic choice when motion sensors are
  unavailable). Stick is converted on the phone into the same steering input as Tilt, so the game is identical
  whichever a player uses.
- **Glide Academy**: all gliders fly together down one tunnel, seen from behind. Swarms of obstacles come at the
  flock in patterns that leave gaps, with giant obstacles mixed in. Three hits and you are out. **There is no time
  limit**: speed, swarm density and gap narrowness keep rising, and the tunnel itself narrows, until a winner
  emerges. Gliders knocked out by the same obstacle in the same instant tie. **Moving obstacles** join in stages:
  first gaps and balls that slide horizontally or bob vertically, then circular orbits, rotating walls whose gap
  windmills around, spirals that coil inward or outward, figure-eights, pendulums, pulsing gaps that open and
  close, zig-zags, converging pincers, swarms that split and rejoin, and giants that weave or chase the flock's
  centre — mixed and combined more often and faster as the run goes on. Every pattern is telegraphed (motion
  trails, glow on the path) so it is fair, and always leaves a reachable gap. With up to 36 gliders the tunnel
  starts wide and each glider carries its player's colour and name tag; a hit glider blinks and is briefly
  invulnerable.
- **Trapdoor Twirl**: free-for-all rather than teams. A ring floor around a central pillar, a danger sector
  sweeping round it, and a countdown that starts at an unpredictable moment. Like a roulette wheel, the sector
  starts each wave spinning very fast and gradually slows down, coming to rest exactly when the countdown hits
  zero, so players can read where it will stop and race there in time. Whoever stands on the sector when it
  freezes drops through. A round has exactly **six goes**, each spinning faster: goes 1–2 open one quarter
  trapdoor, goes 3–4 open two quarters in opposite positions, goes 5–6 open three quarters, leaving only one
  quarter of the platform to stand on. The round ends after go 6 (or earlier if only one player is left);
  everyone still standing ties for first, and the rest rank by the go they fell in.
- **Bumper Bash**: everyone rolls in a bumper ball on a platform that shrinks; knocked off means out.
  **Charge-up dash**: hold the dash button to build power (ring on the phone, growing glow on the TV), release
  to launch — a quick tap ≈ 5 m/s up to a full ~1 s charge ≈ 13 m/s. While charging the ball slows down, so a big
  charge is a risky commitment; the cooldown grows with the power used. Bots charge too.
  **Spin and pop-ups**: every ball has its own spin (rolling, sliding, backspin), and collisions apply contact
  friction as well as the normal push, so a hard hit can pop a ball into the air when the surfaces slide past each
  other vertically at the contact point (e.g. the struck ball rolling toward the striker, or a striker with
  backspin). The lift is exaggerated for the TV (arcade multiplier and floaty gravity: hard hits ~0.5–1 m, full
  charges on a rival rolling into them ~2–3 m). Airborne balls follow an arc, can't be steered, can still collide, can be knocked out
  over the edge, and land with a bounce. Bots know these strategies (time charged hits on rivals rolling toward
  them, avoid rolling head-on into a charger near the rim).

**Vibration**: minigames vibrate the phone wherever it adds feel, on every device that allows it:
- Sizzle Cube: soft pulsing rumble while a face cooks, a strong "flip now" buzz when it is done, a thud on landing,
  a long buzz when the cube flies out.
- Glide Academy: buzz on each hit, a warning pulse when an obstacle is about to hit you, a long buzz when out.
- Trapdoor Twirl: a tick for each of the last countdown seconds while you stand in danger, a drop buzz when out.
- Bumper Bash: bumps scaled by collision force, a short kick on dash, a warning pulse at the edge, out buzz.
- Everywhere: GO, your turn (white elephant), your gift stolen, win.

Android browsers (Chrome, Edge, Samsung Internet, Firefox) support vibration patterns. Every iPhone browser,
Chrome included, is WebKit underneath and has no vibration API. iOS 18+ plays a light system tick when a
switch control is toggled; since iOS 26.5 only a real finger tap triggers it, not script. So on iPhone, on-screen
buttons (dash, ready, steal, menu) give a tick when pressed, but game events (hits, flip cue, countdown) cannot
vibrate and use a screen flash/edge glow and sound instead. A per-phone setting turns vibration off.

Each minigame is three pieces behind one contract: a deterministic fixed-step C# simulation (Core), a Godot scene,
and a phone control module.

**Avatar expressions and gestures**: every avatar can change facial expression and play body gestures, shared
across avatars where the rig allows (same skeleton; face expressions as swappable eye/mouth/brow sets with optional
extras like sweat drops, blush, tears, sparkles). At least: neutral, happy, cheering/ecstatic, laughing, effort
(straining), focused, surprised/shocked, nervous/worried, disappointed/sad, crying (comic), pouty/angry, smug/sneaky,
dizzy, sleepy/bored, love-struck (gift reveal). Gestures: cheer, clap, fist pump, victory dance, bow, wave,
disappointed slump, head-in-hands, effort lean, nervous fidget, shock jump-back, sneaky rub-hands/tiptoe, pout
arms-crossed stomp, dizzy wobble, thinking, point/taunt, idle variants. The game picks them by situation: lobby
join (wave), ready (fist pump), minigame play (effort/focused), hit or fall (shock, dizzy), elimination
(disappointed), round win (cheer), results and ranking (by rank change: cheer, clap, slump), podium (victory
dance, bow, clap, cry), white elephant (excited on own turn, sneaky when stealing, pouty when robbed, love-struck
on unwrap, nervous during the jump-in countdown), pause/waiting (sleepy, idle variants).

## 5. White elephant

- Turn order: worst-ranked player first.
- **Jump-in countdown**: before the turn passes to the next player in rank order (including the very first
  turn), a countdown runs (setting, default 5 s; 0 turns it off). During it, any player who ranks higher and has
  not had their turn yet can tap "I'll go next!" on their phone to take this turn instead; the first tap wins and
  locks everyone else out. The jumper's own later turn is used up; the skipped player stays next in line, and the
  next hand-off starts a new countdown. No countdown when a robbed player must go next (they have no gift).
- On your turn: **unwrap** a new gift, or **steal** an unwrapped gift whose steal limit is not exhausted.
  You cannot steal back the gift just taken from you in the same chain. A robbed player takes the next turn.
- Unwrap: any connected phone photographs the gift; the photo registers the current player as owner.
- **Retake**: from the host computer only, select any gift and ask for its photo to be retaken; the next photo
  sent from a phone replaces it. Phones have no retake control.
- **Auto-crop**: every gift photo is cropped automatically to the gift (the main object) by a local
  salient-object segmentation model running on the laptop (ONNX Runtime; DirectML on the GPU, CPU fallback; no
  internet needed, photos never leave the laptop). The crop keeps a small margin and a pleasant aspect ratio; if
  the model is unsure (no clear main object, or the object fills nearly the whole picture) the photo stays uncropped.
  The original is always kept. From the host computer only, each gift has "Show original / Use auto-crop" to
  revert or re-apply the crop; the choice is saved and shown on the TV, phones and in history.
- **Santa's Bonus Sack**: the host menu sets how many extra gifts (e.g. from the boss) are given away on top of
  the exchange (default 0 = off). Drops are spread evenly over the unwraps (any left at the end are drawn before
  the exchange finishes). Each drop is a weighted draw among players who have not won one yet (one per player):
  everyone starts at weight 1, a worse game rank adds up to 2, holding a cheaper gift than the dearest adds up
  to 2 (no gift / no price estimate yet counts as the middle), and each time robbed adds 0.5 (at most 1.5).
  The winner is revealed for 6 s (phones show everyone's odds), then unwraps and photographs the bonus gift like
  a normal unwrap. A bonus gift is never stealable, does not count as the winner's exchanged gift (they still
  take their turn), and is marked with a gold star / BONUS badge on the TV, the phones, the finished screen and
  in history. The host can skip the reveal, or cancel the bonus photo (the gift returns to the sack and is not
  redrawn until after the next unwrap); a winner who quits is redrawn. Changing the count mid-exchange tops up
  or trims the sack. The host menu also picks the distribution mode (`bonusMode`): `weighted` (default, above)
  or `lowest` — no drops during the exchange; once it ends (waiting up to 120 s for pending price estimates,
  the host can force the pick), the holders of the cheapest exchanged gifts take the bonus gifts in order,
  cheapest first (no usable estimate sorts last; ties go to the worse rank, then the more robbed; phones show
  the price ranking instead of odds). Cancelling a lowest-mode bonus photo passes that player.
- TV: grid gallery of players and gifts; hovering a thumbnail opens a large preview panel on whichever side
  leaves the thumbnail visible and gives the bigger panel.
- Phone: browse unwrapped gifts, zoom photos, and steal when it is your turn.

## 6. Network

- The laptop starts a Windows Mobile Hotspot; joining it is the only step needed to play.
- **Hotspot name and password are configurable** in the host settings (and the network menu), remembered between
  sessions, and applied by restarting the hotspot. Changing them while players are connected asks for
  confirmation, because every phone has to rejoin. Defaults: `PartyElephant` and a random 8-character password.
- **HTTPS page on Azure**: the controller page is served from the existing App Service at
  `https://test-officialwebsite.azurewebsites.net/PartyElephant/`, deployed as its own application under that
  path the same way MusicGenerator is, without touching the DeskFerry relay at the site root. Being a trusted
  HTTPS page, it can use motion sensors and the camera.
- **The laptop cannot serve that address itself** (the certificate belongs to Azure), and an HTTPS page is not
  allowed to open a plain connection to the laptop. So the page reaches the game in one of two ways:
  1. **Direct (preferred)**: a WebRTC data channel from the phone straight to the laptop over the hotspot. Azure
     only introduces the two; game traffic stays local and fast.
  2. **Relay (fallback)**: a WebSocket through the Azure app, which the laptop also connects out to. Used when a
     phone's browser cannot open the direct channel. Adds internet round-trip delay to that phone's inputs.
- **Internet is therefore required during play**: the laptop must be online (a player's phone, venue Wi-Fi or
  Ethernet; see Internet sharing) and shares it to the hotspot. The lobby shows a clear warning while the laptop is offline.
- **Captive portal**: the phone's connectivity probes are answered by the laptop with a redirect to the Azure page
  carrying this game's room code, so the sign-in popup opens straight into this game. While a phone plays in the
  popup, the laptop keeps that phone's network "not signed in yet" (Android closes the popup, and the game with it,
  as soon as the network counts as online); once the phone plays in its real browser, or on iPhone, it is answered
  as online. When a phone's game connection closes, the popup opens again the next time the phone checks the
  network (e.g. Wi-Fi off and on); the TV address always works too.
- **Sign-in popup limits**: the popup is a restricted mini-browser. On iPhone it may not offer the motion
  permission or the camera. The popup handles name and avatar, and shows one "Open controller" step that moves
  the player to the phone's real browser when the popup cannot provide sensors. Settled by testing on hardware.
- **Direct address**: `https://test-officialwebsite.azurewebsites.net/PartyElephant/` plus the short room code
  shown as text on the TV. The room code keeps strangers on the internet out of the game.
- **Azure app**: stateless. It serves the page and passes messages; names, scores and gift photos are stored only
  on the laptop.
- **Internet source**: the network menu offers two alternatives, switchable at any time (the game pauses while
  it switches):
  - **A. The laptop's own connection (default when the laptop is already online)**: the Wi-Fi network the laptop
    is on (home or venue Wi-Fi), or Ethernet. The same Wi-Fi adapter stays connected to it and runs the game
    hotspot at the same time; Windows shares that connection to every phone. From the network menu the host can
    also pick another nearby Wi-Fi network and enter its password (the user's saved Wi-Fi profiles are kept).
    Limits shown in the menu: the hotspot follows that Wi-Fi's band and channel (if the Wi-Fi is 5 GHz, phones
    without 5 GHz cannot join, and some 5 GHz radar channels prevent the hotspot from starting — the menu
    explains and suggests a 2.4 GHz network); all phones share its speed; a Wi-Fi that needs a browser sign-in
    must be signed in on the laptop first (the game detects it and says so); switching to a network on another
    channel restarts the hotspot and phones reconnect by themselves.
  - **B. A player's phone** (below).
- **Internet sharing from a phone (alternative B)**: the host picks which joined phone provides internet, and can
  switch phones at any time.
  - The chosen phone turns on its own hotspot. The laptop joins it as a Wi-Fi client with the same adapter that
    runs the game hotspot, and Windows shares that connection to the game hotspot. This laptop's MT7925 adapter
    reports that Windows can share a Wi-Fi connection this way (not yet tried with a phone).
  - USB tethering is the second option: steadier and faster, and the cable charges the phone. Bluetooth is
    supported but too slow for many phones.
  - The provider phone leaves the game Wi-Fi (it must not stay on the game hotspot: it would then share the
    laptop's internet back to the laptop, a loop with no internet). Its controls still go **directly** to the
    laptop: the laptop is a client on that phone's own hotspot (or USB tether) network, so the WebRTC link runs
    over that local link while the phone's internet and the page stay on mobile data. Only if that fails does the
    provider phone fall back to the Azure relay.
  - The game guides the switch on both phones: the outgoing phone turns its hotspot off and rejoins the game Wi-Fi,
    the incoming phone turns its hotspot on; the laptop moves over. Only the host can trigger it, and the game
    pauses while the switch happens.
  - Over Wi-Fi, moving to a different phone's hotspot can make the game hotspot restart on a new radio channel,
    briefly dropping everyone; phones reconnect on their own. USB switching does not disturb the game hotspot.
- Players are recognized on reconnect by the identity stored on their phone (see §3).
- **Phone storage caveat**: the sign-in popup keeps its own storage, separate from the phone's browser, and iPhone
  may clear it when the popup closes. So the popup and the browser each remember the player, and a player who
  switches from one to the other is matched by name and avatar with a one-tap "That's me" confirmation.

Hotspot, captive portal, sensors, the direct channel and tethering depend on the Wi-Fi adapter and on real phones;
`docs/NETWORK.md` will record what has been verified on hardware.

## 7. Host shell (Godot window)

- Borderless full screen; `Esc` opens the host menu (pause, kick, settings, save/load, history, network, retake).
- `PrtSc` is intercepted with a low-level keyboard hook and the screen is copied to the clipboard as a bitmap,
  regardless of the Windows "PrtSc opens Snipping Tool" setting.
- Window focus loss (Alt-Tab, Win key) pauses the game.

## 7a. Installer, uninstaller, repair

One `PartyElephant-<version>-Setup.exe` (Inno Setup) for the host laptop:
- **Install**: self-contained game + server (no .NET or Godot needed), a Start-menu shortcut named in the installer's language (派對大象 / Party Elephant)
  with the branded app icon (also on the exe, the uninstaller and "Installed apps"), an optional desktop shortcut,
  and the one-time admin network setup (probe entries, firewall rules, 36-device hotspot limit), so the game
  never needs a UAC prompt later.
- **Repair**: running the setup again on an installed copy offers Repair (restore every file and re-apply the
  network setup) or Uninstall; Repair keeps settings, saves, history and photos.
- **Uninstall**: removes the program and exactly the network changes it made, restores the user's own hotspot
  settings, and asks whether to keep or delete settings, saves, history and gift photos (default: keep).
- Also listed in Windows "Installed apps" with Modify (repair) and Uninstall.

## 8. Tools to install

Godot 4 .NET, Blender (character and prop generation, headless), ffmpeg (audio conversion), a WebRTC
library for .NET (SIPSorcery).

## 9. Work split

Design and art (Fable 5.2, medium): visual direction, characters and avatars, Godot scenes, UI theme, phone page
design, music, sound. Everything else (Opus 5.5, medium): core rules, server, protocol, simulations, networking, Azure app,
Godot wiring code, tests.

1. Core + Server + protocol + bots + tests ‖ visual direction + characters ‖ music ‖ hotspot, DNS, Azure app.
2. Godot shell and host UI ‖ phone page ‖ four minigames (simulation, then scene).
3. White elephant, history, save/load UI, audio wiring.
4. Full playthroughs with bots at 4, 12 and 36 players; hardware checks with real phones.

