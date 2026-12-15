# Jingle Pop on the TV

`PopView` (`game/src/Minigames/Pop`, `[MinigameView("pop")]`) is the TV side of the balloon battle. The arena is built from the same JSON the sim runs on
(`PopArenas.Model`), so what you see is what is simulated. See `docs/POP.md` (rules), `docs/POP_ARENA.md` (arena data), `docs/POP_PROPS.md` (models).

## Parts

| File | What |
|---|---|
| `PopView.cs` | build, frames, interpolation, events, HUD, tags, music, game over |
| `PopView.Cameras.cs` | the broadcast director's shots, camera clearance, split screen, camera statistics |
| `PopView.Mount.cs`, `PopView.TreeSight.cs`, `PopTreeSeeThrough.cs` | mount guard and the tree orbit; the tree's see-through window and the `tree sight` statistics; the tree's silhouette and see-through materials |
| `PopView.Highlights.cs` | highlight layer: event director, replay buffer, replays, reel, inset, test hooks |
| `PopView.ItemFx.cs` | item and talent visuals: use labels over the kart (`PopUseTags`), hits (burst, shock ring, the item's debris, `PopKartRig.Punch` squash, short shake), guards, the bomb blast, talent reaches on the ground, bomb-radius and robin lock-on warnings, split-screen cell cues (`PopCellFx`: red hit, soot, hug); the rig adds status pop-ins, target marks and soot smoke |
| `PopArenaScene*.cs`, `PopTerrain.cs`, `PopLandmarks.cs`, `PopElementsScene.cs`, `PopZoneFx.cs` | the Snow Globe (layered terrain, dome, dressing, animated elements) |
| `PopKartRig.cs`, `PopKartWheels.cs`, `PopTracks.cs`, `PopBalloons.cs`, `PopFx.cs`, `PopGremlin.cs`, `PopProjectiles.cs` | kart with the player's avatar, turning wheels, balloons, spray, tyre tracks, gremlin |
| `PopHud.cs`, `PopHud.Map.cs` | balloon strip (ranked, so it is the standings), ticker; the arena radar drawn as a snow globe (frost texture, landmark icons, train track, gift boxes, every kart as its badge, gremlins dimmed) |
| `Logic/*` (Godot free, tested in `GamePopTvTests`) | shot director, music, highlight mapping, strip layout, zone maths |
| `Shared/` | `PbrLib`, `ModelRegistry`, `Snowfall`, `KartAvatarSeat`, `KartWheelModels`, `CameraOcclusion`, `OccluderFade` |

Layers: world 1, live karts 2, replay copies 4. The main camera sees 1+2 (live) or 1+4 (replay); the inset always sees 1+2.

## Cameras

Every shot has a subject and a target size: a kart 15 to 30 percent of the frame height on duel, item, pop and hunt shots; a fight cluster 50 to 80 percent of
the width. The director (`PopShotDirector`) goes to duels, hunted low-balloon karts, item hits, pops, gremlin bursts, knock-outs, the closing cocoa and the
winner; overviews are short establishing shots. Highlight shots from the shared rigs are post-processed: at most 12.5 m from the subject, at most 38 degrees
of elevation, aim within 3.2 m of the subject.

Clearance (free and wide shots; follow shots use the mount guard below): every camera goes through `ClearCamera` (push out of terrain and solids, move toward the subject until `LineClear`, else a ring of candidate spots),
`AvoidKarts` (never inside a balloon bunch) and `KeepInGlobe`. Props (trees, houses, snowmen ...) near a camera or between camera and subject fade out
through `PopArenaScene.SetOcclusion` (dithered `Transparency`). `CameraSpots` (rails for the highlight director) are raycast-filtered at build time and the
dressing keeps out of their near cones.

The match logs `camera stats`: frames, share of wide shots, share of frames with the subject under 8 percent of the frame height, share occluded, and the
average subject height per shot kind.

Split screen: setting `rallySplitScreen` with 1 to 4 humans gives each human a chase camera (same policy as Rally); no highlights or replays there.

## Camera stability and cut discipline

Follow shots (every shot that films a kart) are rigid mounts: a fixed offset from the kart's filtered point, no position spring. The filtered point (`K.CamPos`)
comes from an alpha-beta filter per kart (position and velocity, no lag at constant velocity); the height has its own filter at about 1.3 Hz, so suspension and
step noise never reaches the camera. The camera heading (`K.CamYaw`) follows the direction of travel above 3 m/s, holds through spins, slides and hits
(yaw rate above 90 deg/s, or body and travel differing by more than 60 degrees), is capped at 60 deg/s and eases back in about a second. Follow shots and
the Overview additionally limit camera height speed to 10 m/s and pitch rate to 25 deg/s except across cuts (`StabiliseVertical`; the winner celebration is exempt).
The highlight rigs get the same filtered point (`ToHl`), so Rally's `CamRigs` need no change.

A blocked view never causes a cut (`PopView.Mount.cs`, `GuardMount`): the mount side is picked once when the shot starts, inside the shot the camera only glides
upward (3 m/s, never back down) over what is in the way, and the occluder fades semi-transparent (never shrunk or hidden). A subject out of the frame for 1.2 s
is replaced by a chase view of the nearest kart (once per 7 s).

## The centre tree

The 24 m Christmas tree in the middle of the globe is the one obstacle a camera cannot rise over. Its real silhouette is measured from the model at build
(`PopTreeShape`, `Logic/PopTreeSight.cs`: a radius per 0.25 m band from points spread over every triangle of the trunk, the tiers of branches, ornaments and star; bands are not smeared, so the hollow under the lowest skirt, about 3 m up, where the karts drive round the carousel, stays open) and every follow shot (director,
highlight and replay mounts) treats it so:
- **Side.** When a shot starts, `GuardMount` takes the first mount slot whose sight lines to the subject and to the other kart of the action (the rival of a
  duel, the victim of a hit) clear the tree by 1 m; only when none does, any clear slot.
- **Orbit.** Inside the shot (`TreeOrbit`, every third frame) the sight lines now and 0.8 s ahead are tested; when one runs into the tree the mount orbits round
  the subject to the nearest clear angle (`PopTreeOrbit.Solve`, 6-degree steps up to 120 degrees, the side it already turned to first so it never swings back
  and forth), eased and at most 45 degrees a second. When no angle clears it and the kart is under the branches, the camera glides down (2.5 m/s) to just below the lowest branches, where it sees under the skirt. It eases back to the shot's own angle and height once that has been clear for 2.5 s. No cut.
- **Moving on.** When no angle clears the tree for 0.9 s (`MountState.Stuck`), the director gets `ViewBlocked`: once the shot's minimum length is up it cuts to
  the best shot of something else without the 0.8 s challenge hold (the one-cut-per-second gate still holds).
- **Trackside spots.** `RailSet.Blocked` drops camera spots whose line to the kart (where it is and 10 m ahead, from where the shot really puts the camera)
  runs through the tree.
- **See-through.** Whatever still stands between the camera and the karts turns semi-transparent: every surface of the tree (needles, trunk, ornaments,
  garlands, star, glass) gets a copy of its material with `pop_see.gdshaderinc` (`PopTreeSeeThrough.cs`). Inside a soft-edged cone from the camera to a
  3.4 m disc round each kart of the action (on screen a circle the size of the kart and its balloons) the tree keeps 30 percent of its pixels in a screen-door
  dither, in the opaque pass (exact depth, no sorting, no z-fighting); the window opens and closes in about 0.3 s (`pop_see_amt`), and shadow and inset cameras
  see the whole tree. Nothing is scaled or hidden. The tree's StandardMaterial3Ds (the PbrLib CC0 sets and the bauble, light and gold
  finishes) are rebuilt as shaders (`StdSee`: albedo and vertex colour, world or object triplanar mapping, alpha scissor with alpha to coverage, normal,
  roughness, metallic, AO, emission, clear coat), because Godot does not hand out the code it generates for a StandardMaterial3D at run time.
