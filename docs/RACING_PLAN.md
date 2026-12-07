# Jingle Rally 叮噹飆車 — plan for a fifth minigame

Status: **plan approved (all recommendations), not built**.

A kart-racing minigame for 1–36 players in the style of arcade beach-buggy racers: mechanics only, with our own
name, track, cars, talents, items and art (Christmas toy-world theme, same look as the rest of Party Elephant).
Name: **Jingle Rally 叮噹飆車** (decided).

## 1. The idea in one paragraph

Everyone races three laps of a toy-world Christmas circuit. **Each phone shows the 3D chase-camera view behind its
own kart** and is the steering wheel: hold it sideways and tilt to steer. The **TV becomes the race broadcast**: a
director camera that cuts between the leaders, the fights and a helicopter view, with a live map and standings.
Players pick a **car** (six, each with strengths and weaknesses) and a **driver talent** (six signature abilities,
one use per lap), collect **items** into two slots from gift boxes on the track, and fight through a track full of
moving obstacles, traps, switchable routes and risky shortcuts.

## 2. Controls (phone)

The phone is held **sideways (landscape)**. The sign-in popup cannot lock orientation, so the play screen is simply
drawn rotated; a "turn your phone sideways" card with a picture shows first.

| Input | Action |
|---|---|
| Tilt the phone like a steering wheel | Steer. Read from the gravity vector in the screen plane, so it works at any pitch. Dead zone 2°, full lock at 35°, adjustable sensitivity (3 steps). |
| Right half of the screen (hold) | Accelerate |
| Left half of the screen (hold) | Brake; below walking speed it reverses |
| Left + right while turning | **Drift**: the rear slides out; release the left thumb to straighten with a mini-boost (three tiers by drift length: blue, gold, red sparks) |
| Item button (bottom right, above the thumb) | Use the item in slot 1 (slot 2 moves up). Hold while tilting the phone back to throw a forward item **backwards** (or to drop a trap ahead with a lob) |
| Talent button (bottom left, lights up when charged) | Driver talent, one charge per lap |
| In the air | Tilt steers the kart a little; landing flat on all four wheels gives a small boost |

- **Stable horizon**: the camera rolls opposite to the phone's tilt, so the picture stays level with the real world
  while the phone turns like a wheel. (Option in the gear menu to switch this off.)
- **Fallbacks**: no motion sensors (or permission refused) → touch steering: slide the right thumb left/right while
  holding to accelerate. An **auto-accelerate** option (gear menu) for small children: then only brake is a button.
- **Feedback on the phone**: engine sound pitched by speed, drift squeal, item sounds; vibration (Android) for
  bumps, landings, hits, drift-boost tiers, "item ready" and the final-lap bell.
- HUD on the phone: position (3rd / 12), lap, two item slots, talent ring, mini-map, wrong-way arrow, speed lines.

## 3. Screens

- **Phone**: own chase camera in real-time WebGL (same plain-WebGL engine as the Sizzle Cube view, grown into a
  shared module): track, scenery, all nearby karts with their drivers, items, effects. Target 30 fps on mid-range
  phones (60 on fast ones) with dynamic resolution, fog-limited draw distance and three detail levels.
- **TV**: the broadcast. An automatic director picks shots: start-grid sweep, leader cam, "battle cam" on the
  closest fight, helicopter view, replays-in-a-box of big hits, finish-line camera. Always on screen: track map with
  everyone's marker, standings tower (names, gaps, items held), lap counter, event ticker ("Ada froze the lake!").
  With 1–4 players the TV can instead show a 2×2 split of chase cams (setting: Broadcast / Split, default auto).
- **Garage** (during practice, on the phone): two carousels, **Car** and **Talent**, with stat bars and a one-line
  description; choices are remembered. The TV practice view shows the grid filling up with the chosen cars. Players
  can drive a short practice loop around the start area until everyone is ready.
- **Finale**: the existing 4-second victory moment: winner's kart does donuts on the finish line, the driver
  celebrates in their style (cute / cool / evil), losers nearby grieve.

## 4. Rules

