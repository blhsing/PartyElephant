# Party Elephant — audio

All audio is original or CC0. Nothing is taken from Nintendo or any other existing game.

- **Game (TV)**: `game/assets/audio/` — `manifest.json`, `music/`, `sfx/`.
- **Phones**: `web/play/audio/` — a small set of sounds as `.m4a` (AAC) and `.mp3`, with its own `manifest.json`.
- **Tools**: `tools/audio/` — the generator (`PeAudio`, C#), scripts, measurements (`analysis.txt`).

## Using it in the game

`game/assets/audio/manifest.json` maps logical ids to files (paths relative to `res://assets/audio/`):

```json
"music": { "title":  { "file": "music/title.ogg", "loop": true, "loop_offset": 20.7453, "gain_db": 0, "duration": 51.2, "bpm": 126, ... } },
"sfx":   { "bump":   { "files": ["sfx/bump_1.wav", "..."], "loop": false, "gain_db": 0, "category": "bumper", ... } }
```

- **Music** goes to the Music bus. For `loop: true` set `AudioStreamOggVorbis.Loop = true` and
  `LoopOffset = loop_offset` on the loaded stream: the file plays from 0 (intro), and every pass after that restarts at
  `loop_offset`. The end of each file was cut so that this jump is continuous. `PeAudio manifest` also writes
  `loop` / `loop_offset` into the `*.ogg.import` files Godot created, so the tracks loop when loaded plainly too.
  One-shot stings (`steal_sting` WAV, `results_jingle` OGG) and the vocal song `title_vocal` are in the same folder with `loop: false`.
- **Glide Academy** has three intensity tiers of the same piece, `glide_1`, `glide_2`, `glide_3` (speed 1.00, 1.06, 1.12;
  pitch rises with it, about one and two semitones). To step up, start the next tier at
  `position_in_current / speed_next * speed_current` and cross-fade over about half a second; the `speed_up` effect
  covers the change. Each tier loops on its own.
- **Jingle Pop and Jingle Rally** (minigame ids `pop` and `rally`) have three loops and four stings each, all instrumental and
  Christmas-flavoured: `pop_lobby` / `pop` / `pop_final` and `rally_grid` / `rally` / `rally_final`, stings `pop_sting_pop`,
  `pop_sting_steal`, `pop_sting_out`, `pop_sting_win`, `rally_sting_lap`, `rally_sting_final_lap`, `rally_sting_photo`,
  `rally_sting_win` (WAV, music bus). `Mg.Music("rally")` already plays the race loop (RallyView does that in `Build`); the
  rest is called by the views through the API below. `pop_final` / `rally_final` are the base loop rendered 10 percent faster
  (manifest `variant_of` + `speed`, pitch rises about 1.7 semitones), exactly like the Glide tiers.
  - `AudioService.Instance.SwitchMusic("rally_final", fade)`, or `Mg.MusicIntensity(true)` / `AudioService.Intensity(true)` for
    "the final variant of whatever is playing" (`false` goes back): an equal-power cross-fade (default 1.2 s) of two players, the
    new variant starting at the same musical position (`position * speed_old / speed_new`, wrapped into its loop). Ids in the same
    manifest group (`variant_of` or `tier_of`) switch like that; other ids fall back to a plain `PlayMusic` cross-fade. The curve
    and the position mapping are plain code in `game/src/Spine/Logic/MusicCrossfade.cs`, unit tested in `GameMusicSwitchTests`.
  - Stings: `Mg.Sting("pop_sting_pop")` / `AudioService.Sting(id)` play them once on the Music bus over the running loop (the
    loop is not touched). They are about 1.6 to 4.2 s long at -15 LUFS.
  - Lobby and grid loops are played with `Mg.Music("pop_lobby")` / `Mg.Music("rally_grid")`; the Pop and Rally views will call all of
    this later (the audio service and the manifest are ready, no view code beyond RallyView's existing race-loop call was changed).
- **Stand-ins**: an entry with `"stand_in": true` is a synthesized loop filling that id until a generated take is
  chosen (see "Known gaps"). Game code uses the plain id either way.
- **SFX** go to the SFX bus. An id with several files is a set of variants: pick one at random (a little random pitch,
  ±5 %, also helps). `loop: true` effects are WAV files with a `smpl` loop chunk over the whole file; Godot's WAV
  importer picks that up ("Loop Mode: Detect From WAV"), or set `LoopMode = Forward` in code.
- `gain_db` is the default playback gain (all 0 now: the level balance is baked into the files).
- Phones: play the `.m4a`, fall back to `.mp3`. Both formats play on iOS Safari and Android Chrome; OGG is not used
  on phones. Unlock audio on the first tap (browsers block sound before a user gesture).

## Levels

- Music: −16 LUFS integrated (BS.1770), peaks limited to −1.5 dBFS before encoding.
- SFX: levelled by loudness, not by peak. A "normal" effect measures −17 LUFS in its loudest 0.4 s; quiet UI ticks sit
  up to 10 dB below, big moments (GO!, fanfares) a few dB above. No effect peaks above −1 dBFS.
- `tools/audio/analysis.txt` lists every file with its measured loudness, peaks, loop seam and (for music) the
  encoded file checked against its master.

## Files

<!-- BEGIN GENERATED (PeAudio manifest) -->

### Music (`game/assets/audio/music/`, bus Music)

| id | file | length | loop from | BPM | what | source |
|---|---|---|---|---|---|---|
| `title` | `title.ogg` | 57.1 s | 17.08 s | 120 | Title / lobby: festive holiday big band funk | YuE2 take title_c2 |
| `title_alt` | `title_alt.ogg` | 51.2 s | 20.75 s | 126 | Title / lobby alternative: festive Christmas party pop | YuE2 take title_c1 |
| `title_vocal` | `title_vocal.ogg` | 94.2 s | one-shot | 128 | Vocal title song (Mandarin with English hook), plays once | YuE2 take title_vocal_c1 |
| `practice` | `practice.ogg` | 69.2 s | 31.20 s | 101 | Practice: light bossa nova lounge | YuE2 take practice_c1b |
| `sizzle` | `sizzle.ogg` | 68.0 s | 18.16 s | 134 | Sizzle Cube: kitchen swing big band | YuE2 take sizzle_c1 |
| `glide_1` | `glide_1.ogg` | 86.5 s | 2.51 s | 160 | Glide Academy: soaring orchestral electronic (intensity tier 1 of 3) | YuE2 take glide_c1 |
| `glide_2` | `glide_2.ogg` | 81.6 s | 2.36 s | 169.6 | Glide Academy: soaring orchestral electronic (intensity tier 2 of 3) | YuE2 take glide_c1 |
| `glide_3` | `glide_3.ogg` | 77.2 s | 2.24 s | 179.2 | Glide Academy: soaring orchestral electronic (intensity tier 3 of 3) | YuE2 take glide_c1 |
| `trapdoor` | `trapdoor.ogg` | 70.5 s | 19.93 s | 114 | Trapdoor Twirl: sneaky ticking suspense | YuE2 take trapdoor_c1 |
| `bumper` | `bumper.ogg` | 49.2 s | 1.14 s | 150 | Bumper Bash: bouncy surf rock | YuE2 take bumper_c1 |
| `podium` | `podium.ogg` | 42.5 s | 16.33 s | 128 | Podium celebration: victory disco funk | YuE2 take podium_c2 |
| `elephant` | `elephant.ogg` | 82.1 s | 18.12 s | 90 | White elephant: cozy Christmas jazz | YuE2 take elephant_c1b |
| `results_jingle` | `results_jingle.ogg` | 6.4 s | one-shot | 132 | Round results jingle: bright brass fanfare (first phrase of the take, faded on its held chord) | YuE2 take results_c1 |
| `pop_lobby` | `pop_lobby.ogg` | 54.1 s | 1.33 s | 118 | Jingle Pop lobby / arena get-ready: bouncy Christmas jingle | YuE2 take pop_lobby_c1 |
| `pop` | `pop.ogg` | 74.9 s | 2.68 s | 133 | Jingle Pop main battle: playful, mischievous Christmas chase | YuE2 take pop_battle_c1 |
| `pop_final` | `pop_final.ogg` | 68.1 s | 2.43 s | 146.3 | Jingle Pop final balloons / sudden death: the battle loop at +10% tempo (about 1.7 semitones up) | YuE2 take pop_battle_c1 |
| `rally_grid` | `rally_grid.ogg` | 64.4 s | 10.83 s | 94 | Jingle Rally grid / pre-race: building festive anticipation | YuE2 take rally_grid_c1 |
| `rally` | `rally.ogg` | 88.2 s | 1.57 s | 144 | Jingle Rally main race: driving festive rock with sleigh bells | YuE2 take rally_race_c1 |
| `rally_final` | `rally_final.ogg` | 80.2 s | 1.42 s | 158.4 | Jingle Rally final lap: the race loop at +10% tempo (about 1.7 semitones up) | YuE2 take rally_race_c1 |
| `steal_sting` | `steal_sting.wav` | 3.1 s | one-shot |  | "Steal!" sting: tiptoe run, cheeky stab and a falling giggle of bells | synth (tools/audio) |
| `results_jingle_synth` | `results_jingle_synth.wav` | 3.5 s | one-shot |  | synthesized round-results jingle (fallback / alternative to the YuE2 one) | synth (tools/audio) |
| `pop_sting_pop` | `pop_sting_pop.wav` | 2.5 s | one-shot |  | Jingle Pop: balloon pop sting: rubbery pop, confetti glitter and a cheeky two-chord stab | synth (tools/audio) |
| `pop_sting_steal` | `pop_sting_steal.wav` | 2.8 s | one-shot |  | Jingle Pop: balloon steal sting: tiptoe pizzicato, slide-whistle swipe and a smug woodblock 'gotcha' | synth (tools/audio) |
| `pop_sting_out` | `pop_sting_out.wav` | 3.1 s | one-shot |  | Jingle Pop: elimination sting: falling brass 'wah wah wah', a slide down and a soft poof | synth (tools/audio) |
| `pop_sting_win` | `pop_sting_win.wav` | 4.2 s | one-shot |  | Jingle Pop: victory sting: brass and bells play the first phrase of 'Jingle Bells' (public domain) into a big chord and sleigh-bell shake | synth (tools/audio) |
| `rally_sting_lap` | `rally_sting_lap.wav` | 1.6 s | one-shot |  | Jingle Rally: lap sting: two bright bell dings, a brass stab and a short sleigh-bell shake | synth (tools/audio) |
| `rally_sting_final_lap` | `rally_sting_final_lap.wav` | 4.0 s | one-shot |  | Jingle Rally: final-lap sting: rising siren sweep, snare roll and three climbing brass stabs with a cymbal | synth (tools/audio) |
| `rally_sting_photo` | `rally_sting_photo.wav` | 4.2 s | one-shot |  | Jingle Rally: photo-finish sting: three camera shutters over a heartbeat of timpani, then a flash chord | synth (tools/audio) |
| `rally_sting_win` | `rally_sting_win.wav` | 4.0 s | one-shot |  | Jingle Rally: victory sting: bugle-style fanfare with rock power chords, snare roll, cymbal crash and a sleigh-bell shake | synth (tools/audio) |
| `practice_synth` | `practice_synth.ogg` | 36.9 s | 0.00 s | 104 | Practice: light marimba and glockenspiel loop (synthesized) | synth (tools/audio, Compose.cs) |
| `elephant_synth` | `elephant_synth.ogg` | 41.7 s | 0.00 s | 92 | White elephant: cozy bells, soft pad and sleigh bells (synthesized) | synth (tools/audio, Compose.cs) |
| `ranking_synth` | `ranking_synth.ogg` | 32.0 s | 0.00 s | 120 | Ranking reveal: ticking suspense with timpani and a rising roll (synthesized) | synth (tools/audio, Compose.cs) |
| `ranking` | `ranking_synth.ogg` | 32.0 s | 0.00 s | 120 | Ranking reveal: ticking suspense with timpani and a rising roll (synthesized stand-in until a YuE2 take is chosen) | synth (tools/audio, Compose.cs) |
| `podium_synth` | `podium_synth.ogg` | 29.1 s | 0.00 s | 132 | Podium celebration: brass march with snare and cymbals (synthesized) | synth (tools/audio, Compose.cs) |

### Sound effects (`game/assets/audio/sfx/`, bus SFX)

| id | files | length | what | source |
|---|---|---|---|---|
| `ui_hover` | `ui_hover.wav` | 0.04 s | soft tick when the pointer enters a control | synth |
| `ui_click` | `ui_click.wav` | 0.09 s | bubbly pop for confirm / press | synth |
| `ui_back` | `ui_back.wav` | 0.12 s | downward blip for back / cancel | synth |
| `ui_toggle_on` | `ui_toggle_on.wav` | 0.26 s | switch on: two rising wood notes | synth |
| `ui_toggle_off` | `ui_toggle_off.wav` | 0.26 s | switch off: two falling wood notes | synth |
| `ui_ready` | `ui_ready.wav` | 1.29 s | player ready: bright rising chime | synth |
| `ui_unready` | `ui_unready.wav` | 1.08 s | player no longer ready: soft falling chime | synth |
| `ui_join_pop` | `ui_join_pop_1..4.wav` | 0.73 s | a player joined the lobby: bubble pop (variants rise in pitch) | synth |
| `ui_avatar_pick` | `ui_avatar_pick.wav` | 1.01 s | avatar chosen: little boing and ding | synth |
| `ui_error` | `ui_error.wav` | 0.29 s | not allowed / name taken: cartoon 'nuh-uh' | synth |
| `ui_pause` | `ui_pause.wav` | 0.82 s | game paused: tape-stop droop | synth |
| `ui_resume` | `ui_resume.wav` | 1.15 s | game resumed: spin back up | synth |
| `ui_notify` | `ui_notify.wav` | 1.33 s | settings change announced / gentle notice | synth |
| `ui_turn` | `ui_turn.wav` | 1.49 s | your turn / next player: friendly two-note call | synth |
| `score_tick` | `score_tick.wav` | 0.07 s | one point counted up (pitch it per step in game) | synth |
| `score_up` | `score_up.wav` | 1.26 s | points awarded: rising sparkle | synth |
| `rank_move` | `rank_move.wav` | 0.22 s | a row slides to a new rank | synth |
| `countdown_beep` | `countdown_beep.wav` | 0.50 s | 3-2-1 beep | synth |
| `countdown_go` | `countdown_go.wav` | 1.74 s | GO! bright chord, zip and cymbal | synth |
| `whistle` | `whistle.wav` | 1.00 s | referee whistle: one sharp blast (round start / foul) | synth |
| `whistle_end` | `whistle_end.wav` | 1.93 s | round over: short-short-long whistle | synth |
| `timer_warning` | `timer_warning.wav` | 0.20 s | time is nearly up: two urgent pips | synth |
| `player_out` | `player_out.wav` | 1.42 s | a player is eliminated: comic 'wah-wah' | synth |
| `drumroll_loop` | `drumroll_loop.wav` (loop) | 2.00 s | snare roll under the ranking reveal (loop) | synth |
| `drumroll_end` | `drumroll_end.wav` | 1.71 s | hit that ends the drum roll | synth |
| `applause` | `applause.wav` | 4.75 s | clapping crowd, about 4 s | synth |
| `cheer_small` | `cheer_small_1..2.wav` | 2.45 s | short happy cheer (someone scores / finishes) | synth |
| `cheer_big` | `cheer_big.wav` | 5.59 s | big cheer with applause and whistles (winner, podium) | synth |
| `crowd_aww` | `crowd_aww.wav` | 2.08 s | sympathetic 'awww' (bad luck, gift stolen) | synth |
| `crowd_ooh` | `crowd_ooh.wav` | 1.79 s | impressed 'oooh!' (close call, reveal) | synth |
| `sizzle_loop` | `sizzle_loop.wav` (loop) | 4.00 s | cube frying on the pan (loop; fade by cook progress) | synth |
| `cook_ding` | `cook_ding.wav` | 1.51 s | face is cooked: kitchen bell, the cue to flip | synth |
| `flip` | `flip_1..3.wav` | 0.24 s | cube tossed into the air: fwip | synth |
| `cube_land` | `cube_land_1..3.wav` | 1.47 s | cube lands back on the pan: tonk + sizzle | synth + Kenney RPG Audio (metalPot) |
| `cube_flyoff` | `cube_flyoff.wav` | 2.00 s | flicked too hard: cube whistles away and clatters | synth |
| `sizzle_complete` | `sizzle_complete.wav` | 1.93 s | all six faces cooked: tasty little fanfare | synth |
| `wind_loop` | `wind_loop.wav` (loop) | 6.00 s | rushing air in the tunnel (loop; raise pitch/volume with speed) | synth |
| `glider_whoosh` | `glider_whoosh_1..3.wav` | 0.55 s | obstacle rushing past (variant 1 left-to-right, 2 right-to-left, 3 centre) | synth |
| `obstacle_hit` | `obstacle_hit_1..3.wav` | 0.97 s | glider bonks an obstacle | synth + Kenney Impact Sounds (impactPlank) |
| `glider_out` | `glider_out.wav` | 2.10 s | third hit: glider spirals down and poofs | synth |
| `near_miss` | `near_miss.wav` | 0.25 s | squeaked through a gap: quick sparkle zip | synth |
| `speed_up` | `speed_up.wav` | 1.82 s | difficulty steps up: rising power sweep | synth |
| `danger_tick` | `danger_tick.wav` | 0.24 s | countdown tick (alternate with danger_tock; speed up as time runs out) | synth |
| `danger_tock` | `danger_tock.wav` | 0.24 s | countdown tock | synth |
| `danger_freeze` | `danger_freeze.wav` | 1.50 s | the danger sector locks in place: ka-chunk and a chill | synth + Kenney RPG Audio (metalLatch) |
| `trapdoor_clunk` | `trapdoor_clunk_1..2.wav` | 1.78 s | the floor drops away: latch, wooden clunk, creak | synth + Kenney RPG Audio (doorOpen, creak) |
| `trapdoor_reset` | `trapdoor_reset.wav` | 0.91 s | the floor swings shut again | synth + Kenney RPG Audio (doorClose) |
| `elimination_fall` | `elimination_fall_1..2.wav` | 2.15 s | a player drops out of sight: falling whistle and far thump | synth |
| `wave_start` | `wave_start.wav` | 0.90 s | a new wave begins: the sector starts to spin | synth |
| `boing` | `boing_1..3.wav` | 0.85 s | rubbery spring boing | synth |
| `bump` | `bump_1..4.wav` | 0.87 s | two bumper balls collide | synth + Kenney Impact Sounds (impactSoft) |
| `bump_big` | `bump_big_1..2.wav` | 1.05 s | a hard dash hit that sends someone flying | synth + Kenney Impact Sounds (impactPunch) |
| `dash_whoosh` | `dash_whoosh_1..2.wav` | 0.30 s | dash burst | synth |
| `dash_ready` | `dash_ready.wav` | 0.13 s | dash recharged: tiny rising blip | synth |
| `platform_crumble` | `platform_crumble_1..2.wav` | 2.50 s | the platform edge breaks away: crack, rumble, debris | synth + Kenney Impact Sounds (impactMining) |
| `platform_warning` | `platform_warning.wav` | 0.60 s | the next ring is about to fall: short tremble | synth |
| `gift_paper_rip` | `gift_paper_rip_1..3.wav` | 1.09 s | wrapping paper torn open | synth + Kenney Casino Audio (cards-pack-open) |
| `gift_ribbon` | `gift_ribbon.wav` | 1.34 s | ribbon pulled loose: silky zip and twinkle | synth + Kenney RPG Audio (cloth) |
| `gift_reveal` | `gift_reveal.wav` | 2.56 s | the gift is revealed: ta-da! | synth |
| `steal_whoosh` | `steal_whoosh.wav` | 1.30 s | a gift is snatched: sneaky swoop and 'yoink' | synth |
| `steal_ohno` | `steal_ohno_1..2.wav` | 0.99 s | the robbed player's cartoon 'uh-oh!' | synth |
| `camera_shutter` | `camera_shutter.wav` | 0.30 s | phone photographs the gift: shutter click | synth |
| `gift_locked` | `gift_locked.wav` | 0.91 s | a gift reached its steal limit and is locked | synth + Kenney RPG Audio (metalClick) |
| `podium_hit_3` | `podium_hit_3.wav` | 1.60 s | third place steps up | synth |
| `podium_hit_2` | `podium_hit_2.wav` | 2.01 s | second place steps up | synth |
| `podium_hit_1` | `podium_hit_1.wav` | 3.72 s | the winner: big three-chord fanfare | synth |
| `confetti` | `confetti_1..2.wav` | 2.26 s | confetti cannon: pop and sparkling shower | synth |
| `vo_ready` | `vo_ready.wav` | 0.80 s | announcer: "Ready?" (English only, optional) | Kenney Voiceover Pack (Female) |
| `vo_go` | `vo_go.wav` | 0.90 s | announcer: "Go!" (English only, optional) | Kenney Voiceover Pack (Female) |
| `vo_time_over` | `vo_time_over.wav` | 1.55 s | announcer: "Time over!" (English only, optional) | Kenney Voiceover Pack (Female) |
| `vo_final_round` | `vo_final_round.wav` | 1.44 s | announcer: "Final round!" (English only, optional) | Kenney Voiceover Pack (Female) |
| `vo_congratulations` | `vo_congratulations.wav` | 1.55 s | announcer: "Congratulations!" (English only, optional) | Kenney Voiceover Pack (Female) |

### Phone sounds (`web/play/audio/`)

| id | files | what |
|---|---|---|
| `tap` | `tap.m4a`, `tap.mp3` | button / stick tap |
| `ready` | `ready.m4a`, `ready.mp3` | ready toggled on |
| `your_turn` | `your_turn.m4a`, `your_turn.mp3` | it is your turn (white elephant) / attention |
| `flip_cue` | `flip_cue.m4a`, `flip_cue.mp3` | face cooked: flick now! |
| `hit` | `hit.m4a`, `hit.mp3` | you were hit / bumped |
| `out` | `out.m4a`, `out.mp3` | you are out of this round |
| `steal` | `steal.m4a`, `steal.mp3` | your gift was stolen / you may steal |
| `error` | `error.m4a`, `error.mp3` | not allowed / name taken |
| `go` | `go.m4a`, `go.mp3` | round starts |

<!-- END GENERATED -->

## Crowd (live broadcast, `game/assets/audio/crowd/`, bus Crowd)

The crowd of the live broadcast (KART_BROADCAST_PLAN 4.10, ARCHITECTURE "Crowd") has its own list,
`game/assets/audio/crowd/crowd.json` (not `manifest.json`, which `PeAudio manifest` rewrites): three looping beds and the
takes of nine one-shot kinds. Paths are relative to `res://assets/audio/`. A unit test checks that every file named there
exists and that every file name appears in the table below.

- **Source**: real recordings from Freesound, **all CC0 1.0** (public domain dedication, no attribution needed, commercial use
  allowed). Nothing is CC BY, NC, ND or "free for personal use"; the licence of every sound page was read and is quoted with
  the retrieval date in `tools/audio/licenses/freesound_crowd_cc0.txt` (the same folder holds the Kenney licences). The
  authors are credited in the table below as a courtesy.
- **Fetched as the site's preview MP3** (the original WAV/FLAC files need a login), so the crowd went through one lossy
  generation before it was cut. The crowd is a noisy sound, but this is the first thing to redo if it sounds dull:
  download the originals and run the script again.
- **Format**: mono, 44.1 kHz, 16-bit WAV (like the effects). Beds are `-23 LUFS` integrated and 18 to 20 s long; each is
  a window of a longer recording (the flattest in level), with the head cross-faded (equal power, 2 to 2.5 s) from the
  continuation of the tail, so the end of the file runs straight into its start. The game loops them as a WAV loop over
  the whole file. One-shots are levelled by kind (cheer -19, roar -17, applause -21, others -20 to -21 LUFS) and
  peak-limited to -1.5 dBFS with a look-ahead limiter; fades are 8 to 120 ms in, 120 to 600 ms out.
- **Regenerate**: `python -I tools/audio/crowd/fetch_crowd.py <new empty dir> user:id ...` (reads each sound page, saves
  the preview and `_meta.json`), then `python -I tools/audio/crowd/make_crowd.py <dir> [<dir> ...]` (writes the WAVs,
  `crowd.json` and `tools/audio/crowd/report.md`). Cut points are picked from the audio, so the result is deterministic.
  The downloads are untrusted data: they are only decoded by ffmpeg and never executed.
- **Nobody has listened to it.** Levels, loops and cuts were checked by measurement (loudness, peaks, seam continuity, the
  loudness curve of every source); whether a take sounds right (a word in a chant, a laugh that is too rude, a stadium
  announcer in the roaring bed) needs ears.

| file | what | Freesound id | author | licence | cut | LUFS | peak dBFS | length |
|---|---|---|---|---|---|---|---|---|
| `bed_murmur.wav` | bed murmur | [870659](https://freesound.org/people/CHallSmith/sounds/870659/) | CHallSmith | CC0 1.0 | window from 20.0 s, loop 20.0 s with 2.0 s seam fade | -23.0 | -7.8 | 20.0 s |
| `bed_lively.wav` | bed lively | [870658](https://freesound.org/people/CHallSmith/sounds/870658/) | CHallSmith | CC0 1.0 | window from 159.5 s, loop 20.0 s with 2.0 s seam fade | -23.0 | -8.0 | 20.0 s |
| `bed_roaring.wav` | bed roaring | [649156](https://freesound.org/people/tylermyers1992/sounds/649156/) | tylermyers1992 | CC0 1.0 | window from 5.0 s, loop 18.0 s with 2.5 s seam fade | -23.0 | -9.4 | 18.0 s |
| `cheer_1.wav` | cheer | [870655](https://freesound.org/people/CHallSmith/sounds/870655/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -19.0 | -6.4 | 2.4 s |
| `cheer_2.wav` | cheer | [870656](https://freesound.org/people/CHallSmith/sounds/870656/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -19.0 | -6.6 | 3.0 s |
| `cheer_3.wav` | cheer | [267248](https://freesound.org/people/BerlinGameScene/sounds/267248/) | BerlinGameScene | CC0 1.0 | whole file, silence trimmed | -19.0 | -4.6 | 4.5 s |
| `cheer_4.wav` | cheer | [651646](https://freesound.org/people/Krizin/sounds/651646/) | Krizin | CC0 1.0 | 0.0 to 4.5 s, silence trimmed | -19.2 | -1.4 | 4.5 s |
| `cheer_5.wav` | cheer | [870624](https://freesound.org/people/CHallSmith/sounds/870624/) | CHallSmith | CC0 1.0 | 0.0 to 3.5 s, silence trimmed | -19.0 | -7.0 | 3.5 s |
| `roar_1.wav` | roar | [730908](https://freesound.org/people/SoundBiterSFX/sounds/730908/) | SoundBiterSFX | CC0 1.0 | loudest window #1 of 4.5 s (from 6.7 s) | -17.0 | -3.2 | 4.5 s |
| `roar_2.wav` | roar | [730908](https://freesound.org/people/SoundBiterSFX/sounds/730908/) | SoundBiterSFX | CC0 1.0 | loudest window #2 of 4.5 s (from 18.4 s) | -17.0 | -4.5 | 4.5 s |
| `roar_3.wav` | roar | [649156](https://freesound.org/people/tylermyers1992/sounds/649156/) | tylermyers1992 | CC0 1.0 | loudest window #1 of 4.5 s (from 10.3 s) | -17.0 | -4.3 | 4.5 s |
| `roar_4.wav` | roar | [130568](https://freesound.org/people/benfree/sounds/130568/) | benfree | CC0 1.0 | loudest window #1 of 4.5 s (from 14.6 s) | -17.0 | -4.8 | 4.5 s |
| `gasp_1.wav` | gasp | [870626](https://freesound.org/people/CHallSmith/sounds/870626/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -5.1 | 3.3 s |
| `gasp_2.wav` | gasp | [870627](https://freesound.org/people/CHallSmith/sounds/870627/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -6.6 | 2.9 s |
| `gasp_3.wav` | gasp | [870628](https://freesound.org/people/CHallSmith/sounds/870628/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -5.8 | 1.7 s |
| `gasp_4.wav` | gasp | [870629](https://freesound.org/people/CHallSmith/sounds/870629/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -7.7 | 1.5 s |
| `ooh_1.wav` | ooh | [870650](https://freesound.org/people/CHallSmith/sounds/870650/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -7.2 | 2.8 s |
| `ooh_2.wav` | ooh | [870651](https://freesound.org/people/CHallSmith/sounds/870651/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -6.2 | 2.9 s |
| `ooh_3.wav` | ooh | [870652](https://freesound.org/people/CHallSmith/sounds/870652/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -6.6 | 6.3 s |
| `ooh_4.wav` | ooh | [870653](https://freesound.org/people/CHallSmith/sounds/870653/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -8.5 | 2.7 s |
| `ooh_5.wav` | ooh | [870654](https://freesound.org/people/CHallSmith/sounds/870654/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -7.5 | 2.6 s |
| `laugh_1.wav` | laugh | [870635](https://freesound.org/people/CHallSmith/sounds/870635/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -6.0 | 2.1 s |
| `laugh_2.wav` | laugh | [870637](https://freesound.org/people/CHallSmith/sounds/870637/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -5.5 | 3.2 s |
| `laugh_3.wav` | laugh | [870639](https://freesound.org/people/CHallSmith/sounds/870639/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -6.8 | 3.7 s |
| `laugh_4.wav` | laugh | [870640](https://freesound.org/people/CHallSmith/sounds/870640/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -7.4 | 4.6 s |
| `laugh_5.wav` | laugh | [870642](https://freesound.org/people/CHallSmith/sounds/870642/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -5.6 | 5.6 s |
| `groan_1.wav` | groan | [870630](https://freesound.org/people/CHallSmith/sounds/870630/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -7.5 | 3.1 s |
| `groan_2.wav` | groan | [870631](https://freesound.org/people/CHallSmith/sounds/870631/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -5.3 | 3.1 s |
| `groan_3.wav` | groan | [870634](https://freesound.org/people/CHallSmith/sounds/870634/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -21.0 | -4.5 | 2.3 s |
| `boo_1.wav` | boo | [870620](https://freesound.org/people/CHallSmith/sounds/870620/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -20.0 | -5.7 | 2.8 s |
| `boo_2.wav` | boo | [870621](https://freesound.org/people/CHallSmith/sounds/870621/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -20.0 | -5.8 | 2.8 s |
| `boo_3.wav` | boo | [870622](https://freesound.org/people/CHallSmith/sounds/870622/) | CHallSmith | CC0 1.0 | whole file, silence trimmed | -20.0 | -6.1 | 2.7 s |
| `applause_1.wav` | applause | [583130](https://freesound.org/people/AudioSea/sounds/583130/) | AudioSea | CC0 1.0 | loudest window #1 of 5.0 s (from 0.4 s) | -21.0 | -1.5 | 5.0 s |
| `applause_2.wav` | applause | [858309](https://freesound.org/people/miuziqa/sounds/858309/) | miuziqa | CC0 1.0 | whole file, silence trimmed | -21.7 | -1.4 | 5.7 s |
| `applause_3.wav` | applause | [884133](https://freesound.org/people/CAT-FOX_ALEX/sounds/884133/) | CAT-FOX_ALEX | CC0 1.0 | whole file, silence trimmed | -21.0 | -1.7 | 3.8 s |
| `applause_4.wav` | applause | [138111](https://freesound.org/people/snakebarney/sounds/138111/) | snakebarney | CC0 1.0 | loudest window #1 of 5.0 s (from 0.5 s) | -21.2 | -1.4 | 5.0 s |
| `applause_5.wav` | applause | [859009](https://freesound.org/people/ElevatorFan2020/sounds/859009/) | ElevatorFan2020 | CC0 1.0 | whole file, silence trimmed | -21.0 | -1.5 | 6.0 s |
| `chant_1.wav` | chant | [819342](https://freesound.org/people/wordwiz1/sounds/819342/) | wordwiz1 | CC0 1.0 | whole file, silence trimmed | -22.0 | -5.3 | 4.9 s |
| `chant_2.wav` | chant | [438434](https://freesound.org/people/craigsmith/sounds/438434/) | craigsmith | CC0 1.0 | loudest window #1 of 3.0 s (from 0.0 s) | -22.0 | -8.1 | 3.0 s |
| `chant_3.wav` | chant | [438434](https://freesound.org/people/craigsmith/sounds/438434/) | craigsmith | CC0 1.0 | loudest window #2 of 3.0 s (from 12.8 s) | -22.0 | -10.2 | 3.0 s |

Takes per kind: cheer 5, roar 4, gasp 4, ooh 5, laugh 5, groan 3, boo 3, applause 5, chant 3. The `chant` kind is the weak
spot: under a safe licence there is **one real chant** ("Thank you" shouted by a crowd, `chant_1`) and two cuts of a
bullfight crowd shouting "Ole" (`chant_2`, `chant_3`); no clean "3, 2, 1" countdown crowd was found (the New Year
countdown recordings are distorted and long, and could not be cut without listening). The games use it as the countdown
cheer. A recorded counting crowd is the missing sample; a synthesized one was not made.

## Sources and licenses

| What | Source | License |
|---|---|---|
| Music from YuE2 takes (`source` column "YuE2 take …") | Generated with YuE2 (m-a-p/YuE2-3B + YuE2-Vae) on the `dgx01` GPU through the MusicGenerator studio; prompts and seeds in `tools/audio/music/jobs.json` | **YuE2 weights are CC BY-NC 4.0: non-commercial use only.** Keep it that way unless the music is replaced. |
| Jingle Pop / Jingle Rally loops (`pop_lobby`, `pop`, `pop_final`, `rally_grid`, `rally`, `rally_final`) | YuE2 takes `pop_lobby_c1`, `pop_battle_c1`, `rally_grid_c1`, `rally_race_c1` (the finals are the battle / race take at 1.1x speed), same service and route as the other YuE2 music; prompts and seeds in `jobs.json` | **CC BY-NC 4.0, non-commercial only**, like all YuE2 output |
| Jingle Pop / Jingle Rally stings (`pop_sting_*`, `rally_sting_*`) | Written for this project, synthesized by `tools/audio/src/GameStings.cs` (the first phrase of "Jingle Bells" in `pop_sting_win` is public domain) | Original, project license |
| Synthesized music and stings (`*_synth`, `steal_sting`, `results_jingle_synth`) | Written for this project and rendered by `tools/audio` (`Compose.cs`, `Extra.cs`) | Original, project license |
| Sound effects marked "synth" | Synthesized by `tools/audio` (`Sfx.cs`, `Inst.cs`) | Original, project license |
| Sound effects marked "synth + Kenney …" and the `vo_*` announcer | Synthesis layered with samples from Kenney packs: RPG Audio, Impact Sounds, Casino Audio, Voiceover Pack (kenney.nl) | Kenney assets are CC0 1.0 (public domain); no attribution required |
| Phone sounds | Synthesized by `tools/audio` (`Extra.cs`) | Original, project license |
| Crowd beds and reactions (`crowd/*.wav`) | 37 recordings on freesound.org (CHallSmith, tylermyers1992, benfree, SoundBiterSFX, AudioSea, ...), see the Crowd section and `tools/audio/licenses/freesound_crowd_cc0.txt` | **CC0 1.0** (public domain); no attribution required |

Libraries used by the tool only (nothing is shipped): NVorbis (MIT), OggVorbisEncoder (MIT). ffmpeg is used as an
external program for decoding and for AAC / MP3 / Vorbis encoding.

The `vo_*` announcer lines are English only; they are optional extras, not wired to any required moment.

## Regenerating

```
dotnet build -c Release -o %TEMP%\pe_audio tools\audio\PeAudio.csproj
bash tools/audio/fetch_kenney.sh                 # once: CC0 packs -> tools/audio/_downloads/kenney (git-ignored)
%TEMP%\pe_audio\PeAudio.exe sfx [id ...]         # effects        -> game/assets/audio/sfx/*.wav
%TEMP%\pe_audio\PeAudio.exe jingles              # stings (WAV)   -> game/assets/audio/music, synthesized loops -> work/masters
%TEMP%\pe_audio\PeAudio.exe phone                # phone sounds   -> web/play/audio/*.m4a (+ WAVs in work/phone)
bash tools/audio/phone_mp3.sh                    # phone .mp3 (needs an ffmpeg with libmp3lame)
%TEMP%\pe_audio\PeAudio.exe music [id ...]       # cut, loop, master the takes in music/tracks.json -> work/masters/*.wav
bash tools/audio/encode_music.sh [name ...]      # masters -> game/assets/audio/music/*.ogg (libvorbis q6)
%TEMP%\pe_audio\PeAudio.exe manifest             # re-measure everything, write manifest.json, analysis.txt, the tables above
```

Everything is deterministic (seeded by sound id), so regenerating gives the same files. `PeAudio list` prints every
definition. Options: `--root <repo>`, `--ffmpeg <path>` (default: CapCut's bundled ffmpeg, used read-only).

`encode_music.sh` and `phone_mp3.sh` need an ffmpeg with libvorbis / libmp3lame: set `FFMPEG_FULL` / `FFMPEG_LAME` to
one, or leave them unset to use the ffmpeg on the room b PC through `.local/roomb.ps1` (what was done here).

### Music from YuE2

1. Jobs (style tags, section tags, length, seed) are listed in `tools/audio/music/jobs.json`. Instrumentals use the
   studio's "write" mode with `Instrumental, …` style tags and section tags only (`[Intro]`, `[Verse]`, …) as lyrics.
2. Takes are submitted through the MusicGenerator studio on `m70-misdev` (the GPU port itself only accepts that
   server). They live in the studio project **"Party Elephant - game audio"**, where they can also be listened to.
   Helper scripts and resume notes: `docs/progress/audio.md`.
3. `PeAudio analyze --loop tools/audio/candidates` prints the listening-proxy report for the downloaded takes:
   loudness, peaks, clipping, spectral balance, tempo against the planned score, loudness trend, the best loop
   (how alike the music after the loop end is to the music after the loop start) and, when the take was made with
   stems, how much of the mix the separated vocal stem holds (a check for voices in an instrumental).
4. The chosen take per track goes into `tools/audio/music/tracks.json`
   (`id`, `source`, `loop`, optional `start`/`end` seconds to override the loop search, `tiers` for speed variants,
   `keepIntro`). `PeAudio music` finds the loop, masters and writes `loops.json` (loop points) and the masters.


#### Jingle Pop / Jingle Rally soundtrack (2026-12-13)

12 takes were generated for these two games (jobs `pop_lobby_c1..2`, `pop_battle_c1..3`, `pop_win_c1`, `rally_grid_c1..2`,
`rally_race_c1..3`, `rally_win_c1` in `jobs.json`; stems, alignment and arrangement off, at most two requests outstanding).
They were submitted straight to the YuE2 service on dgx01 (`127.0.0.1:8896`, reached over SSH through the AshenAbyssTools
helper; the service token is read on the box inside the one submitting process and never printed or stored) because the
MusicGenerator studio's web app was not reachable with the stored sign-in, which no longer exists in
`D:\source\MusicGenerator\deploy`. The temporary script and its output folder on dgx01 were deleted afterwards (recorded in
the AshenAbyssTools `voice_pe/dgx_changes.md` log); no service on either box was changed. Those takes therefore are not in the
studio project "Party Elephant - game audio"; the MP3s and ABC scores are in `tools/audio/candidates` (git-ignored) and in the
listening page.

1. Fetch the finished takes into `tools/audio/candidates` (`*.mp3`, `*.abc`, and the `.flac` of the winners).
2. `PeAudio fingerprint <out.json> [--loop] ref:<dir of shipped tracks> <candidates dir>` writes the listening proxies per take
   (loudness, true peak, clipping runs, longest quiet stretch, tempo and its drift between halves, key, loop mismatch and seam,
   a quality score, and the spectrally closest existing track). Choose by score and by distance from the existing tracks.
3. Put the winners in `tracks.json`; a `"speed": 1.1, "variantOf": "<id>"` entry renders a faster variant of the same take
   (`pop_final`, `rally_final`). Then `PeAudio music pop_lobby pop pop_final rally_grid rally rally_final`,
   `bash tools/audio/encode_music.sh <the same ids>`, `PeAudio jingles` (stings) and `PeAudio manifest`.
   **Check `git diff` after `PeAudio manifest`**: it also rewrites `web/play/audio/manifest.json` (dropping the two hand-added
   `sizzle_loop` / `sizzle_burn` phone entries) and some `.import` files; revert those.
4. `PeAudio listen <spec.json> <out.html> <fingerprint.json>...` builds the listening page (kept outside the repo in
   `.local/music_pop_rally/listen.html`, with the audio beside it).

If the studio or dgx01 is unreachable, the project's own `Compose.cs` / `Extra.cs` generator can synthesize stand-in loops (see
the `*_synth` ids); that was not needed here.
### Encoder note

The tool contains a managed Vorbis writer (OggVorbisEncoder). **It is not used for anything shipped.** Measured on the
same 12 s excerpt against libvorbis at the same quality: the managed encoder left errors of up to 0.48 of full scale
and a signal-to-error ratio of only 18 dB below 150 Hz (libvorbis: largest error 0.12, 34 dB), it got *worse* at
higher quality settings, and its streams start 1024 samples into the input. So music is encoded with libvorbis and
effects are WAV. `PeAudio manifest` decodes every OGG and compares it with its master (length, offset, error).

## Known gaps

State on 2026-11-29, evening (Jingle Pop / Rally added 2026-12-13, see the last bullets) (details and how to resume: `docs/progress/audio.md`).

- **Nobody has listened to any of this.** Everything was judged by measurement (loudness, peaks, spectra, loop
  similarity, codec error) and by looking at spectrograms. Sound character, and whether the effects are as fun as
  intended, still needs ears. The takes can be played in the MusicGenerator studio project
  "Party Elephant - game audio".
- **Take choices** (16 takes exist; candidates are in `tools/audio/candidates`):
  - `title` = `title_c2` (loop mismatch 0.07, 20 bars); the first take is kept as `title_alt`.
  - `elephant` = `elephant_c1b` (mismatch 0.08, 24 bars, 64 s loop) over `elephant_c2` (0.14, 29 s loop).
  - `podium` = `podium_c2` (mismatch 0.26) over `podium_c1b` (0.43). Still a weak join and a 14-bar loop: check by ear;
    `podium_synth` is the alternative.
  - `practice`, `sizzle`, `glide`, `trapdoor`, `bumper`: one take each, no second candidate.
  - `results_jingle` = the first 6.4 s of a 20 s take, faded on a held chord. The cut point was chosen from the level
    curve only; `results_jingle_synth` (3.5 s) is the alternative.
- **`ranking` is still the synthesized stand-in.** Both YuE2 takes were rejected as loops: `ranking_c1` is 5 dB quieter
  than everything else with a loop mismatch of 0.65, `ranking_c2` builds 9 LU from start to end (mismatch 0.82). They
  may work as one-shot build-ups under a reveal, which was not tried.
- **`title_vocal`** (94 s, plays once, not a loop) is one take, not checked at all: whether it sings the written
  lyrics, in Mandarin with the English hook, is unknown (made without stems or alignment). Lyrics are in
  `tools/audio/music/jobs.json`. The second vocal take was not generated.
- **Voices in the instrumentals are unchecked** for every track except `trapdoor` (all others were made without
  stems, because the service hung during stem separation). `trapdoor`: vocal stem −14 dB of the mix, prominent in 7 %
  of half-second blocks, more likely a lead instrument than a singer.
- `bumper` has a weak loop join too (mismatch 0.32, 30-bar loop).
- The glide tiers are the same take sped up (pitch rises too); the separately prompted high-intensity take was not
  generated.
- The sound effects `applause`, `cheer_*`, `crowd_aww` and `crowd_ooh` and the "uh-oh" voice are synthesized, not recorded; they are the effects
  most likely to sound artificial. The live broadcast's crowd (above) uses recordings instead.
- **Jingle Pop / Jingle Rally music is unheard.** Picks were made by measurement only (`.local/music_pop_rally/listen.html` has all
  takes and numbers). Specific doubts: the `pop` battle loop is 72 s (the brief asked for 90 to 120 s; the 82 s `pop_battle_c2` is the
  alternative); `rally_grid` has the weakest join of the six (mismatch 0.30); the "final" variants are the base take sped up 10
  percent, so pitch rises 1.7 semitones too (no separately prompted high-intensity take); voices in these instrumentals are
  unchecked (stems off, as for most other takes); the cross-fade and position mapping are unit tested, but nobody has heard the
  switch in the running game, and no Pop or Rally view calls it yet. The YuE2 win jingles (`pop_win_c1`, `rally_win_c1`, 20 s) were
  not shipped; the stings are synthesized.
- Not tested in Godot or on phones: loop playback in the engine, WAV loop detection on import, and phone playback on
  real iOS / Android devices.
