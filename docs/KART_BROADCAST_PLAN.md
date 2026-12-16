# Jingle Rally, Jingle Pop and the Live Broadcast: one plan

Status: **plan; kart steps 1 to 3 built; Jingle Rally items built (18 items, docs/RALLY.md "Items", replacing the twelve of §1.4); Jingle Pop core built (sim, items, hazards, bots, Snow Globe arena, docs/POP.md; phone and TV helpers still to do); broadcast highlight layer (live shots, instant replay, reel, review lines) built for Rally, see docs/BROADCAST_HIGHLIGHTS.md**. This file merges the three earlier plans (racing, balloon battle, broadcast).
The racing and battle parts are **approved** (all recommendations accepted). The broadcast part is **proposed**: its
the banter and research evaluation is done (§4.2); what is left is a listening test and a few open items.

| Part | What it covers |
|---|---|
| 1. Shared kart foundation | controls, cars, talents, items, physics, responsiveness, phone data |
| 2. Jingle Rally 叮噹飆車 | the racing minigame: screens, rules, the Toyland Circuit |
| 3. Jingle Pop 叮噹爆爆樂 | the balloon-battle minigame: rules, battle items, the Snow Globe arena |
| 4. Live Broadcast 現場轉播 | two live hosts and a crowd for the whole game |
| 5. Building it | code changes, one build order, risks, decisions |

Everything is Christmas-themed like the rest of Party Elephant, with our own names, tracks, items and art.

## Part 1: Shared kart foundation

Used by both kart minigames (Parts 2 and 3). Where Jingle Pop differs, Part 3 says so.

### 1.1 Controls (phone)

The phone is held **sideways (landscape)**. The sign-in popup cannot lock orientation, so the play screen is simply
drawn rotated; a "turn your phone sideways" card with a picture shows first.

| Input | Action |
|---|---|
| Tilt the phone like a steering wheel | Steer. Read from the gravity vector in the screen plane, so it works at any pitch. Dead zone 2°, full lock at 25° (35° until 2026-12-16), adjustable sensitivity (3 steps: 35°, 25°, 20°). |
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

### 1.2 Cars (six)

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

### 1.3 Driver talents (six, one charge per lap)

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

### 1.4 Items (two slots)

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

### 1.5 Physics (semi-realistic arcade)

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

### 1.6 Responsiveness (the main technical risk)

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

### 1.7 Data to the phones

A per-player view (the existing `PhoneView` mechanism): own kart in full; the 12 nearest karts at 30 Hz; the rest
at 5 Hz (map only); items, obstacles and track state nearby; events. About 400–600 bytes per message, 12–18 KB/s
per phone, about 0.6 MB/s for 36 phones on the hotspot. Track JSON and models are static files from the phone
page (about 1.5–2 MB extra, loaded when the minigame is announced, with a progress bar).

Drivers on the phone: the player's own avatar in full; other drivers as a simple body with the avatar's face
texture (the full models for 36 would be too heavy).

## Part 2: Jingle Rally 叮噹飆車 (racing)

A kart-racing minigame for 1–36 players in the style of arcade beach-buggy racers: mechanics only, with our own
name, track, cars, talents, items and art (Christmas toy-world theme, same look as the rest of Party Elephant).

### 2.1 The idea in one paragraph

Everyone races three laps of a toy-world Christmas circuit. **Each phone shows the 3D chase-camera view behind its
own kart** and is the steering wheel: hold it sideways and tilt to steer. The **TV becomes the race broadcast**: a
director camera that cuts between the leaders, the fights and a helicopter view, with a live map and standings.
Players pick a **car** (six, each with strengths and weaknesses) and a **driver talent** (six signature abilities,
one use per lap), collect **items** into two slots from gift boxes on the track, and fight through a track full of
moving obstacles, traps, switchable routes and risky shortcuts.

### 2.2 Screens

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

### 2.3 Rules

- 3 laps (setting: 2–5), lap ≈ 45–55 s. Grid order = reverse of the current overall ranking (leaders start at the
  back); first minigame: random.
- First 5 seconds: karts pass through each other (36 on one grid), then bumping is on.
- **Finish**: when the first player finishes, a 30-second countdown starts; then the race ends. Ranking: finishers
  by time, the rest by distance covered. Scoring is the usual "players beaten".
- Falling off, into water or into a hole: a balloon-elf carries the kart back to the track at the last checkpoint
  (costs about 2.5 s).
- Catch-up: item boxes give stronger items further back (table in §1.4); no speed rubber-banding for humans. Bots
  use mild speed rubber-banding by skill level.
- Quitting / disconnect: the kart becomes a ghost and stops; standard pause rules apply.

### 2.4 The track: "Toyland Circuit" 玩具國賽道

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

## Part 3: Jingle Pop 叮噹爆爆樂 (balloon battle)

Same karts, cars, driver talents, tilt controls, phone chase camera and physics as Part 1. A separate minigame in
the list, playable once the racing core exists. Mechanics only: our own name, arena, items and art.

### 3.1 What the original mode does (study notes)

Balloon Battle changed a lot between Mario Kart games; the useful ideas, by game:

| Game | Rule worth knowing |
|---|---|
| Super Mario Kart, 64 | 3 balloons each; an item hit (64: also falling off or a hard crash) loses one; last driver standing wins |
| 64, Super Circuit | Knocked-out players come back as small **bomb karts** that explode on a survivor, so nobody just watches |
| Double Dash | A boosted bump (mushroom, star) **steals** a balloon from the rival |
| DS | Spare balloons can be **re-inflated** while driving slowly: a risk/reward pause |
| Wii, 7, 8 Deluxe | Timed (2–3 min), **points per pop**; at zero balloons you respawn (8 Deluxe: with 3, and your points are halved); 1.5 s of invincibility after a hit; teams or free-for-all |
| Tour | Knocked-out players ride a **lift around the rim** and keep throwing items in |
| World | Timed elimination: out means out, the match ends on time or with one left |

Arenas are small enclosed spaces rather than circuits (some change during the match); the item pool differs from
races (no position-based comeback items; a hop item that only exists in battle).

Two families of rules, then: **last one standing** (tense, but early losers wait) and **timed points** (everyone
plays, but less drama). The plan below takes the drama of the first and fixes its waiting problem with the
bomb-kart idea, which also suits 36 players and our "players beaten" scoring.

### 3.2 The idea in one paragraph

Everyone drives their racing kart into a closed arena with **three balloons tied to the back**. Pop the others'
balloons with items, rams and the arena itself; lose all three and you are knocked out of the kart fight — but you
come straight back as a **wind-up gremlin**, a tiny clockwork bomb toy that scurries after the survivors and bursts
against them. The arena shrinks in stages. The last kart with a balloon wins; everyone else ranks by how long they
lasted.

### 3.3 Rules

- **Balloons**: 3 each, in the player's slot colour, visible above your own kart in the phone's chase view (you can
  always see how many you have left). Maximum 4 (see Spare Balloon).
- **What pops one**: an item hit (snowball, robin, bomb blast, firecrackers, holly); crashing into a fruitcake brick;
  an arena hazard (train, rolling snowball, the cocoa flood); falling out of the arena. Plain bumping never pops
  anything: it only shoves.