- 3 laps (setting: 2–5), lap ≈ 45–55 s. Grid order = reverse of the current overall ranking (leaders start at the
  back); first minigame: random.
- First 5 seconds: karts pass through each other (36 on one grid), then bumping is on.
- **Finish**: when the first player finishes, a 30-second countdown starts; then the race ends. Ranking: finishers
  by time, the rest by distance covered. Scoring is the usual "players beaten".
- Falling off, into water or into a hole: a balloon-elf carries the kart back to the track at the last checkpoint
  (costs about 2.5 s).
- Catch-up: item boxes give stronger items further back (table in §7); no speed rubber-banding for humans. Bots
  use mild speed rubber-banding by skill level.
- Quitting / disconnect: the kart becomes a ghost and stops; standard pause rules apply.

## 5. Cars (six)

Stats 1–5: top speed, acceleration, handling (grip and turn-in), weight (wins bumps, harder to spin), drift
(how fast the boost charges), off-road (speed kept on snow/frosting).

| Car | Speed | Accel | Handling | Weight | Drift | Off-road | Character |
|---|---|---|---|---|---|---|---|
| **Dasher** 達舍號 (tin buggy) | 3 | 3 | 3 | 3 | 3 | 3 | The all-rounder; default |
| **Gingersnap** 薑餅快車 (biscuit kart) | 3 | 5 | 4 | 1 | 3 | 2 | Rockets off the line and out of trouble, gets shoved around |
| **Snowplow** 鏟雪霸王 (plow truck) | 2 | 2 | 2 | 5 | 2 | 5 | Shoves everyone, smashes snowmen and gates without slowing, ignores deep snow |
| **Comet Sled** 彗星雪橇 (rocket sled) | 5 | 2 | 2 | 2 | 2 | 1 | Fastest in a straight line, a handful on ice and in corners |
| **Wind-Up** 發條小子 (clockwork racer) | 2 | 4 | 5 | 2 | 5 | 2 | Corners on rails, charges drift boosts almost instantly |
| **Big Stocking** 大襪怪 (monster truck in a stocking) | 3 | 3 | 2 | 4 | 3 | 4 | Huge wheels: longest jumps, best on shortcuts, bounces over small obstacles |

Balance target: lap times within ±1.5 % for an expert bot on each car; verified by a simulation test.

## 6. Driver talents (six, one charge per lap)

The talent is chosen in the garage. The default follows the avatar's style (cute / cool / evil), but any driver may
take any talent.

| Talent | Family | What it does |
|---|---|---|
| **Sugar Rush** 糖果衝刺 | cute | 3 s boost that leaves a pink frosting trail: slippery for everyone else for 6 s |
| **Group Hug** 抱抱光環 | cute | Hearts burst out: rivals within 12 m are love-struck for 2 s (they slow down and drift toward you), you get a slipstream pull from each |
| **Cool Line** 酷冰路線 | cool | Freezes a glowing racing line ahead for 5 s: perfect grip and +10 % speed for you, glare ice for anyone else who touches it |
| **Tow Hook** 拖曳鉤 | cool | Fires a candy-cane hook at the racer ahead (up to 40 m), reels you in and slingshots you past |
| **Soot Cloud** 煤灰烏雲 | evil | Racers ahead within 60 m get **soot on their phone screens**: they wipe it off with a finger (or wait 4 s) |
| **Switcheroo** 掉包計 | evil | Swap places with the racer directly ahead (within 50 m): position, speed and heading; they also get your worst item |

## 7. Items (two slots)

Gift boxes sit in rows across the track (and one risky box on each shortcut). Driving through one fills an empty
slot after a 1-second roulette. Twelve items:

| Item | Type | Effect |
|---|---|---|
| **Cocoa Turbo** 熱可可噴射 | boost | 2 s boost; smashes snowmen and gates |
| **Triple Cocoa** 三連熱可可 | boost (mid/back) | Three short boosts |
| **Snowball** 雪球 | attack | Flies straight, bounces once off walls; a hit spins the target (1.2 s) |
| **Robin** 追蹤知更鳥 | attack (mid/back) | Homing bird that chases the racer ahead and pecks: spin-out; dodged by a jump, a shield or a tunnel |
| **Present Bomb** 禮物炸彈 | attack / trap | Throw ahead or drop behind; ticks 2 s, then a blast that launches karts within 6 m |
| **Eggnog Slick** 蛋酒油漬 | trap | Puddle behind you: karts slide with no steering for 1 s |
| **Fruitcake** 水果蛋糕磚 | trap | A brick of fruitcake on the track; solid until someone hits it (they stop dead) or it is smashed by a boost |
| **Bauble Shield** 彩球護盾 | defence | Glass bauble around the kart for 8 s: blocks one hit, then shatters |
| **Mirror Star** 反射之星 | defence | For 4 s, any attack that reaches you goes back to its sender |
| **Jack-in-the-Box** 彈簧盒 | utility | A big hop: clears traps, obstacles and attacks; opens two jump-only shortcuts |
| **Blizzard** 暴風雪 | global (back) | 5 s of low grip and frosted phone screens for everyone ahead of you |
| **Shooting Star** 流星 | comeback (last third only) | 5 s of autopilot at high speed, invulnerable, bowling rivals aside |

Distribution by position (first third / middle / last third): leaders get mostly traps and shields; the middle gets
boosts, snowballs and bombs; the back gets Triple Cocoa, Robin, Blizzard and Shooting Star.

## 8. The track: "Toyland Circuit" 玩具國賽道

One hand-built circuit for the first release (lap ≈ 900 m, 12 m wide, wider on the grid), with **mirrored** and
**night** variants picked at random. Eight sections, each with something that moves or reacts:

1. **Gift Wrap Straight** — start/finish between grandstands of giant presents; ribbon arches hold the first item
   boxes.
2. **Gingerbread Village** — an S-bend through biscuit houses. Gingerbread people cross at two crossings (bump one:
   you spin, they crumble and come back next lap). Icing puddles are slippery. **Shortcut**: through the bakery,
   whose doors only open for a kart that is boosting.
3. **Candy Cane Forest** — fast sweepers between striped trees. A **rail-switch plate** on the road flips a big
   candy-cane barrier: whoever drives over it decides whether the left or the right lane is open for the racers
   behind.
4. **Frozen Lake** — a wide ice hairpin, ideal for drifting. Marked ice plates crack a little every time a kart
   passes; after enough traffic a plate breaks and becomes a water hole for the rest of the race (it refreezes at
   the start of the final lap). **Shortcut**: straight across the thin ice in the middle, which only holds light
   cars or anyone going fast.
5. **Toy Train Crossing** — a toy train circles a figure-eight and crosses the road twice; a hit flattens the kart
   for 1.5 s. **Shortcut**: the train's own tunnel is the shortest way through the hill, for anyone who dares to
   follow or beat the train.
6. **Ski Jump Ravine** — a ramp over a ravine: too slow and you fall short. Rings of lights in the air give a boost
   if you fly through them. Snowmen at the top roll giant snowballs down the landing slope.
7. **Avalanche Pass** — a ledge road under a snowy cliff. A big bell hangs over the road: hitting it (or throwing a
   snowball at it) starts an avalanche that sweeps the pass three seconds later, shoving karts toward the edge.
   No barrier on the outside: you can fly off.
8. **The Great Tree** — a banked spiral ramp around a giant Christmas tree, baubles swinging across the road, then a
   jump off the star back down to the Gift Wrap Straight. **Shortcut** (jump only): hop the gap between two tiers
   with a Jack-in-the-Box or a red-spark drift boost.

The track is defined as **data** (centre spline, widths, banking, surfaces, walls/edges, checkpoints, objects) in
one JSON file. The server's collision, the TV's mesh and the phone's mesh are all generated from that file, so
they cannot disagree. Scenery models are low-poly and made in Blender (through the throttled wrapper).

## 9. Physics (semi-realistic arcade)

Server-side, deterministic, 60 Hz with 2 sub-steps, like the other minigames.

- **Kart**: one rigid body with heading, velocity and yaw rate; grip comes from a simple tyre model (lateral force
  from slip angle, capped by a grip limit that depends on surface, car and speed). Past the limit the kart slides.