- **Never inside the branches.** The conservative occluder solids are thinner than the 9.5 m skirt, so every TV camera (director, replay, picture-in-picture,
  split cells) also passes `KeepOutOfTree` last: a camera inside the measured silhouette is pushed out sideways, or just below the branches when it is under
  the skirt. Mount slots and orbit angles inside the silhouette are refused. Branches within 2.2-5 m of the lens dither out as well (always on), so a camera
  grazing the tree never fills the screen with needles.

`--pop-see` with `--pop-look` (arena review) opens the window toward the look point on every second camera, for before/after stills of the see-through.

Measured on 2 demo rounds, 12 bots, seed 7 (`tree sight:` and the probe): the subject behind the tree fell from 10.4 to 6.2 percent of on-air time
(highlight shots 8.3 to 0.1 percent), probes hidden by the tree from 4.5 to 1.2 percent, stretches behind the tree from 12 to 6; frame rate 56.4 to 58.7 fps.
Replays and the last stand still often have the line through the tree (karts under the skirt or on the carousel); there the window keeps them visible.

`--pop-tree-legacy` restores the old behaviour (whole-tree fade, no tree-aware cameras) for comparisons. The match logs `tree sight:` with the camera statistics:
the share of on-air time the subject (and the subject or its rival) is behind the tree by the silhouette test, the stretches behind it, per shot kind, and the
visibility probes split by cause (`tree`, `terrain`, `solid`, `unmodelled`). With `--dev`, the first moments behind the tree are saved as screenshots (`tree1_...`).