- **Steals**: a **boosted ram** (Cocoa Turbo, drift boost of the top tier, Sugar Rush, Tow Hook slingshot) or
  **landing on a rival** from a hop takes one balloon from them and ties it to your kart (if you already have the
  maximum it just pops).
- **After a hit**: 1.5 s of blinking invulnerability; the kart spins briefly but keeps its items.
- **Knocked out** (no balloons): ranked at that moment (same instant = tie), then back in 2 s as a **gremlin**:
  small, fast, fragile, no items. A gremlin that touches a kart **bursts**: the kart loses a balloon and is shoved;
  the gremlin respawns at the rim 4 s later. Karts can destroy gremlins with any item or a boosted ram (the
  gremlin then waits 6 s). Each gremlin has a fizzing-fuse sound and a marker, so survivors hear them coming.
- **Shrinking arena**: at fixed times the outer zones close (gates shut, hot cocoa rises); anyone left in a closed
  zone loses a balloon every 3 s. Final zone: the centre.
- **End**: one kart left, or the time limit (3:30; setting 2–5 min). Ranking: survivors by balloons left, then by
  balloons popped; then the knocked-out players in reverse order of elimination (later = better); ties among them
  share the place. Scoring is the usual "players beaten".
- **Start**: karts spawn around the rim facing inward; 4 seconds with no hits and karts passing through each other.
- **Teams** (setting, off by default): 2–4 teams by balloon colour; no friendly fire; the last team with a kart
  wins; a team's gremlins hunt the other teams.

Why elimination plus gremlins rather than timed points: it gives a clear winner and a rising finale, the ranking
falls out naturally for any player count, and nobody sits out. (The points variant stays possible as a setting if
the first play tests say otherwise: see the decisions in Part 5.)

### 3.4 Controls and phone view

Same as racing: phone sideways, **tilt to steer** with the horizon held level, right half accelerate, left half
brake/reverse, drift with both, item button, talent button. Additions for an arena, where awareness matters more
than a racing line:

- **Target assist**: the rival nearest the centre of your view within 40 m gets a ring; forward items lean toward
  them. Hold the item button and tilt the phone back to throw behind.
- **Radar** (bottom centre): rivals near you as dots coloured by balloon count; gremlins as sparks; the closing
  zone as a red edge.
- **Warnings**: an arrow at the screen edge for an incoming robin, a gremlin behind you, a rival about to ram;
  the phone buzzes (Android) on a pop and gives three short pulses when you are down to your last balloon.
- **Quick reverse**: brake from standstill spins the kart 180° (arena driving needs fast turnarounds).
- As a gremlin: the same steering, auto-accelerate, one button: a short dash.

### 3.5 The TV

The broadcast shows the whole arena from above with every kart and its balloons, cutting to chase and duel cameras
for fights, with slow-motion replays of knock-outs in a corner box. Always visible: a strip of all players with
their balloons (greyed out with a gremlin icon when knocked out), time and zone countdown, and an event ticker
("阿斌 stole a balloon from 小艾!"). The hosts (Part 4) call steals, knock-outs, last-balloon
escapes and the final duel.

### 3.6 Cars and talents in battle

Cars keep their racing stats; in an arena they read differently:

- **Snowplow / Big Stocking** (heavy): win every shove and are hard to push into hazards, but are big targets and
  slow to turn round.
- **Gingersnap / Wind-Up** (light, agile): dodge and turn on the spot, but get shoved around and bounced into the
  cocoa.
- **Comet Sled** (fast): the best rammer in the open, hopeless in the tight parts.

Talents recharge every 40 s instead of once per lap, and some change shape:

| Talent | In battle |
|---|---|
| Sugar Rush | 3 s boost with a frosting trail; the boost counts as a ram (steals a balloon) |
| Group Hug | Rivals within 12 m are love-struck for 2 s (drawn toward you, cannot use items) |
| Cool Line → **Ice Rink** | Freezes a 15 m patch around you for 6 s: you grip, everyone else slides |
| Tow Hook | Hooks the targeted rival (40 m), reels you in for a slingshot ram |
| Soot Cloud | Soot on the phone screens of every rival within 30 m (wipe it off, or wait 4 s) |
| Switcheroo | Swap places and items with the targeted rival (not balloons) |

### 3.7 Items for battle

Two slots as in racing. Boxes are spread over the arena and respawn after 6 s. No position exists in an arena, so
the odds follow **balloon count** instead: players on their last balloon get the strongest items.

Kept from racing: **Cocoa Turbo** (a ram steals), **Snowball**, **Robin** (homes on the ringed target, or the
nearest rival), **Present Bomb**, **Eggnog Slick**, **Fruitcake**, **Bauble Shield**, **Mirror Star**,
**Jack-in-the-Box** (the hop; landing on a rival steals a balloon).

Changed: **Snowball** usually comes as **three orbiting snowballs** (they also block one hit each while they
circle). **Triple Cocoa** is a single item with three charges.

Removed: **Blizzard** and **Shooting Star** (both are race catch-up items).

New for this mode:

| Item | Effect |
|---|---|
| **Holly Wreath** 冬青刺環 | Thorns around your kart for 6 s: anyone who touches you loses a balloon (and gremlins pop harmlessly) |
| **Spare Balloon** 備用氣球 | Ties one more balloon to your kart (up to 4). You must slow to walking pace for 1.5 s to inflate it: a moment of real danger |
| **Firecrackers** 鞭炮串 | A string of crackers dropped behind you that goes off down its length: pops a balloon of anyone crossing it in the next 5 s |
| **Mistletoe Magnet** 槲寄生磁鐵 | Yanks the item out of the nearest rival's slot into yours and pulls loose item boxes toward you for 5 s |
| **Wind-Up Key** 發條鑰匙 | Rewinds every gremlin within 25 m into a harmless spinning toy for 5 s (only appears once gremlins exist) |
| **Snow Cannon** 雪花大砲 | Lobs a big snowball in an arc over walls and levels; it rolls on after landing and pops whoever it flattens |

### 3.8 The arena: "The Snow Globe" 雪花球競技場

The fight happens **inside a giant snow globe** on a mantelpiece: a round world under a glass dome, with the
living room looming outside. It is built in rings so it fits any party: 1–8 players use the core, 9–20 add the
middle ring, 21–36 the full globe; during the match the rings close from the outside in.

- **Centre: the Carousel.** A slowly turning merry-go-round platform with item boxes on it; its poles block
  snowballs; riding it changes your heading without steering.
- **The Frozen Pond** around it: open ice for drifting duels. Plates crack under traffic and break into holes
  (fall in: lose a balloon and get lifted back).
- **Gingerbread Fort** (middle ring, north): two storeys with ramps, a bridge and battlements. From the top you
  can drop onto rivals (a steal) or lob the Snow Cannon; the bridge has no railing.
- **Present Maze** (middle ring, south): a maze of gift boxes. Some walls are cardboard: a boost smashes through,
  leaving a new door for everyone.
- **Toy Train Loop**: the train circles between the middle and outer rings through two tunnels; a hit costs a
  balloon. Its level-crossing arms can be triggered by a switch plate to trap pursuers.
