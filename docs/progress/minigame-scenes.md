# Progress — minigame scenes

Owner: minigame scenes. Files: `game/src/Minigames/**`, `game/assets/minigames/**`, `assets-src/minigames/**`,
this file. Reference: `docs/DESIGN.md` §9, `docs/PROTOCOL.md` "Minigame frames", `docs/ARCHITECTURE.md` §5.4.

## Done

Four renderers, registered with `[MinigameView(id)]` (priority 100, they win over the debug views), all deriving
from `MgView : MinigameViewBase`:

| id | class | what it draws |
|---|---|---|
| `sizzle` | `Sizzle/SizzleView.cs` (+ `SizzleCellHud.cs`) | `SplitScreenGrid` 1×1 … 6×6, one stall per player in ONE shared world (stalls 40 m apart). **First-person view** (PLAN §4): the camera looks down at the player's own pan, the handle points at the player (bottom of the cell) with their oven mitt in the slot colour on it; no avatar holds the pan. Table cloth in slot colour + pattern, toy stove, ring gauge (6 segments, fills with the face on the pan, pulses on "flip now"), pan tilting with `tx/ty`, rounded steak cube with per-face cook level (raw → seared grill marks → star stamp at 100 % → char), steam / sparks. The avatar stands small at the left of the stove and reacts (effort while cooking, nervous on "flip now", hop on a landed flip, flinch on a weak hop, dismay when the cube flies off, victory when done); in 17+ cells it is culled and the portrait badge reacts instead (hop + star, shake + sweat drop). Cell HUD: slot border, portrait, name tag, six pips + n/6, "FLIP! 翻！", "Oops! 飛走了！", gold ribbon + "DONE! 完成！". |
| `glide` | `Glide/GlideView.cs` | chase camera behind the flock in a hoop tunnel through an aurora sky over a cloud sea: candy ribbon rings with string lights scroll by `dz`, translucent spiral wall, paper gliders in slot colour + pattern with the avatar in `glide`, tags with three heart pips, wrapping-paper walls with glowing gap holes, baubles, giant striped ornaments, depth rings on the tunnel wall, wing-tip trails, snow streaks, speed lines, FOV 60° → 75°. |
| `trapdoor` | `Trapdoor/TrapdoorView.cs` | music-box stage over clouds: ring floor of 24 wooden tiles (shader), danger wedge(s) as amber spotlight (sweep) → red pulsing (count) → cut open with two flaps swinging down into a glowing pit (drop), spinning Christmas-tree pillar with star, big countdown numerals on the tree, wave label, avatars `idle/run/fall`, slot rings + blob shadows. |
| `bumper` | `Bumper/BumperView.cs` | frozen pond rink on a lake with a snowy shore (pines, candy canes, gifts, snowmen, string lights): the ice shrinks with `r`, the band that breaks off within 1.5 s cracks and pulses, shards drop into the water every 0.6 m, candy posts ride the rim; translucent balls in slot colour + pattern rolling with the velocity, avatar running inside, dash-ready ring, dash trail, hit sparks, splash on a fall. |

Shared kit in `Common/`: `Mg` (palette, 36 slot colours / markers / patterns, avatar id mapping for bots, fonts,
shader + material helpers, throttled sfx), `MgMesh` (single-surface prop builder with vertex colours), `MgChibi`
(the avatar ADAPTER: character + cel/outline shaders; views only call `Base(clip)`, `SetMood(MgMood)` and
`React(MgMood, seconds)`), `MgNameTag` (2D gift tag projected from 3D, full / compact / mini),
`MgParticles` (toy-shape particles in one MultiMesh), `MgClock` (tick clock for interpolation), `MgView` (base:
intro timer, end moment, shake, snowfall, perf log).

Behaviour common to all four:
- Frames are deserialized into the Core records; drawing interpolates between the two newest frames by sim tick
  (`MgClock`), so 30–60 Hz streams look smooth; teleports (respawn) snap.
- Every `ev` event is played once (`Events.Take`), with particles + sound ids from the audio manifest (missing
  ids are tolerated by `AudioService`). Sounds are throttled per id so 36 players do not stack.
