# Jingle Pop on the TV

`PopView` (`game/src/Minigames/Pop`, `[MinigameView("pop")]`) is the TV side of the balloon battle. The arena is built from the same JSON the sim runs on
(`PopArenas.Model`), so what you see is what is simulated. See `docs/POP.md` (rules), `docs/POP_ARENA.md` (arena data), `docs/POP_PROPS.md` (models).

## Parts

| File | What |
|---|---|
| `PopView.cs` | build, frames, interpolation, events, HUD, tags, music, game over |
| `PopView.Cameras.cs` | the broadcast director's shots, camera clearance, split screen, camera statistics |
| `PopView.Highlights.cs` | highlight layer: event director, replay buffer, replays, reel, inset, test hooks |
| `PopArenaScene*.cs`, `PopTerrain.cs`, `PopLandmarks.cs`, `PopElementsScene.cs`, `PopZoneFx.cs` | the Snow Globe (layered terrain, dome, dressing, animated elements) |
| `PopKartRig.cs`, `PopKartWheels.cs`, `PopTracks.cs`, `PopBalloons.cs`, `PopFx.cs`, `PopGremlin.cs`, `PopProjectiles.cs` | kart with the player's avatar, turning wheels, balloons, spray, tyre tracks, gremlin |
| `PopHud.cs` | balloon strip, standings, map, ticker |
| `Logic/*` (Godot free, tested in `GamePopTvTests`) | shot director, music, highlight mapping, strip layout, zone maths |
| `Shared/` | `PbrLib`, `ModelRegistry`, `Snowfall`, `KartAvatarSeat`, `KartWheelModels`, `CameraOcclusion`, `OccluderFade` |

Layers: world 1, live karts 2, replay copies 4. The main camera sees 1+2 (live) or 1+4 (replay); the inset always sees 1+2.

The Shake (`PopGlobeShake`, tested in `PopGlobeShakeTests`): everything inside the globe (terrain, props, item boxes, karts, cameras) stays in the sim's frame; the room beyond the glass (mantelpiece, lace runner, candles, the `Room` node) jolts by up to 18 cm, with the giant hand, the glass flash and the snow wind. The arena node used to jolt and tilt by 0.7 degrees at about 7 Hz: the ground moved up to 1.6 m under karts that did not move, and a camera following a kart saw the world shake up and down.

## Cameras

Every shot has a subject and a target size: a kart 15 to 30 percent of the frame height on duel, item, pop and hunt shots; a fight cluster 50 to 80 percent of
the width. The director (`PopShotDirector`) goes to duels, hunted low-balloon karts, item hits, pops, gremlin bursts, knock-outs, the closing cocoa and the
winner; overviews are short establishing shots. Highlight shots from the shared rigs are post-processed: at most 12.5 m from the subject, at most 38 degrees
of elevation, aim within 3.2 m of the subject.

Clearance: every camera goes through `ClearCamera` (push out of terrain and solids, move toward the subject until `LineClear`, else a ring of candidate spots),
`AvoidKarts` (never inside a balloon bunch) and `KeepInGlobe`. Props (trees, houses, snowmen ...) near a camera or between camera and subject fade out
through `PopArenaScene.SetOcclusion` (dithered `Transparency`). `CameraSpots` (rails for the highlight director) are raycast-filtered at build time and the
dressing keeps out of their near cones.

The match logs `camera stats`: frames, share of wide shots, share of frames with the subject under 8 percent of the frame height, share occluded, and the
average subject height per shot kind.

Split screen: setting `rallySplitScreen` with 1 to 4 humans gives each human a chase camera (same policy as Rally); no highlights or replays there.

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