- **Toy Factory** (outer ring, east): conveyor belts that carry karts sideways, stamping presses that flatten the
  slow, and a chute that fires karts back toward the centre.
- **Drum Field** (outer ring, west): toy drums as trampolines: bounce to the upper ledges or over a fight; a hop
  onto a rival from a drum bounce is the classiest steal in the game.
- **The Shake**: twice per match a giant hand shakes the globe: 5 seconds of low gravity and whirling snow (long
  floaty jumps, low grip), all item boxes respawn at once, and loose karts tumble toward the middle.
- **Closing**: hot cocoa floods the outer ring first (the factory and drum field sink), then the middle ring's
  gates shut; the final fight is on the pond and the carousel.

Like the race track, the arena is one data file from which the server's collision and both renderers are built.

## Part 4: Live Broadcast 現場轉播

Two hosts who talk from the moment the TV screen opens until the last podium, plus a reacting crowd, for the
**whole game** (all minigames and the gift mode). Numbers come from the voice and language-model tests of December
2026 (clips and reports under `.local/voice_test/`, not in the repository). Nobody has listened to the live-chain
audio yet.

### 4.1 The idea in one paragraph

The party should feel like a live sports show on TV. Two hosts greet the room before anyone joins, welcome each
player by name, call the action in every minigame, fill quiet stretches with strategy talk, running jokes and
callbacks, and carry the winner and podium moments. A crowd cheers, gasps and boos with the action. The hosts' lines
are **written live** by a language model from facts the game supplies, and **spoken live** by a streaming speech
model, both on a GPU server on the local network. When that server is not reachable the game falls back to
pre-rendered lines and keeps the crowd, so the party never depends on it.

### 4.2 What was measured

| Piece | Result | Where |
|---|---|---|
| Speech: **Qwen3-TTS 1.7B VoiceDesign, streaming (chosen)** | first audio 26 ms, RTF 0.13 / 0.16 / 0.19 with 1 / 4 / 8 simultaneous streams, about 8.3 GB; toneless CER 4.8% (name lines 10.4%) | aiml03 (RTX 6000 Ada), vLLM-Omni 0.34 |
| Speech: VoxCPM2 (replaced, see the bake-off below) | first audio 130 ms, RTF 0.77 (1.53 with 8 streams), about 3 streams per GPU, 6.6 GB | aiml03 |
| Text: Qwen3-4B | first clause 0.31 s, full line 0.75 s; facts correct on 70% of lines, 49% pass every check | aiml03 |
| Event to first audio (Qwen3-4B, then VoxCPM2) | median 0.45 s, p95 0.55 s | aiml03, beside its other services |
| Text: diffusiongemma | 1.15 s per line, no streaming, facts 95%, often garbled | dgx02 |
| Text: gemma4:31b | 2.2 s per line, fluent, facts 83% (12 lines) | aiml03, another team's service |
| Either model on the game laptop | 2.8 to 4.1 s per line, speech RTF 2.1 to 2.3 | Radeon 8060S; **not usable live** |

Not yet tested: long banter lines and two alternating voices with Qwen3-TTS, whether one designed voice stays the same
voice from line to line (§4.9), ASR on live-chain audio. The user listened to the bake-off and found Qwen3-TTS 1.7B
the best and most emotional; the Qwen3-4B text numbers above were measured with VoxCPM2 as the speech stage and
will be re-measured with Qwen3-TTS. VoxCPM2 rushed and mispronounced short shouted name lines (18% toneless
error) in the earlier test.

**Speech bake-off (aiml03, one RTX 6000 Ada, ASR read-back and pitch measurements, then listened to by the user):**

| Model | First audio | RTF with 1 / 4 / 8 streams | Toneless CER | Emotion control | Verdict |
|---|---|---|---|---|---|
| **Qwen3-TTS 1.7B VoiceDesign** | 26 ms | 0.13 / 0.16 / 0.19 | 4.8% | voice and delivery described in text | **chosen** (best by ear) |
| Qwen3-TTS 0.6B CustomVoice | 22 ms | 0.10 / 0.12 / 0.15 | 5.7% | barely changes (preset voices) | no |
| VoxCPM2 | 130 ms | 0.77 / 1.22 / 1.53 | 8.1% | style string in parentheses | replaced |
| CosyVoice3-0.5B | 472 ms (over 1 s at 4 streams) | 0.28 / 0.52 / 0.58 | 2.7% | none that works on this stack | no |
| IndexTTS-2 | 1.26 s, no streaming | 0.47 / 0.71 / 1.03 | 1.2% | works (`emo_text`), 3 to 4 s per line | possible for pre-rendered lines |
| MOSS-TTS-Realtime | 1.17 s | 0.97 / 3.47 / 7.06 | 1.8% | reference clip only | no |
| Fish S2-Pro | did not run on this stack | | | | unranked |

Files: `.local/voice_test/bakeoff/bakeoff.html` and `.local/voice_test/broadcast_eval/excited/excited.html`. The
VoxCPM2 excitement recipes (style string plus 哇！ or 來了來了！ prefix, cfg 2 to 3) stay on record as the fallback
if Qwen3-TTS does not hold up in the live-chain test.

**Two-GPU split (aiml03, Qwen3-4B text then VoxCPM2 speech, 12 events x 2 reps, median / p95 event to first audio):**

| Layout | Concurrency 1 | Concurrency 3 |
|---|---|---|
| Both on GPU0, beside zonos2 | 1.46 s / 1.88 s | not run (memory) |
| Text on GPU1, speech on GPU0 | 1.54 s / 2.33 s | not run |
| **Text on GPU0, speech on GPU1** | **0.45 s / 0.74 s** | 1.07 s / 2.35 s |

The gain comes from keeping speech off zonos2's GPU (speech first chunk 1.0 s there, 0.135 s elsewhere), not from
where the text model sits. A streaming ollama (llama.cpp) text server was no better than plain HF transformers (and
stalled for 10 s at concurrency 3). Three speech workers need about 20 GB, so they did not fit beside gemma4:31b on
GPU1. Another process reloaded gemma about a minute after it was unloaded (not the test; requester unknown), so a
party cannot count on keeping the other team's model off a GPU.

**Banter writers (20 synthetic situations, Taiwanese-slang prompt, LLM judge Opus 5.5 at low effort; rule pass /
rules and judge pass / invented facts of 20):**

| Model | TTFT / first line / total (s) | Pass | Invented | Cost per party |
|---|---|---|---|---|
| gpt-6-luna, effort low | 1.9 / 2.4 / 3.9 | 100% / 90% | 3 | not available through the access |
| gpt-6-luna, none | 2.1 / 2.6 / 3.9 | 100% / 75% | 2 | not available |
| Haiku 5.5, effort low | 2.2 / 2.4 / 2.8 | 85% / 35% | 14 | about $0.15 |
| Haiku 5.5, thinking off | 2.2 / 2.4 / 3.1 | 70% / 40% | 16 | about $0.10 |
| gemma4:31b (local) | 1.6 / 2.2 / 3.6 | 75% / 45% | 9 | free |
| Qwen3-4B (local) | 0.06 / 0.7 / 2.6 | 10% / 0% | 17 | free (breaks under the slang prompt) |