- **Drift**: started by braking while steering under power; rear grip drops, the kart holds an angle, countersteer
  controls it; releasing gives a boost by tier. **Slide**: ice, eggnog, frosting and blizzard lower grip.
- **Surfaces**: road, packed snow (slower), deep snow (much slower, except Snowplow), ice, frosting, boost pads.
- **Height**: the road has slopes, banking, ramps and edges. Karts leave the ground at crests and ramps, fly
  ballistically with some air steering, pitch to match the landing, and bounce or boost depending on the landing.
- **Bumping**: kart-to-kart impulses by weight (heavy cars shove light ones, side hits push sideways, rear hits
  nudge forward); walls scrub speed and slide the kart along; open edges let karts **fly off**.
- **Hits**: spin-out, flatten, launch, stop-dead and slide states, each with a short recovery and brief
  invulnerability.
- 36 karts, items and moving obstacles through a spatial hash; unit tests for determinism, lap completion per car,
  drift boosts, jumps, fly-off and respawn, and every item and talent.

## 10. Responsiveness (the main technical risk)

Steering has to feel immediate, but the game is simulated on the laptop. Plan:

1. **Direct link first**: on the hotspot, phone → laptop → phone over the WebRTC data channel is a few
   milliseconds each way. Inputs go at 60 Hz, views come back at 30 Hz.
2. **Own-kart prediction on the phone**: the phone runs the same kart integrator (a small JavaScript port of the
   driving model: steering, grip, drift, surfaces, height) on its own inputs and shows that at once, then corrects
   smoothly toward the server's answer. Other karts, items and obstacles are shown from the server, interpolated
   about 100 ms behind.
3. Hits, items and collisions are always decided by the server; the phone only predicts ordinary driving.
4. Over the Azure relay (a phone without the direct link) prediction still makes steering feel immediate; other
   karts are simply a little further behind.

A shared set of test vectors (inputs → positions) keeps the C# and JavaScript integrators in step.

## 11. Data to the phones

A per-player view (the existing `PhoneView` mechanism): own kart in full; the 12 nearest karts at 30 Hz; the rest
at 5 Hz (map only); items, obstacles and track state nearby; events. About 400–600 bytes per message, 12–18 KB/s
per phone, about 0.6 MB/s for 36 phones on the hotspot. Track JSON and models are static files from the phone
page (about 1.5–2 MB extra, loaded when the minigame is announced, with a progress bar).

Drivers on the phone: the player's own avatar in full; other drivers as a simple body with the avatar's face
texture (the full models for 36 would be too heavy).

## 12. Changes to existing code

- Core: new `ControlScheme.Drive`; `PlayerInput` already has tilt and buttons (accelerate, brake, item, talent as
  button bits; no contract change). New `JingleRally` sim + `RallyTrack` (track data, collision) + bots.
- Server: nothing new beyond registering the game; `PhoneView` already exists.
- TV (`game/`): `RallyView` (track mesh builder, karts, effects), the broadcast director and HUD, garage on the
  practice screen.
- Phone (`web/play`): landscape play screen, drive controller (gravity-vector tilt, two touch zones, two buttons),
  shared WebGL module (from `sizzle3d.js`), `rally3d.js` renderer, predictor, garage, soot/frost screen effects.
- Settings: the minigame joins the selectable list; laps and TV mode in settings. Docs, README sections and
  screenshots in both languages. Music: one new race track from the existing music pipeline.

## 13. Build order

1. **Driving core**: track data format, a grey-box version of the full circuit, kart physics with drift, jumps,
   bumping and respawn, bots, tests. Viewable on the TV with a debug top-down view.
2. **Phone drive**: landscape screen, controls, WebGL track + karts, prediction, stable horizon. Goal of this step:
   *it feels good to drive with a real phone* before anything else is added.
