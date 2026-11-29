# Audio — progress

Owner: audio module (`game/assets/audio/**`, `web/play/audio/**`, `tools/audio/**`, `docs/AUDIO.md`).
Reference: `docs/AUDIO.md` (ids, files, licenses, regeneration, known gaps). This file is the work log and resume notes.
Last updated 2026-11-29.

## Done

- `tools/audio` C# tool (`PeAudio`, net10.0): DSP core, instruments, 72 SFX ids (98 WAV files), 2 synthesized stings,
  4 synthesized stand-in music loops, 9 phone sounds, YuE2 take analysis, loop finder, mastering, manifest,
  `analysis.txt`, and the generated tables in `docs/AUDIO.md`.
- SFX in `game/assets/audio/sfx/` (WAV 48 kHz 16-bit; loops carry a `smpl` chunk).
- Music in `game/assets/audio/music/`: 5 tracks from YuE2 takes (`title`, `sizzle`, `glide_1..3`, `trapdoor`,
  `bumper`), 4 synthesized loops (`practice_synth`, `elephant_synth`, `ranking_synth`, `podium_synth`, aliased to the
  plain ids), stings `steal_sting`, `results_jingle_synth` (aliased to `results_jingle`).
- Phone sounds in `web/play/audio/` (`.m4a` + `.mp3`) with `manifest.json`.
- CC0 Kenney packs fetched by `tools/audio/fetch_kenney.sh` into `tools/audio/_downloads/kenney/` (git-ignored);
  license texts of the packs used are in `tools/audio/licenses/`.
- `PeAudio manifest` reports "No problems found" (levels, loop seams, every OGG checked against its master).

## Blocked: the GPU service stopped responding

- Takes are generated through the MusicGenerator studio on `m70-misdev` (project **"Party Elephant - game audio"**,
  id `0faac4c8923c`, in the `blhsing` account). `dgx01:8896` is firewalled to `m70-misdev`, so room b cannot call the
  GPU service directly; the studio's own web API is used instead (sign-in read in memory on room b from the
  MusicGenerator git-ignored config; nothing stored locally).
- Five takes finished normally (`title_c1`, `sizzle_c1`, `glide_c1`, `bumper_c1`, `trapdoor_c1`; about 2–3 min each).
- The sixth, **`elephant_c1`, has been in status `separating` (stem separation) since about 14:00 local** and was
  still there at 14:44. A cancel was requested through the studio at 14:14; it had no effect. While it sits there the
  GPU service reports `busy` and **no take from any studio user can run**. It was the second take submitted with
  stems on; the first one (`trapdoor_c1`) had completed in 121 s.
- Not done, on purpose: logging in to `dgx01` or restarting the service (outside "only submit jobs"). The service
  most likely needs a restart by its owner (`musicgen-yue2` user unit on dgx01).
- The queued `practice_c1` was cancelled and the pump loop stopped, so nothing of ours is waiting to run.
- Never submitted: `podium_c1`, `ranking_c1`, `results_c1`, every `_c2` candidate, `glide_hi_c1`, `title_vocal_c1/2`.

## Resume: music

1. Check the studio queue first (`.local/audio/pump.sh` prints `queue: waiting=… running=… gpuBusy=…`).
2. In `tools/audio/music/jobs.json` rename `elephant_c1` and `practice_c1` (for example to `…_c1b`): takes are matched
   by name and those two names now exist as stuck / cancelled takes.
3. `.local/audio/pump_body.ps1` is set to `stems = $false` again. With stems off the vocal-stem check is lost; with
   stems on, the hang above may come back. Decide after the service owner has looked at it.
4. `bash .local/audio/pump_loop.sh` submits (at most 2 active) and downloads finished takes to `D:\temp\pe_audio` on
   room b, every 80 s. `powershell -File .local/audio/fetch.ps1 -Names "x_c1.mp3,x_c1.abc,x_c1.vocals.mp3" -Dest
   tools\audio\candidates` copies files to the laptop (about 270 KB/s; fetch `.flac` only for winners).
5. `PeAudio analyze --loop tools/audio/candidates`, choose, edit `tools/audio/music/tracks.json`, then
   `PeAudio music`, `bash tools/audio/encode_music.sh`, `PeAudio manifest`. A track listed in `tracks.json` replaces
   the synthesized stand-in under the same id automatically.

The `.local/audio/*` helper scripts (`rb.ps1`, `mg_pre.ps1`, `pump*.sh`, `fetch.ps1`, `push.ps1`) are local-only
(git-ignored) and contain no secrets.

## Findings worth knowing

- **OggVorbisEncoder (managed) is not clean.** Against libvorbis on the same excerpt: errors up to 0.48 of full scale,
  18 dB signal-to-error below 150 Hz (libvorbis 0.12 and 34 dB), worse at higher quality, and streams that start
  1024 samples into the input. Music is therefore encoded with libvorbis (ffmpeg on room b) and SFX are WAV.
  Ashen Abyss (`Y:\tools\audio`) uses the same encoder at 44.1 kHz; that case was not tested here.
- CapCut's bundled ffmpeg cannot encode MP3 (`mp3_mf` fails) and has no libvorbis; it is fine for decoding, FLAC and AAC.
- YuE2 in "write" mode with `Instrumental, …` style and section-tag-only lyrics does produce an instrumental plan
  (the planned score has an empty vocal voice); the tempo in the plan can differ from the requested BPM
  (sizzle: asked 168, planned 134).

## Not verified

Listed under "Known gaps" in `docs/AUDIO.md`: nothing has been listened to, nothing has been played in Godot or on a
phone.