Humor scored only 2.1 to 2.6 of 5 for every model by the AI judge, but the user judged the written lines
themselves and found them okay: "could be funnier, but passable". The judge is therefore stricter than the audience
that matters; do not spend effort on joke seeds yet. The cloud latencies include
the loopback gateway. The slang prompt raised Taiwanese-ness for every model.

**Research with built-in web search (Taipei, 2026-12-07):** Haiku 5.5 thinking off with web search took 12 to 14 s
for about $0.05 per run, with verified URLs and a clean tone filter. gpt-6-luna low took 45 to 56 s. Haiku at low
effort with the newer search tool failed twice, and luna with no reasoning once looped for 842 s and 65 searches, so
those two are out. The judge still flagged 4 to 7 items per run as stale or doubtful: a verification pass is needed
before anything is read on air.

**Research built and run for real (2026-12-13, Hsinchu, through the configured Anthropic slot, Haiku 5.5, thinking off):** the newer
`web_search_20260209` tool answered HTTP 200 with every search an `invalid_tool_input` error (the model tried to call it from code), so the plain
`web_search_20250305` tool is the default and the other is the fallback. One full run (search, then verification) took 19 s for about $0.12 at list
price (two requests with 5 and 4 searches): 10 candidates, 2 dropped by the code (an exact date, an event that had ended), 8 sent to the checker,
4 confirmed. The checker dropped the weather items (no source could confirm them) and a market whose hours and dates disagreed with the official page.

### 4.3 The hosts

- **Play-by-play host** (lead voice): calls what is happening now. Fast, short lines, rising intensity.
- **Colour host** (second voice): reacts, explains, jokes, remembers. Longer, calmer lines.
- Fixed personas with names, a catchphrase or two each, and a relationship (friendly teasing). Written once in the
  system prompt, in both languages. **One language per game**, decided by the lobby language, for lines and names alike.
- Voices: synthetic voices only (no real person is cloned), **picked per host in the host menu from a catalogue**
  (§4.9). Defaults, **picked by listening**: the play-by-play host is 熱血少年 with the Taiwan-accent wording b2
  (a young, energetic male: 道地的台灣腔國語、不捲舌、語調柔和、尾音輕軟, plus a fast-pace phrase); the colour host is
  **爽朗大姐** (a hearty, quick-to-laugh woman around forty). The mature-sounding 成熟姐姐 was dropped as the default:
  it, and most other catalogue voices, spoke too slowly or sounded too laid back for a party. Subtitles on the TV for every spoken line, with
  the speaker's name, so a mispronounced name is still readable.
- **Voice of the hosts (decided)**: casual, internet-savvy and playful, like friends commentating a game night. Slang
  and internet speak are encouraged. For zh-TW the audience is Taiwanese, so the hosts use **Taiwanese slang and
  Taiwan internet culture** (PTT and Dcard style, Taiwanese Mandarin phrasing, but all in Mandarin that reads naturally aloud)
  and not mainland or Hong Kong wording; English games use casual internet English. The persona prompts carry a
  small, curated slang list per language (maintained by hand, with examples of use), and the writer is told to use
  slang naturally and sparingly, not in every line.
- **Slang and the speech model**: slang has to be speakable. The writer is told to write slang in the characters the
  speech model reads correctly (for example 讚 or 超猛, not "666" or "XD"), and any slang the voice mispronounces
  goes onto a respell list (a written form that sounds right, shown in the subtitle in its normal form). The
  listening test checks a sample of slang lines before the list is frozen.
- **Slang and kindness**: slang is for energy, not for insults. The gentle-only rule (§4.8) still applies, and the
  blocklist covers slurs, vulgar words and mocking terms, including their slang spellings.
- **No Hokkien-only slang (decided)**: the writer avoids slang that only makes sense when pronounced in Taiwanese
  Hokkien (for example 凍未條, written as Mandarin characters for a Hokkien sound), because the speech model cannot be
  expected to mix Hokkien with Mandarin. Only slang that a Mandarin reader says correctly is allowed. The validator
  carries a blocklist of Hokkien-sound spellings (starting with 凍未條, and extended from the listening test).
- **No English mixed into Chinese (decided)**: zh-TW lines stay in Chinese, except for terminology and names (a
  product or game term, a proper name); no casual English words or letter slang (no "again", "cool", "GG"). The
  validator's allowed list of Latin letters (§4.8) is limited to those terms and names; English games stay in English.
- Family-friendly at all times; the tone is warm. The hosts tease, they never mock.
- **The evaluation's own slang list broke the rule**: of 240 test exchanges, 38 broke one of the two rules (34 Hokkien
  spellings, 5 with Latin letters, 1 with digits; Qwen3-4B 18, gemma4:31b 6, Haiku 12, gpt-6-luna 2). All 34 Hokkien
  hits came from the +slang prompt, whose list held 凍未條, 母湯 and 好家在. The production slang list must be
  rewritten without Hokkien-sound words before any more tests (母湯 and 好家在 are widely read as plain Mandarin slang and are allowed, decided; the list rewritten for the second test drops 凍未條 and the "台語味" wording).

### 4.4 Three layers of talk

| Layer | Examples | Deadline | Model |
|---|---|---|---|
| **A. Play-by-play** | overtake, crash, balloon pop, trapdoor drop, last-second save | first audio within about 0.5 s of the event | Qwen3-4B (tested) |
| **B. Banter** | greetings, welcome a player, strategy tips, misfortune recaps, jokes, hand-offs between hosts | written 3 to 10 s ahead and queued | gpt-6-luna at low effort (§4.2); gemma4:31b offline |
| **C. Research** | local Christmas news, weather, the date, this group's history | minutes, before and during the lobby | Haiku 5.5 with web search, plus a verification pass (§4.2) |

Layer B is the bulk of the airtime and is not latency-critical: the director asks for the next exchange while the
current one is still being spoken. Layer A interrupts it.

### 4.5 The director (in the game, on the laptop)

A small state machine in the TV game decides what is said and when. No model decides timing.

- **Priority**: A over B. A significant event cuts banter at the next clause boundary, with a short interruption
  phrase from a pre-rendered set ("等等！", "Hold on!") so the cut sounds intended.
- **Staleness**: every requested line carries the game tick it was written for. A layer-A line that would start more
  than about 1.5 s after its event is dropped. Lines are never queued behind each other in layer A.
- **Excitement level** (0 to 1): computed from the sims (gaps closing, lead changes, time left, eliminations). It
  picks the tone tag sent to the speech model, the layer mix (high excitement means only A) and the crowd level.