Broadcast discipline, one cut per second for the whole picture:
- `PopShotDirector`: a shot stays at least 3 s; urgent shots (knock-out, gremlin, shake, closing) may cut in after 1.5 s, at most one per 3 s; a challenger
  must keep winning for 0.8 s; a kart the camera just left is penalised 25 percent for 4 s; `GateOpen` (set by the view) holds every cut until a second has
  passed since the last cut. Only the winner's celebration may cut inside the gate.
- `HighlightDirector`: `MinShotSeconds` 2.8 and `UrgentMinShotSeconds` 1.5 for Pop (Rally keeps 1.5 and 0.8). The view holds highlights and replays while less
  than 1.05 s have passed since the last cut or a replay is busy, keeps a just-ended highlight shot on air for up to 1.4 s, and ignores director cuts while a
  highlight is on air (they are invisible).
- A kart that is carried back or respawns (its filtered point more than 14 m from the kart) keeps the camera where it was until the gate allows the jump
  (at most 1.6 s), then the camera cuts once. A replay segment change counts as a cut.
- A rigid mount that would move more than 6 m in one frame cuts (and a cut is held for two frames), so a re-target is never a slide.

Measurement (log lines every 30 s): `camera cuts:` (cuts total, worst rolling second, seconds with more than one cut, median and p10 shot length, cuts per minute,
cuts by reason; every cut and every double cut is logged with its reason, `cut t=... reason:`), `camera jitter` (per shot kind: pitch rate, camera vertical
speed, fourth-difference wobble, worst step), `camera spike without cut` and `camera pitch spike without cut` (turn above 20 deg or move above 1 m, pitch rate above
40 deg/s), and `followed kart height` (vertical-velocity sign flips per second and amplitude above 3 Hz of the followed kart, raw and filtered). `--pop-spintest`
spins the followed kart for 5 s every 10 s to test the heading hold.

## Highlights

`PopHighlightMap.Map` turns `pop`, `elim`, `steal`, `itemUse`, `itemHit` and `fall` into `HlEvent`s (BalloonPop, Elimination, Steal, ItemUse, ItemHit, BigHit, Fall).
The replay buffer stores kart states with balloons in `Aux` and flags (tier, invulnerable, shield, mirror, holly, ram, orbit) packed in `Dt`; replays and the
end reel (`ExtraFinaleSeconds` = 8) are drawn with `PopKartRig` copies on layer 4 and their own `PopFx`. `BroadcastController.ReplayStarted/Peak/Ended` drive
the hosts.

## Test hooks

`--autoplay-humans=0` (director instead of split screen), `--pop-snap=name@S,...` (screenshot at S seconds), `--pop-event-snap=pop,steal,elim,...` (1.2 s after
the first such event), `--hl-force=pop@20,...`, `--hl-rshots=name@S` (screenshot S seconds into the next replay), `--hl-reel-at=S`, `--hl-stats`, `--hl-off`.
Screenshots go to `--hl-shot-dir` or `.local/screens/pop_tv`.

## Music

`pop_lobby` until the start, `pop` in battle, a cross-fade to `pop_final` on the last balloons or the last closing stage (`Mg.MusicIntensity`), stings
`pop_sting_pop/steal/out/win` (rate limited, not during a replay). Not heard by the author (no audio output in the test setup).

## Known gaps

Animated world elements show the live clock during replays. The replay copies get no tyre tracks. About 200 scene nodes (budget 120); see `POP_ARENA.md`.

## What could be unified with Rally after the merge

`PopArenaScene` snow ground and `Snowfall`, `PbrLib`, `CameraOcclusion`/`OccluderFade`, `KartWheelModels` (Rally's wheel helper does the same job), `KartAvatarSeat`,
the `RailSet(spots)` constructor, and the framing helpers (`LimitDist`, `LimitElevation`, `ClampLook`) which should move into `Shared` next to `RallyShotLogic`.