- Intro: a 2–2.4 s camera move from `Begin` (practice and the real round). End: on the sim's `end` event the camera
  goes to the survivors / winner, confetti, `win` clip, cheer.
- Everything is unlit (no lights, no shadows), props are single draw calls, repeated things are MultiMeshes,
  materials are shared (per-instance shader uniforms carry the slot colours).
- Each view logs `[mg] <id> perf: n=… fps=… avg=…ms worst=…ms draws=… prims=…` every 4 s.

Sim → Godot coordinates: glide, trapdoor and bumper use `(x, y, −z)` (stick-up / forward is away from the camera,
right is right); sizzle uses the sim coordinates unchanged (camera on +Z).

## Avatars and reactions (adapter)
All avatars go through `Common/MgChibi.cs`. Moods: `Neutral, Effort, Nervous, Cheer, Shock, Dizzy, Sad, Victory`.
Today they map onto the body clips of the glb (`win`, `lose`, `jump`, `hit`) plus a shiver for Nervous and a faster
base clip for Effort; `body: false` means "expression only" (nothing visible yet). When the art director publishes
`AvatarActor` (`game/src/Characters`, ARCHITECTURE §6: expressions + gestures) only the internals of `MgChibi`
change. Reactions already wired from frame events:
- sizzle: Effort while a face cooks, Nervous on "flip now", Cheer on `land`, Shock on `hop`, Sad on `lost`,
  Victory for the finisher, Sad / wave for the others at the end.
- glide: Dizzy on `hit`, Shock on `bump`, Sad while falling out, Victory for the winner.
- trapdoor: Nervous while standing on the danger wedge during the countdown, Cheer (relief hop) on `freeze` for
  everybody who was safe, Shock while dropping, Victory for the survivors.
- bumper: Dizzy on `hit`, Effort while dashing, Nervous within 1.2 m of the rim, Shock while falling, Victory.

## LOD / performance choices
- Sizzle: ≤ 16 cells with the 3D side avatar (≤ 9 also string lights); 17+ no 3D avatar (the badge reacts), tighter
  camera, FXAA off in the cells, cells redraw
  every other frame in a checkerboard (sim, HUD and the other half stay at full rate). The main viewport's 3D pass
  is switched off while Sizzle runs (`Viewport.Disable3D`, restored in `End`).
- Shared-screen games: tags are full ≤ 12 players, compact (6 characters) above, and in Glide marker + number +
  hearts only above 20 players.

- End of a round: the server stops sending frames in the tick the sim finishes, so the frame with the `end` event
  (and the last `done` / `fell` / `out`) never reaches the display. `MgView.OnSession` therefore treats phase
  `RoundResults` as the end and takes the winners from `LastResults.Placements` (place 1); players that were still
  alive in the last frame but did not win are finished with a puff. The `end` event is still handled if it arrives.

## Verification (2026-11-29, Radeon 8060S, bots, debug host screens)
Runs: `tools\godot\run.ps1 -Without Screens,Ui -GameArgs "--win --mute --dev --bots N --autoplay
--autoplay-games=<id> --rounds 1 --shot=… --shot-at=… --quit-at=…"`; screenshots inspected for every game at 4, 12
and 36 players (practice intro, play, later stages).

- 1600×900 window, vsync on: 60 fps in all four games at 4, 12 and 36 players (frame time 16.7 ms; a 60–150 ms
  hitch in the first second after `Begin`, when 36 character scenes are instantiated and shaders compile).
- 1920×1080 window, vsync off (`-EngineArgs "--resolution 1920x1080 --disable-vsync"`), 36 bots, average frame
  time over 4-second windows: sizzle 3.7–8.3 ms (108–278 fps, worst single frames 36–64 ms), glide 3.6–4.9 ms
  (190–300 fps), trapdoor 3.1–5.4 ms (≈ 300 fps), bumper 2.8–3.2 ms (310–385 fps).
- Whole game with the real host screens (no `-Without`), 6 bots, all four minigames, podium and white elephant:
  exit 0, 0 errors, 0 warnings in the game log; the practice / countdown / playing overlays sit over the scenes.