- **Dead air**: after about 4 s of silence with nothing significant, the director requests banter. A short silence
  is fine; constant talk is tiring, so a talk budget caps speech at roughly 60 to 70% of the time.
  *Built (2026-12-15, pacing for every minigame and the framing between them):* the budget is now under half the time
  (calls stop at 48 % of the last 45 s, banter starts under 38 %, a key call goes on to 65 %), the rest after a burst of
  talk grows with it (0.9 of its length, 3.5 to 8 s), and only the big events are called one by one: key events (the
  start, the winner, a finish for first, the last-call countdown, anything scored 0.9 or more) may cut banter; major ones
  (a lead change, a big crash, a fall, an elimination, the first final lap, a strong good play) wait for a free moment
  and are dropped when stale, at most one per 10 s, a kind once per 18 s, the same kind and player once per 30 s;
  routine ones (passes in the pack, hits, item uses, boosts) are counted and summed up now and then (`*.summary`, one per
  45 s at most). When several events compete only the best is called. Without a writer the hosts' own exchanges fill
  the quiet stretches (`BanterPool`: a tip asked and answered, a joke, chat about the game; standings chat between
  rounds). Measured with `--commentary-stats` (docs/ARCHITECTURE.md §5).
- **Memory**: a rolling list of topics, jokes and facts already used in this party, sent with every banter request
  and enforced by the validator (no repeated joke, no repeated fact within a set time).
- **Turn-taking**: banter is requested as a 2 to 4 line exchange with speaker labels; each line is spoken by its
  host's voice. A layer-A line is always the play-by-play host, optionally followed by a one-clause reaction from the
  colour host. *Changed 2026-12-15 (equal turns):* either host calls an event, the one with less airtime so far
  (`Airtime.Lead`: seconds plus one per line, the other host when within 1.5 s), and the other one answers (reactions,
  reviews); banter exchanges and moments are opened by the host whose turn it is, so both hosts get about the same time
  and the same number of lines.
- **Never blocks the game**: speech is decoration. Round timers, countdowns and results never wait for a line.

### 4.6 Moments

| Moment | What the hosts do | Facts they get |
|---|---|---|
| TV screen open, nobody joined | greet the room, the date and place, a piece of Christmas news, what tonight's games are, how to join | research sheet, lobby settings, join instructions |
| A player joins | welcome by name; a line on their record if they have one; a gentle remark on the name or avatar | name, avatar style (cute/cool/evil), player history |
| Lobby fills up | rivalries from history, predictions, a countdown to the first game | roster, history, round list |
| Before a minigame | what the game is, who is good at it, one thing to watch | rules summary, history, standings |
| During, significant action | play-by-play (layer A) | event feed |
| During, a good use of an item or talent (Pop; Rally talents later) | play-by-play names the player and the item (`play.*`), the colour host may review it; a wasted throw is teased lightly now and then | `PlayJudge` from the event feed and kart positions (BROADCAST_HIGHLIGHTS.md "Good plays") |
| During, quiet | a strategy one player could use now, a recap of someone's recent bad luck, a running joke | "story so far" per player, standings |
| Round result | winner call, a surprise or comeback, the standings change | results, deltas |
| Gift mode (white elephant) | announce the picker, react to steals, tease the stolen-from player gently | gift-mode state |
| Final podium | third, second, first with a build-up; a closing thank-you and sign-off | final standings, the night's highlights list |

### 4.7 What the game must supply

1. **Event feed** from every sim (the four current minigames, then Jingle Rally and Jingle Pop): typed events with
   tick, actors, before/after positions, items and place, plus a significance score so the director can filter.
   **Values in the lobby language** (Chinese item and place names for zh-TW): English values leaked into 4B lines.
2. **Story so far** per player: a few maintained facts ("was first, hit twice in the last lap, now fifth"), updated
   by the game, not by a model.
3. **Highlights list** for the night: the director records the biggest moments for the podium talk.
4. **Player history store** on the laptop (new): per player name, games played, wins, podiums, best results,
   favourite avatar, last seen. Local file only. Names match exactly; a host-menu button clears the history.
5. **Research sheet** (layer C): built on the laptop, which has the internet link (the GPU server has none).
   - Location: see "Party setup" below (a city the host sets; no GPS and no IP lookup needed).
   - Web search for a handful of light seasonal topics for that place and date; a summariser turns the results into
     6 to 10 short, sourced facts. **Player names are never sent to a search engine or any outside service.**
   - A tone filter drops anything about deaths, disasters, crime, politics or illness. With no internet the sheet
     holds only the date, the season and evergreen trivia shipped with the game.
6. **Party setup** (asked before live commentary starts): a short host-menu step, shown the first time the broadcast
   is switched on and editable at any time in the lobby settings. It is remembered between parties.
   - **City** (for example 新竹): used by the greeting, the weather and seasonal chat, and the research search. It is
     never defaulted to a place: a default taken from the OS region is only offered as a suggestion, because a wrong
     city read out on air is worse than none. Left empty, the hosts simply do not mention a place.
   - **Group or company name** (optional, for example a company, a school or "the family"): the hosts greet the group
     by it ("歡迎來到某某公司的聖誕派對") and can use it in the sign-off. Left empty, they say "大家".
   - **Both** go into the facts the writer is given (so every line that mentions a place or group takes it from
     there and nowhere else), into the validator's allowed words, and, for the city only, into research. The group
     name is not sent to any search. Spelling for the speech model: a hint field for a name that is read wrongly.
   - **Tone**: a group name gets the same gentle-only rule as player names (§4.8): no jokes about what the
     company does, its size or its people.

### 4.8 Writing and checking lines

- **Prompts**: one system prompt per host persona and language, a compact JSON of facts, the memory list, the line
  budget (layer A: 8 to 15 words; layer B: up to about 25 words per line).
- **Validator** (code, on the laptop, before anything is spoken):
  - names only from the roster, written exactly;
  - no Latin letters or digits in zh-TW lines, except a short allowed list the voice reads well (and the reverse rule in English);
  - length in budget; no pronoun where the actor is unclear;
  - claim words (crash, win, steal, drift, finish, ...) must be backed by an event; items and places only from the
    facts; actor and target not swapped;
  - a blocklist for unkind words; no joke repeated from memory.
- **On failure**: layer A falls back to a pre-rendered or template line for that event type. Layer B drops the line
  and asks again; banter is never time-critical.
- **Name and avatar jokes** (the riskiest part): gentle only. Allowed: rhymes, puns on the sound, compliments,
  playful predictions. Not allowed: appearance, age, body, family, ethnicity, anything about the meaning of a real
  name that could sting. A host-menu switch "Hosts joke about names" (default on, recommended to decide) and a
  per-player mute for teasing.
- **Simple events keep templates**: start, finish, countdowns and the winner call are too important to risk; they
  use checked template lines with the name filled in. The model handles the nuanced and the conversational.

### 4.9 Speech

- **Qwen3-TTS 1.7B VoiceDesign** streaming on the GPU server (decided, replacing VoxCPM2): each host is one voice;
  lines are sent clause by clause so audio starts while the rest is still being written. First audio is about 26 ms
  and 8 simultaneous streams still run at RTF 0.19, so the old limit of 2 to 3 streams no longer applies; the
  budget is the two hosts plus the sample button (below), about 8 GB.
- **A voice is a text description** (VoiceDesign): who the speaker is, age, pitch, pace and manner, in the speech
  model's own language. **Excitement is part of the same description**: the director's excitement level (§4.5)
  picks one of a few delivery phrases per host (calm, lively, shouting, dramatic) that are appended to the voice
  description, so the same voice gets louder and higher without changing who it is. The user judged the Qwen3-TTS
  excited clips the most emotional of all models tried; the phrases are tuned by ear.
