# Jingle Pop 叮噹爆爆樂 — plan for a balloon-battle minigame

Status: **plan approved (all recommendations), not built**. It builds on the racing minigame ([RACING_PLAN.md](RACING_PLAN.md)): same karts,
cars, driver talents, tilt controls, phone chase camera and physics. It is a separate minigame in the list, playable
once the racing core exists.

Name: **Jingle Pop 叮噹爆爆樂** (decided; pairs with Jingle Rally 叮噹飆車). Mechanics only:
our own name, arena, items and art.

## 1. What the original mode does (study notes)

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

## 2. The idea in one paragraph

Everyone drives their racing kart into a closed arena with **three balloons tied to the back**. Pop the others'
balloons with items, rams and the arena itself; lose all three and you are knocked out of the kart fight — but you
come straight back as a **wind-up gremlin**, a tiny clockwork bomb toy that scurries after the survivors and bursts
against them. The arena shrinks in stages. The last kart with a balloon wins; everyone else ranks by how long they
lasted.

## 3. Rules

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
the first play tests say otherwise: see §9.)

## 4. Controls and phone view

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

## 5. The TV

The broadcast shows the whole arena from above with every kart and its balloons, cutting to chase and duel cameras
for fights, with slow-motion replays of knock-outs in a corner box. Always visible: a strip of all players with
their balloons (greyed out with a gremlin icon when knocked out), time and zone countdown, and an event ticker
("阿斌 stole a balloon from 小艾!"). The commentator (see the racing plan) calls steals, knock-outs, last-balloon
escapes and the final duel.

## 6. Cars and talents in battle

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

## 7. Items for battle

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

## 8. The arena: "The Snow Globe" 雪花球競技場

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

## 9. Decisions (all taken)

1. **Rules**: last kart standing with gremlins.
2. **Steals**: on (boosted rams and hops steal a balloon).
3. **Teams**: free-for-all only in the first version; the team setting comes later.
4. **Name**: Jingle Pop 叮噹爆爆樂.
5. **Theme**: Christmas throughout, like the rest of Party Elephant: a snow globe on a mantelpiece, gingerbread fort,
   gift-box maze, toy train, toy factory, drum trampolines, a Christmas-tree carousel, hot-cocoa floods, baubles.

## 10. Build order (after the racing core: plan steps 1–4)

1. Arena data and a grey-box Snow Globe; arena camera and radar on the phone; spawn ring. Driving around it with
   bots.
2. Balloons: attach, pop, steal, invulnerability, knock-out ranking, end conditions, tests.
3. Gremlins, the closing zones and the Shake.
4. Battle item set and odds by balloon count; talent changes; bot behaviour (hunt the weak, flee on one balloon,
   use cover, avoid the flood).
5. TV broadcast for the arena (overview, duel cams, replays, balloon strip), commentator events.
6. Art, sound, balance with 4 / 12 / 36 bots, docs and screenshots in both languages.

Shared with racing and therefore not counted again: kart physics, cars, phone renderer and prediction, controls,
garage, most items and talents. Estimated at about a third of the racing minigame's work on top of it.

## 11. Risks

- **36 karts in one arena** may be chaos rather than fun: the ring scaling and the gremlin pressure are the
  answers; if play tests disagree, large parties could be split into two globes with a final.
- **Awareness on a small screen**: the radar, target ring and warnings carry this; they need a real-phone test.
- **Gremlin balance**: too strong and survivors cannot win, too weak and knocked-out players are bored. Tunable:
  their speed, respawn delay and how many may chase one kart.
- Everything in the racing plan's risk list (phone performance, latency, sensors) applies here too.
