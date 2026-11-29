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

Still open: gliders themselves are not alpha-blended (the x-ray copy of the obstacles does that job); small
scatter balls only get motion trails, no path; the banner texts live in code (`GlideView.Announce`,
`TrapdoorView` toast), not in `game/i18n`; trapdoor assumes the trap is sent as `k` sectors of width `sw`
(three quarters = one 270° sector) and needs a follow-up if PROTOCOL switches to explicit quarters.
Screenshots of this pass: `C:	mppe_mg3`, `r4`, `r5`, `r6`.