- **Same voice every line (to test first)**: a designed voice may drift between requests. The test is to render 20
  lines with one description and compare them by ear and by pitch. If they drift, the fix is to render one reference
  clip per host from the description and use Qwen3-TTS's clone mode with it for every line (still a synthetic voice).
- **Voice catalogue (host menu)**: about 8 voices per host seat, each a name, a one-line label in both languages and a
  voice description, shipped as data (`voices.json`). Suggested set, to be tuned by ear:
  - *Play-by-play seat*: 熱血少年 (young, bright), 球場老將 (gravelly, veteran), 活潑大哥 (friendly, upbeat),
    戲劇旁白 (deep, theatrical), 少年音 (light, fast), 電視主播 (clear, polished), 冷面笑匠 (dry, deadpan), 大聲公 (loud, booming).
  - *Colour seat*: 爽朗大姐 (hearty, loves to laugh, the default), 成熟姐姐 (mature, warm, confident), 優雅女王 (low, elegant), 知性主持 (calm, intelligent),
    爽朗大姐 (laughing, down to earth), 甜美少女 (young, sweet), 沉穩大叔 (steady, wise, male), 毒舌老師 (sharp, teasing), 溫柔奶奶 (soft, gentle).
  - Any voice may be picked for either seat, and the two seats may not hold the same voice at once.
- **Voice picker with a random sample line**: in the host menu (and the TV settings panel) each seat has a list of
  voices. Picking one, or pressing a Sample button, speaks **a fresh, short, catchy line in that voice** at once, so the
  host hears the voice, not a label. The line is chosen randomly and **stays within the game's theme** (Christmas toys
  and the four minigames): a shipped bank of about 40 short lines per language with filled slots (a minigame name,
  a toy, a prop, a cheer) is combined at random, never the same line twice in a row, 8 to 14 Chinese characters or
  about 8 words. If the writer endpoint is reachable it may instead write a new line from the same theme prompt; the
  validator (§4.8) checks it either way. The sample is spoken at the seat's current excitement style, is cancelled by
  the next pick, plays on the Commentary bus, and shows the line as a subtitle. The sample needs the server (Full
  mode); without it the picker shows the choice but cannot preview it, and Fallback mode keeps the default voices
  (the shipped bank is rendered with them).
- The chosen voices are saved in the settings (`hostVoiceA`, `hostVoiceB`), and a voice that is later removed from
  the catalogue falls back to that seat's default.
- The laptop plays the stream, shows the subtitle and mixes it over game audio (music and crowd duck under speech).
- **Pre-rendered set** (ships with the game, both languages): interruption phrases, laughs and reactions for each
  host, the template lines, and the full fallback bank (§4.12). These also cover the first seconds
  after a server hiccup.
- Name pronunciation: a name's first spoken use is checked by an ASR round trip in the lobby; a host can correct a
  name's reading (zhuyin or a spelled-out hint) in the host menu.

### 4.10 The crowd

Runs on the laptop in Godot. No model, no server; it works even in fallback mode.

- **Bed**: two or three looping crowd layers (murmur, lively, roaring) cross-faded by the excitement level.
- **One-shots**: cheer, big roar, gasp, "ooh", laugh, groan, playful boo, applause, countdown chant. Several takes
  of each, chosen at random, never the same take twice in a row.
- **Triggers** come from the event feed (overtake, crash, pop, steal, elimination, photo finish, podium steps) and
  from the hosts (a laugh after a joke line, on a tag the writer adds).
- **Boos** are for villain moments (a sneaky item, a gift steal), not for a player who is losing.
- **Mix**: the crowd ducks under speech and swells in the gaps; a limiter keeps the TV comfortable. A volume slider
  and an off switch in the host menu: the settings `commentaryOn` (default on) and `commentaryVolume` (0 to 1, default
  0.8) already exist, with a "Live commentary" row in the TV settings panel and an audio bus `Commentary` that all host
  speech must be played on. The crowd has its own volume (`crowdVolume`, default 0.8, 0 = no crowd) and bus `Crowd`;
  the `commentaryOn` switch silences both. Switched off, nothing is generated or sent (no model calls, no research).
- **Samples**: recorded crowd sounds under a licence that allows redistribution, listed in [AUDIO.md](AUDIO.md).

### 4.11 Where it runs

| Part | Host |
|---|---|
| Director, validator, event feeds, history, research, crowd, mixing, subtitles | the game laptop |
| Layer-A text model (Qwen3-4B) and Qwen3-TTS 1.7B VoiceDesign | a GPU server on the LAN (tested: aiml03) |
| Banter writer | a hosted model (gpt-6-luna) through the endpoint slots; gemma4:31b on the server as the offline option |
| Speech | a **separate GPU from zonos2** (§4.2); about 8 GB, enough for all streams of a party |

- A small **broadcast service** on the server exposes two calls: write lines (streams text) and speak (streams
  audio). The game finds it through a configured address; nothing else on the server is touched.
- The laptop needs a LAN link to the server **and** runs the phones' hotspot. Research also needs an internet
  uplink. Which adapter does which must be worked out ([NETWORK.md](NETWORK.md)).
- **Modes**, chosen automatically at start and re-checked during play:
  1. **Full**: server reachable. Live hosts and crowd.
  2. **Fallback**: no server. Pre-rendered lines (§4.12) and the crowd.
  3. **Crowd only** or **off**: host-menu choices.
- The server's GPU is shared with other teams' services. A party would hold roughly 7 to 14 GB for speech plus the
  text models for hours; that needs their owners' agreement before it is relied on.

#### Model endpoints (own settings, independent of Rushiamy)

Banter and research may use hosted models (Claude Haiku 5.5 and gpt-6-luna are being evaluated) as well as the local
GPU server. Party Elephant keeps **its own** configuration for each, in its own settings file; it never reads
another program's settings while running.

- **Three endpoint slots**, each with its own address (HTTPS, or local HTTP), model name, reasoning setting and API key:
  an Anthropic Messages endpoint, an OpenAI Responses endpoint, and the GPU server (text and speech). Each slot has
  a Test button and its own on/off switch, and the host menu chooses which slot writes banter and which does research.
- **Keys** are stored encrypted for the current Windows user (DPAPI), shown only as set/not set, never logged,
  never written into the installer, the repository or any report.
- **Seeding only**: a one-time **Import from Rushiamy** button in the host menu copies the endpoints, model names and
  keys that Rushiamy has configured (`%APPDATA%\Rushiamy\openai-model.json`) into Party Elephant's own settings,
  re-encrypting the keys. After the import the two programs are independent: editing either one changes nothing in
  the other, and Party Elephant works the same if Rushiamy is not installed. Nothing is imported unless the host
  presses the button.
- **What is sent**: banter requests carry the facts sheet (player names are needed there, so a hosted slot sends
  names to that provider; the host is fine with this, so a hosted slot is used if the evaluation shows it is the best choice);
  research requests carry only the place, the date and the topic, never a name.

### 4.12 Fallback mode: pre-rendered lines

Used when the GPU server is not reachable (and as the safety net under Full mode). This is the original commentator
idea: speech models render a bank of lines **ahead of time**; the director (§4.5) picks and times them live from the
event feed. No model runs on the laptop's GPU during play (it belongs to rendering).