3. **Race rules + TV broadcast**: grid, laps, positions, finish countdown, director camera, map, standings.
4. **Cars and garage**, then **items**, then **talents** (each with bot behaviour and tests).
5. **Track life**: all moving obstacles, traps, switches, shortcuts, breaking ice, avalanche, train.
6. **Art and sound**: Blender models for cars, scenery and items; shaders; effects; engine and item sounds; music.
7. **Polish and balance**: car and item balance by simulation, 36-player performance on TV and phones, both
   languages, docs and screenshots, release.

Each step ends with something playable. Step 2 is the go/no-go point: if tilt driving on real phones does not
feel right, we adjust the control model before building the rest.

## 14. Risks and open questions

- **Phone performance and heat** with 36 karts in WebGL: mitigated by detail levels and dynamic resolution; needs
  real mid-range phones to confirm.
- **Latency** on the relay path; prediction should cover it, to be confirmed with real phones.
- **Sign-in popup limits**: motion sensors and WebGL work there today (Glide, Sizzle); landscape is drawn by us, so
  no orientation lock is needed.
- **Motion-sensor quirks** between phones (axis signs, iOS permission): one calibration tap ("hold the phone level,
  tap") in the garage.
- **Scale of the work**: this is much larger than any existing minigame (comparable to all four together).

Decisions (all taken, recommendations accepted):

1. **TV view**: broadcast director (split screen automatically for 1-4 players, setting available).
2. **Talents**: free choice in the garage, default from the avatar's style.
3. **Track**: one track with mirrored and night variants for the first release.
4. **Name**: Jingle Rally 叮噹飆車.
5. **Commentator**: lobby language only; the racing minigame is postponed until its lines are ready or it is the only
   one left (§15).
## 15. Live commentator (idea, voice test in progress)

A dramatic race commentator on the TV: speech models render a large bank of lines **ahead of time**; the game picks
and times them live from the race events (lead changes, fights, hits, shortcuts, jumps, last lap, photo finish, ...)
through a small "excitement" director that chooses the tone (calm / building / shouting) and never talks over itself.
Subtitles on the TV. No speech model runs during play (the GPU belongs to rendering; ROCm jobs can fail silently).

- **One language per game**: the lobby's language decides the commentator's language, so only that language is used
  for lines and names (no both-language banks per game; both banks ship, one is used).
- **Player names**: most lines are generic ("the leader", "the red kart") and ship ready-made. Name lines (about 6
  templates per player) are rendered **in the lobby, in the lobby language only**, once names are set, and cached;
  generic lines cover until they are ready.
- Optional second voice (colour commentator) for banter.
- First step: a Traditional Chinese voice test of the models already on this host (BreezyVoice, CosyVoice 3,
  VoxCPM2): about 24 lines in three intensities, name lines and one two-voice exchange, with speed, ASR round-trip
  accuracy and licence notes. The same commentator could later call Bumper Bash and Trapdoor Twirl moments.
- **When name lines are rendered** (decision pending the voice test's speed numbers): rendering starts as soon as
  names are set (lobby, then through the first minigames) as a low-priority background job. **Rule (decided)**: the
  racing minigame is **postponed until all its lines are ready, or until it is the only minigame yet to be played**.
  In practice: when racing comes up in the (random) order and the lines are not all ready, it is swapped with the
  next non-racing round; if no other minigame remains (a one-round game, racing as the only chosen minigame, or the
  last round), it plays right then with the generic lines only. The order stays random otherwise. Renames and late
  joiners are queued the same way; a late joiner or rename after racing started just uses generic lines until
  their lines are ready. Rendering during play should be on the CPU (limited threads, low priority) unless the GPU
  proves safe next to the game; every clip is checked by an ASR round-trip, a bad one falls back to a generic line.

## 16. Companion mode

A balloon-battle minigame with the same karts, cars, talents, controls and phone view is planned in
[BATTLE_PLAN.md](BATTLE_PLAN.md) (Jingle Pop 叮噹爆爆樂): three balloons per kart in a closed arena, last kart standing,
knocked-out players return as wind-up gremlins.

## 17. Whole-game broadcast

The commentator idea is extended to the whole game (two live hosts, banter, a reacting crowd, live-written and
live-spoken lines on a GPU server with this section as the fallback) in [BROADCAST_PLAN.md](BROADCAST_PLAN.md).