- The first-person Sizzle layout was re-checked at 2, 4, 12 and 36 cells (60 fps with vsync at 36; the uncapped
  1080p figures above were measured before that change, with one more skinned avatar per cell than now at 36).
- Test hook: `--mg-end-shot=DIR` saves `<id>_end_<n>.png` two seconds after the end of the round with the phase
  and overlay layers hidden for three frames (to look at the winner moment by itself).

## Not done / open
- `AvatarActor` (facial expressions, gestures) was not published when this was written: reactions use the body
  clips through the `MgChibi` adapter (see above); `body: false` moods show nothing yet.
- No Blender-made or downloaded assets: all meshes are generated in code, all surfaces are shaders
  (`assets-src/minigames/README.md`).
- Audio was only exercised muted (`--mute`): ids exist in the manifest, levels and timing were not listened to.
- Not tested with real phones (bots only), not at 4K, not in an exported build.
- Trapdoor: tiles "rattle" only as a per-tile flicker in the wedge (no geometry moves); no hit-pause on freeze
  (zoom + shake only). Bumper: no picture-in-corner replay bubble (tag turns grey + splash).
- Glide: gliders near the camera are not faded when they cover others.

## How to resume
- Compile: `tools\godot\check.ps1 -Files Minigames\…`. Run one game:
  `tools\godot\run.ps1 -Without Screens,Ui -GameArgs "--win --mute --dev --bots 12 --autoplay --autoplay-games=glide --rounds 1 --shot=C:\tmp\g.png --shot-at=13,22,30 --quit-at=40"`.
- Tuning knobs are constants at the top of each view and the `uniform`s of the shaders.

## Update — readability pass, AvatarActor, stable slots, final frame (2026-11-29, later)
- **Sizzle**: the side spectator leans back by the camera pitch, so it reads as a small upright figure facing the
  viewer, left of the stove, inside the cell at every aspect. The n/6 pips moved to the bottom right, so nothing
  of the cell HUD sits in the top corners (TV round card top-left, clock/feed top-right). In 17+ cells the badge is
  a live `AvatarPortrait` (re-rendered only when the expression changes).
- **Trapdoor**: camera lowered to 44° and closer, avatars 1.3–1.7× (by player count), low tree; the danger wedge
  is saturated orange (sweep) / red (count) with bands running outward, a marching hazard border and a white edge,
  and the safe floor dims to 80 % / 55 %. Tags are marker + number only above 20 players.
- **Bumper**: the camera frames the players that are still rolling (centroid + spread + margin, never more than
  the rink) and re-opens quickly when somebody runs for the rim; pitch 52°.
- **Glide**: obstacles stay readable through the flock with an "x-ray" copy (`Mg.Xray`): balls and walls are drawn
  a second time without depth test at 60 % once they are within 26 m, so a glider in front of an obstacle looks
  see-through exactly there, without alpha-sorting 36 skinned characters; tags are 72–85 % opaque. Gaps and balls
  are interpolated between frames (ready for moving obstacles) and anything that moves sheds a trail (sparkles off
  the trailing rim of a gap, a bright dot ahead of it, ghost dots behind balls).
- **Avatars**: `MgChibi` now wraps `AvatarActor` (expressions for every mood; gestures EffortLean, Fidget,
  ShockJump, DizzyWobble, Slump, Cheer / FistPump, VictoryDance; emote stickers up to 16 players).
- **Slots**: colour, pattern, marker and number come from `PlayerView.Slot` (`MgView.Seat(index)`); cells, arrays
  and MultiMesh instances keep using the participant index.
- **End of round**: the views end on the `end` event of the server's final frame (after one more draw, so the last
  eliminations show); phase `RoundResults` remains the fallback and supplies the place-1 ids.
- Re-verified at 4 / 12 / 36 (60 fps with vsync everywhere): screenshots in `C:\tmp\pe_mg\r3` and `r4`.