- **Generic lines** ("the leader", "the red kart") and the template lines ship with the game in both languages; one
  language is used per game.
- **Name lines** (about 6 templates per player) need the players' names, so they are rendered after names are set,
  in the lobby language only, and cached. In Fallback mode that is a low-priority background job on the laptop CPU
  (the laptop is slow: VoxCPM2 ran at about twice real time on its GPU; Qwen3-TTS is not yet measured there), checked by an ASR round trip; a bad clip
  falls back to a generic line.
- **Rule (decided)**: in Fallback mode the racing minigame is **postponed until all its name lines are ready, or
  until it is the only minigame yet to be played**. When racing comes up in the random order and the lines are not
  ready, it is swapped with the next non-racing round; if no other minigame remains it plays right then with generic
  lines. Renames and late joiners are queued the same way. **In Full mode this rule does not apply**: lines are
  written and spoken live, so nothing has to be ready beforehand.
- **Voices for the shipped bank** (measured by ASR, not listened to): Fish Audio Drama 3 had the lowest error rate
  (7 to 10%) but needs 35 to 43 GB of GPU memory and has licence limits (commercial licence above about US$500k
  revenue, no hosted service, attribution); Qwen3-TTS and Ming 0.5B were next (about 8%); VoxCPM2 is the preferred
  voice by ear in the first round (14 to 17%). **Superseded**: in the later bake-off the user preferred Qwen3-TTS 1.7B
  VoiceDesign, so the bank is rendered with it, in the default voices (the shipped bank cannot follow a host's voice
  choice, so a voice other than the default is used for live lines only). The bank is rendered offline once, so speed
  does not matter there.

## Part 5: Building it

### 5.1 Changes to existing code

**Karts (Parts 1 to 3)**

- Core: new `ControlScheme.Drive`; `PlayerInput` already has tilt and buttons (accelerate, brake, item, talent as
  button bits; no contract change). New `JingleRally` sim + `RallyTrack` (track data, collision) + bots; then the
  `JinglePop` sim and arena data on the same kart code.
- Server: nothing new beyond registering the games; `PhoneView` already exists.
- TV (`game/`): `RallyView` (track mesh builder, karts, effects), the race and arena directors and HUD, garage on
  the practice screen.
- Phone (`web/play`): landscape play screen, drive controller (gravity-vector tilt, two touch zones, two buttons),
  shared WebGL module (from `sizzle3d.js`), `rally3d.js` renderer, predictor, garage, soot/frost screen effects,
  arena radar and target ring.
- Settings: both minigames join the selectable list; laps, time limit and TV mode in settings. Docs, README sections
  and screenshots in both languages. Music: new tracks from the existing music pipeline.

**Broadcast (Part 4)**

- `PartyElephant.Core`: an event feed interface for sims; the four current sims emit events, the two kart sims are
  built with it from the start.
- `game/`: director, broadcast client, subtitle strip, crowd mixer, host-menu settings (endpoints, switches), and
  the host voice picker (`voices.json` catalogue, `hostVoiceA` and `hostVoiceB` settings, the sample-line bank and its
  Sample button, §4.9).
- `PartyElephant.Server`: player history store, research job, settings.
- New: the broadcast service for the GPU server (outside the game installer).

### 5.2 Build order

Two tracks that can run side by side. The broadcast track starts on the **existing** minigames, so it does not wait
for the karts; the kart sims are written against the event feed once it exists.

| Step | Kart track | Broadcast track |
|---|---|---|
| 1 | **Driving core**: track data format, grey-box circuit, kart physics with drift, jumps, bumping and respawn, bots, tests; debug top-down view on the TV | **Listening test** of the existing clips and a few live-chain lines, by a person. Stop here if the voice is not good enough. **Banter and research test** (running): pick the writers; try a streaming text server |
| 2 | **Phone drive**: landscape screen, controls, WebGL track and karts, prediction, stable horizon. **Go/no-go**: it must feel good to drive with a real phone | **Crowd** in one minigame (Bumper Bash): bed, one-shots, ducking. Useful on its own |
| 3 | **Race rules and TV broadcast**: grid, laps, positions, finish countdown, director camera, map, standings | **Event feed and director** in the same minigame, speaking template lines only (Fallback mode end to end) |
| 4 | **Cars and garage**, then **items**, then **talents** (each with bot behaviour and tests) | **Broadcast service** on the server; layer A live in that minigame, with the validator and fallback |
| 5 | **Track life**: moving obstacles, traps, switches, shortcuts, breaking ice, avalanche, train | **Banter, lobby and podium moments**; the history store; memory |
| 6 | **Jingle Pop**: arena data and grey-box Snow Globe, arena camera and radar, spawn ring; balloons (attach, pop, steal, invulnerability, knock-out ranking, end conditions, tests) | **Research sheet** with web search and the tone filter |
| 7 | **Jingle Pop**: gremlins, closing zones, the Shake; battle items and odds by balloon count; talent changes; bots (hunt the weak, flee on one balloon, use cover, avoid the flood); arena TV view (overview, duel cams, replays, balloon strip) | Remaining current minigames and the gift mode; English |
| 8 | **Art and sound** for both: Blender models for cars, scenery, arena and items; shaders; effects; engine and item sounds; music | Event feeds and hosts for **Jingle Rally and Jingle Pop** |
| 9 | **Polish and balance**: car and item balance by simulation, 4 / 12 / 36 bots, 36-player performance on TV and phones, both languages, docs and screenshots, release | Tuning of the talk budget with real players |

**Built (broadcast step 5, banter and moments):** player history store (server, `playerhistory.json`), party setup (city, group, spelling, name jokes, first-time step), endpoint slots (`endpoints.json` in the TV data folder, DPAPI keys, one-time Rushiamy import, banter/research slot choice, Test), the banter writer (facts sheet, personas, OpenAI Responses and Anthropic Messages clients, extended validator, line queue, template fallback) and the moments (greeting, welcome, before a game, round result, gift mode, podium, sign-off). Not built: research sheet, crowd, per-player tease mute. Details in ARCHITECTURE.md.

Each kart step ends with something playable. Kart step 2 is the go/no-go point: if tilt driving on real phones does
not feel right, the control model is adjusted before the rest is built. Jingle Pop is estimated at about a third of
the racing minigame's work on top of it; the racing minigame alone is comparable to all four existing minigames
together.

### 5.3 Risks

**Karts**

- **Phone performance and heat** with 36 karts in WebGL: mitigated by detail levels and dynamic resolution; needs
  real mid-range phones to confirm.
- **Latency** on the relay path; prediction should cover it, to be confirmed with real phones.
- **Sign-in popup limits**: motion sensors and WebGL work there today (Glide, Sizzle); landscape is drawn by us, so
  no orientation lock is needed.
- **Motion-sensor quirks** between phones (axis signs, iOS permission): one calibration tap ("hold the phone level,
  tap") in the garage.
- **Scale of the work**: much larger than any existing minigame.
- **36 karts in one arena** may be chaos rather than fun: the ring scaling and the gremlin pressure are the
  answers; if play tests disagree, large parties could be split into two globes with a final.
- **Awareness on a small screen** in the arena: the radar, target ring and warnings carry this; they need a
  real-phone test.
- **Gremlin balance**: too strong and survivors cannot win, too weak and knocked-out players are bored. Tunable:
  their speed, respawn delay and how many may chase one kart.

**Broadcast**

| Risk | Handling |
|---|---|
| A wrong or unkind line is spoken to a room of guests | validator, gentle-only rules, templates for key moments, switches in the host menu |
| The voice sounds rushed or wrong, especially on names | listening test first; subtitles; name check in the lobby; host can correct a reading |
| A designed voice drifts from line to line, or a catalogue voice sounds bad | 20-line drift test before building; clone mode from one rendered reference clip per host; every catalogue voice is listened to before it ships |
| Server, LAN or internet link fails mid-party | automatic drop to Fallback mode; the game never waits for speech |
| Talk becomes tiring or repetitive over a long party | talk budget, memory list, silence allowed, volume and off switches |
| Shared GPU is busy with other teams' work | agreement beforehand; mode check at start; Fallback |
| Hosts say something false about a player's record | facts come only from the history store and are checked |
| Search results bring in grim or false news | tone filter, sourced facts only, evergreen trivia when in doubt |
| Hosted models cost money per party | cost estimate from the evaluation; a spending cap setting |

### 5.4 Decisions

**Taken**

| # | Area | Decision |
|---|---|---|
| 1 | Rally | TV view: broadcast director (split screen automatically for 1 to 4 players, setting available) |
| 2 | Rally | Talents: free choice in the garage, default from the avatar's style |
| 3 | Rally | One track with mirrored and night variants for the first release |
| 4 | Rally | Name: Jingle Rally 叮噹飆車 |
| 5 | Pop | Rules: last kart standing with gremlins (the timed-points variant stays possible as a setting if play tests say otherwise) |
| 6 | Pop | Steals on (boosted rams and hops steal a balloon) |
| 7 | Pop | Free-for-all only in the first version; the team setting comes later |
| 8 | Pop | Name: Jingle Pop 叮噹爆爆樂 |
| 9 | Pop | Christmas theme throughout: a snow globe on a mantelpiece, gingerbread fort, gift-box maze, toy train, toy factory, drum trampolines, a Christmas-tree carousel, hot-cocoa floods, baubles |
| 10 | Broadcast | One language per game: the lobby language |
| 11 | Broadcast | Fallback mode postpones racing until its name lines are ready or it is the only minigame left (§4.12) |
| 12 | Broadcast | Live play-by-play: Qwen3-4B for text and Qwen3-TTS 1.7B VoiceDesign for speech (replaced VoxCPM2 after the bake-off) on the GPU server; other models may be unloaded from its GPUs for the length of a party |
| 13 | Broadcast | Hosted model endpoints (Claude, ChatGPT) are configured in Party Elephant's own settings; Rushiamy is only a one-time import source |
| 14 | Broadcast | Sending player names to a hosted model is accepted; banter and research writers are chosen on quality, latency and cost |

Decisions 15 to 22 (open recommendations accepted, plus the host voice):

| # | Area | Decision |
|---|---|---|
| 15 | Broadcast | Banter writer: gpt-6-luna at low effort with the slang prompt (best grounding and pass rate in the evaluation); research: Haiku 5.5 with web search plus a verification pass; Qwen3-4B stays for the instant first clause only |
| 16 | Broadcast | Speech on its own GPU, away from zonos2 (median event to first audio 0.45 s instead of 1.46 s); text model placement does not matter |
| 17 | Broadcast | Name and avatar jokes on by default with gentle-only rules and a host switch |
| 18 | Broadcast | Player history kept on the laptop by exact name, with a clear button |
| 19 | Broadcast | Boos for villain moments only |
| 20 | Broadcast | City and optional group or company name set by the host in a party-setup step before live commentary starts (§4.7); never detected or defaulted; the test data's 台北 was a placeholder |
| 21 | Broadcast | Without the server: Fallback mode with pre-rendered lines and the crowd, so the installer still ships a complete game |
| 22 | Broadcast | Host voice: casual and internet-savvy with slang encouraged; Taiwanese slang for zh-TW, but no Hokkien-only slang and no English mixed into Chinese except terms and names (§4.3) |
| 23 | Broadcast | All four current minigames (Sizzle Cube, Glide Academy, Trapdoor Twirl, Bumper Bash) and the gift mode must be covered by the hosts before the broadcast counts as done; the order is flexible. Each needs an event feed, a rules summary, validator vocabulary, template lines and story-so-far facts (§5.2); a play-by-play test with 10 to 15 realistic events per game comes before each is built |
| 24 | Broadcast | Writer model: gpt-6-luna at low reasoning for banter (benchmark winner; gpt-6.1-terra at low was about equal, fewer invented facts but no funnier, so luna stays); the user reviews its lines directly instead of blind multi-model ratings |
| 25 | Broadcast | Dates: the hosts never recite the exact date (no month, day or weekday); the number of days before Christmas is encouraged; the date is left out of the facts sheet |
| 26 | Broadcast | Hokkien-origin slang that reads as plain Mandarin (母湯, 好家在) is allowed; only Hokkien-sound spellings that need Hokkien pronunciation (凍未條) are blocked |
| 27 | Broadcast | The other team's gemma4:31b may be unloaded from a GPU as needed to give speech the best latency (recorded and restored each time) |

Decisions 28 to 33 (speech model and host voices):

| # | Area | Decision |
|---|---|---|
| 28 | Broadcast | Speech model: Qwen3-TTS 1.7B VoiceDesign replaces VoxCPM2 (best by ear and fastest in the bake-off, §4.2) |
| 29 | Broadcast | Default voices, chosen by ear: play-by-play 熱血少年 (Taiwan-accent wording b2), colour 爽朗大姐; the mature 成熟姐姐 is no longer the default |
| 30 | Broadcast | Host menu offers about 8 voices per seat, from a shipped `voices.json` catalogue; the choice is saved per seat (§4.9) |
| 31 | Broadcast | Picking a voice speaks a random, short, catchy sample line within the Christmas and minigame theme, built from a shipped bank (or the writer when reachable) and checked by the validator |
| 32 | Broadcast | Only voices marked `approved` in `voices.json` are vetted. The other 14 were judged too slow or laid back for the party vibe: they now carry a fast-pace phrase and a brisk calm level, stay unapproved until auditioned again, and sort below the approved ones in the picker |
| 33 | Broadcast | Pace is a party requirement: every voice description carries a fast, high-energy phrase, and the director never uses the calm delivery (lively is the floor) |

**Still open**:

1. **gpt-6-luna price**: not available through the access; the party cost has to be read from the provider before the
   spending-cap setting is sized.
2. **Humor**: the AI judge scored every model low (2.1 to 2.6 of 5), but the user read the written lines and found
   them passable ("could be funnier, but good enough"). So no joke seeds or stronger writer are needed for the first
   version; funnier lines are a tuning goal, and the audio listening test will say whether delivery changes that.
3. **Where gemma4:31b and speech share GPU1**: three speech workers do not fit beside it; fewer workers or an
   agreement with its owners is needed.