- **Glide, moving obstacles** (PROTOCOL glide `m`, `g0`, `b0`, `ag`, `ta`): every gap of a moving wall and the giant
  get a marching dotted path to where they will be when they reach the flock plus a white ghost ring there
  (`EvalMotion` implements the 17 formulas); the first time a pattern shows up a toy-letter banner names it
  ("Spinning walls! 旋轉牆！" …, selected language), one at a time.
- **Trapdoor, roulette + six goes**: the wedge angle is integrated from `av` and `aa` between frames, smears into a
  streak while fast (shader `blur`), clicks on every tile seam (24 per turn, slowing with the wheel) with a spark
  at the leading edge, `brake` gets a cue, `freeze` the clunk + shake. Label on the pillar "Go n/6 · 第 n/6 回"
  (punches on change). When more than half the ring is trap the safe remainder becomes a glowing green safe zone;
  when the trap share steps up there is a fanfare (confetti from the tree, ring, toast "Two trapdoors! / Only one
  safe quarter!").

Screenshots of that pass: `C:\tmp\pe_mg3`, `r4`, `r5`, `r6`.

## Update — verification, faster Trapdoor wheel, i18n, lighter Sizzle steam (2026-11-29, evening)
- **Texts in i18n**: the Glide pattern banners, the Trapdoor fanfare toasts and the Sizzle stamps (FLIP / Oops /
  DONE) come from `game/i18n/{en,zh-TW}.json`, block `mgScenes` at the end of both files (marked with an `_owner`
  key; host-screens owns the files). Glide shows a banner only for patterns that have a key.
- **Trapdoor at 5 → 9 rad/s** (sim: sweep 5.0 + 0.8 per go): above 5.5 rad/s the wheel clicks on every second tile
  seam (12 per turn = 12–17 Hz, under the sfx throttle) instead of a ragged 21–34 Hz; the streak is capped at
  0.75 rad so it never swallows the safe quarter; while braking the extrapolation never runs past the stop (no
  backwards creep). A 270° trap opens as three quarter trapdoors (six doors) instead of two giant 135° flaps. The
  fanfare toast sits higher (84–190 px) and above the name tags.
- **Sizzle steam** (user feedback: too much smoke, cubes hard to see): wisps start in a ring outside the cube's
  footprint and move outward + up (away from the cube on screen); 4.5 / s (≤ 9 cells) and 3 / s (10–16 cells),
  none in 17+ cells (sparkles only); alpha 0.16 (0.24 when the down face is done or burning, grey when burning),
  size 0.07 → 0.24, life 0.55–0.85 s. Landing / new-cube puffs are a faint outward ring (none in 17+ cells).
- **Stale final frame**: `MinigameHost` replays `GameClient.LastFrame` when a view starts; when the same minigame
  runs twice in a row (a new game after the podium) that frame is the previous run's final one with its `end`
  event, so the new round "ended" at once. `MgView` drops a frame with an `end` event in its first 0.5 s (views
  now implement `OnSimFrame` instead of `OnFrame`).
- Glide banners are drawn above the name tags (36 gliders covered "Slanting!").
- Verified (1600×900, vsync on, Radeon 8060S, real host screens except `td*`/`sz4`/`sz36`): 60 fps in every 4-second
  window of play at 4, 12 and 36 players in all four games (only screenshot frames hitch). Screenshots:
  `C:\tmp\pe_mg7\` — `td12`, `td36`, `td4` trapdoor; `sz4`, `sz36`, `szr4`, `szr12` sizzle; `smoke4`, `smoke36`
  steam after the change; `gl4`, `gl12`, `gl36` glide; `bp4`, `bp12`, `bp36` bumper.

Still open: gliders themselves are not alpha-blended (the x-ray copy of the obstacles does that job); small scatter
balls only get motion trails, no path; trapdoor assumes the trap is sent as `k` sectors of width `sw` (three quarters
= one 270° sector). In Sizzle the FLIP cue of the top-left cell touches the host's round card during the first
~4 s (the card fades out in split-screen games). The Glide dotted paths / ghost rings were not caught in a
screenshot this pass (bot rounds ended before many moving walls / giants; the banners were seen). The "same
minigame twice" replay should also be fixed at the source (spine `MinigameHost`).

## Update — Bumper charge-up dash, Sizzle sound on phones (2026-11-29, night)
- **Bumper charge-up dash** (PLAN §4, PROTOCOL bumper `c`): while a ball charges, a camera-facing halo in the slot
  colour (shader `bumper_aura`, one MultiMesh for all balls, additive) grows with the charge (1.15 → 1.9 ball
  diameters) and pulses faster as it fills (3 → 14 rad/s), the shell glows, energy motes are drawn in (≤ 20
  players), the avatar leans in its Effort gesture; at full charge a sparkle burst + star + `dash_ready` ping. On
  release the power (peak charge since the last dash) scales the dash shockwave (2 → 5.2 m ring, a white second
  ring above 0.5, sparks above 0.8), the whoosh volume/pitch and the trail (life, size, speed, star rate, a second
  sparkle above 0.6). Hits scale with the knock speed (4 → 12 m/s): bigger burst, more stars, a ground ring and
  sparks plus stronger shake for hard hits, longer dizzy face. The charge is read from the raw frame (`c`), so
  older sims without the field still render (medium dashes).
- **Sizzle**: the TV no longer plays the sizzle loop (each phone plays its own pan sizzle); flip, cook ding,
  land, fly-off, done chime, cheer and the music stay.
- **Bumps redesigned** (user: "bumps look like the upper half of a circle" — the billboard ring at ball height was
  cut by the ice): new particle shape `GroundRing` (flat in XZ) for shockwaves lying on the ice at the contact point
  (between the knocked ball and the nearest other one), white + slot-colour rings growing with the strength
  (knock speed, or the dasher's released power), a white flash + gold stars + sparks at contact height. All
  camera-facing particle sprites are now slid toward the camera along the view ray by about their size in the
  particle shader (same picture, depth in front of the floor), so bursts emitted next to a floor/wall are never
  cut in half in any game. Also moved to `GroundRing`: the dash shockwaves, the Bumper splash ring, the Trapdoor
  fanfare ring.
- **Comic pop** (`Common/MgPop.cs`, screen space, i18n `mgScenes.bumper.bonk` "BONK!" / "砰！"): after feedback that
  it hid avatars it is small (≈ one ball wide), 0.35 s, ≤ 80 % opaque, lifted above the two balls, only for the
  strongest quarter of hits (incl. charged dashes), at most 3 at once and never with more than 16 players.
- Charge aura is alpha-blended (additive vanished on the white ice), drawn without depth test after the shells; the
  slot ring under the ball swells with the charge too.
- **Bumper spin and pop-ups** (PLAN §4, PROTOCOL bumper `wx wy wz`, `s` = 4, events `pop` / `land` with `v`): the
  shell turns by the sim's angular velocity (interpolated; sim → Godot w' = (−wx, −wy, wz)) instead of rolling
  from the velocity, so skids, backspin and spin trades on landing show. Airborne balls follow a parabola between
  frames (no flattened hops), are clamped to never sink into the ice, keep a contact shadow + slot ring on the ice
  that shrink / fade with height, and the camera keeps framing them. Every pop gets a faint dust ring on the ice;
  from 0.3 m apex up also a snow puff, a sparkle trail while airborne, a quiet "boing", a surprised face and the
  `fall` clip (logged as `[mg] bumper: pop …`). `land`: squash-and-bounce about the ball's bottom (damped spring,
  amplitude 0.06–0.34 from the impact speed), ring + dust + soft thump above 2.2 m/s, dizzy face after a ≥ 0.6 m pop.
- **Exaggerated pop-ups** (sim: typical 0.56 m, full charge ~2.3 m / 1.45 s, max ~3 m, air gravity 9.0): the
  between-frame arc uses `AirGravity`; the big-pop moment starts at 0.5 m (logged), dizzy landing from 1.5 m; the
  contact shadow shrinks / fades over 0–3 m and lies on the water when the ball is out over it; the camera opens up
  (≤ +25 % distance) and lifts its focus while a ball is high, easing back after. A ball launched over the rim
  gets one small "WHEE!" (`mgScenes.bumper.whee`, ≈ one ball wide, above the ball over the water) + an "ooh".
- **Name tags at 36**: marker + number only above 16 players; tags are walked nearest-first and a tag overlapping
  one already shown fades out (the slot ring under each ball stays), winners keep theirs.
- **Trapdoor doors from the sim** (PROTOCOL trapdoor `fa` / `do`, double doors): each open quarter is a pair of doors
  hinged on its radial side edges, meeting on the centre line (three-quarter go = three doors, six flaps), swung by
  exactly the sim's `fa` (interpolated between frames); the floor hole is cut exactly while `fa` > 0. Doors are
  double-sided unshaded wood with an ink outline (the toon material culled the top face at hanging angles). The
  music box and pit are deeper (≈ 0.72·ro) so fully hanging doors stay inside, with a warmer pit gradient.
  Players: state 4 (sliding on a tilted door, y from the sim so they stay on its surface) flail (`fall` clip,
  shocked face, wood dust at the feet), state 5 (flung by a closing door) `jump` clip, shocked; shadows ride the
  door while sliding, sit on the floor below a hop (smaller with height), none over an open hole; `flung` / `land`
  get a puff + sound; falls through a door use the same `fell` effects. (An inner/outer-arc flap version was
  built first and replaced at the user's request.)
- **Glide obstacle fade**: walls, balls and giants (and their x-ray copies; trails / paths are only drawn ahead of
  the flock) fade out over 4 m behind the flock (≈ 0.25 s at 16 m/s, smoothstep, dithered by the existing
  per-wall uniform / per-instance alpha); a swarm that leaves the frame before it has faded keeps a ghost that
  finishes the fade at the current speed.
- **Bumper rim posts** never rebuild: one fixed set rides the rim inward, gliding to even spacing; when they are
  closer than 1.9 m the surplus is released by the crumble steps and topples one at a time (bit-reversed order, so
  never neighbours together, 0.14 s apart), outward off the edge with ice chips, a flickering cap and a splash,
  then floats on its side, drifting away, and sinks after 4.5 s (logged `[mg] bumper: rim post … topples`).
- **Bumper water**: `Splash(at, k)` — crown sheet, ballistic droplets (a few re-enter with mini splashes), a foam
  patch (particle shape `Foam`, flat), mist for big ones, a ripple source and a sound by size. The water shader
  takes 16 ripple sources (`rip[]`, ring buffer, `now` clock): expanding decaying wave packets that add up where
  they overlap, plus a lap against the ice edge. Knocked-out balls float (view-side): plunge (depth capped), damped
  bobbing, drift away spinning slowly with a sad / dizzy avatar, ripple wake, sink out after ≈ 7 s. Shards plop
  (every 4th a real splash), float and melt. **Surface-aware**: beyond the lake (`LakeR` = r0 + 2.4, shore height
  profile = the shore lathe) a ball lands on the snow instead — snow puff + clumps, a dent, a bounce, rolls to rest
  along the slope (back into the lake → splash and float), fades after 8 s; shards thud and melt on the snow.
- **Glide knock-out**: view-side rigid-body fall on `out` — impulse along the contact normal (nearest ball, or the
  wall away from the gap edge it clipped) by closing speed, spin from the off-centre hit decaying into a
  falling-leaf flutter, strong air drag (paper), drifts behind and below the flock; the plane crumples, paper scraps
  + confetti burst; the avatar clings on (shocked → dizzy) or, on hard hits (giant / fast moving obstacles), is
  flung off on its own arc (`TopLevel`). Anything coming at the camera turns see-through (≈ 30 % within 0.15 s past
  the flock plane, 0 near the camera) via `GeometryInstance3D.Transparency`; particles in Glide fade the same way
  (`near_fade` in `mg_particles`). Non-fatal `hit`: knock-back offset blended back to the sim in ≈ 0.3 s, wobble
  and a short spin.
- **Trapdoor shove** (`shove` / `shoved` with `v`): the shover lunges (effort lean, 0.3 s view offset) with a
  small whoosh arc and sound; the victim leans back from the shover and stumbles (tilt + small hops), surprised,
  dust puffs and stars by strength, a soft bump.
