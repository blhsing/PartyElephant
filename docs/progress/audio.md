# Audio — progress

Owner: audio module (`game/assets/audio/**`, `web/play/audio/**`, `tools/audio/**`, `docs/AUDIO.md`).
Reference: `docs/AUDIO.md` (ids, files, licenses, regeneration, known gaps). This file is the work log and resume notes.
Last updated 2026-11-29, about 17:00.

## Done

- `tools/audio` C# tool (`PeAudio`, net10.0): DSP core, instruments, 72 SFX ids (98 WAV files), synthesized stings and
  stand-in loops, 9 phone sounds, YuE2 take analysis, loop finder, mastering, manifest, `analysis.txt`, and the
  generated tables in `docs/AUDIO.md`.
- SFX in `game/assets/audio/sfx/` (WAV 48 kHz 16-bit; loops carry a `smpl` chunk).
- Music in `game/assets/audio/music/` from YuE2 takes: `title` (+ `title_alt`), `title_vocal`, `practice`, `sizzle`,
  `glide_1..3`, `trapdoor`, `bumper`, `podium`, `elephant`, `results_jingle`. Synthesized: `steal_sting`, and
  `ranking` (stand-in, file `ranking_synth.ogg`). The other `*_synth` files remain as alternatives.
- Phone sounds in `web/play/audio/` (`.m4a` + `.mp3`) with `manifest.json`.
- `PeAudio manifest` reports "No problems found" (levels, loop seams, every OGG checked against its master).
- Take choices and what is unverified: "Known gaps" in `docs/AUDIO.md`.

## YuE2 takes (studio project "Party Elephant - game audio", id `0faac4c8923c`, account `blhsing`)

| take | result |
|---|---|
| `title_c1`, `sizzle_c1`, `glide_c1`, `bumper_c1`, `trapdoor_c1` | done (first session); `title_c1` is now `title_alt` |
| `elephant_c1` | hung in stem separation from about 14:00 for over an hour, blocking the service; gone from the active list by the time production resumed (how it ended was not seen from here) |
| `practice_c1`, `podium_c1` | cancelled while queued behind the hung take |
| `practice_c1b`, `elephant_c1b`, `podium_c2`, `results_c1`, `title_c2`, `title_vocal_c1` | done, used |
| `ranking_c1`, `ranking_c2`, `podium_c1b`, `elephant_c2` | done, not used (reasons in `docs/AUDIO.md`) |
| `sizzle_c2`, `glide_c2`, `glide_hi_c1`, `bumper_c2`, `trapdoor_c2`, `practice_c2`, `results_c2`, `title_vocal_c2` | never submitted |

Second session (about 16:10–16:40): eleven takes, one at a time, stems off, 30–150 s each, no hang.
Nothing of ours is queued or running, and no helper process is left on the laptop.

## How the music pipeline runs

- `dgx01:8896` is firewalled to `m70-misdev`, so takes are submitted through the studio's web API from room b
  (sign-in read in memory from the MusicGenerator git-ignored config; nothing stored locally, nothing printed).
- `D:\temp\pe_audio\wanted.txt` on room b lists the job names (from `tools/audio/music/jobs.json`) to produce, in
  order; `.local/audio/wanted.ps1` writes it.
- `.local/audio/pump.sh` = one step: download finished takes; submit the next wanted job only if none of ours is
  active **and** the studio queue is empty (`waiting=0`, `running=0`). Stems are off.
- `.local/audio/pump_loop.sh` repeats that every 50 s; it ends when all wanted takes are finished, and if the active
  take shows no change for 10 minutes it cancels it and stops without retrying. Result in `.local/audio/pump.result`.
  If it is run in the background, check afterwards that its bash process is gone.
- `.local/audio/fetch.ps1 -Names "x.mp3,x.abc" -Dest tools\audio\candidates` copies files to the laptop (about
  270 KB/s; fetch `.flac` only for winners). `push.ps1` uploads (used by `encode_music.sh`).
- Then: `PeAudio analyze --loop tools/audio/candidates`, edit `tools/audio/music/tracks.json`, `PeAudio music`,
  `bash tools/audio/encode_music.sh`, `PeAudio manifest`. A track in `tracks.json` replaces the synthesized stand-in
  with the same id.

The `.local/audio/*` helper scripts are local-only (git-ignored) and contain no secrets.

## Findings worth knowing

- **Stem separation can hang the GPU service** (seen once, on a 100 s take; the take before it with stems was fine).
  A cancel from the studio is not honoured during that stage. Keep stems off unless a vocal check is needed.
- **OggVorbisEncoder (managed) is not clean.** Against libvorbis on the same excerpt: errors up to 0.48 of full scale,
  18 dB signal-to-error below 150 Hz (libvorbis 0.12 and 34 dB), worse at higher quality, and streams that start
  1024 samples into the input. Music is encoded with libvorbis (ffmpeg on room b) and SFX are WAV.
  Ashen Abyss (`Y:\tools\audio`) uses the same encoder at 44.1 kHz; that case was not tested here.
- CapCut's bundled ffmpeg cannot encode MP3 and has no libvorbis; it is fine for decoding, FLAC and AAC.
- YuE2 does not always follow the requested tempo or length (sizzle: asked 168 BPM, planned 134; several takes ended
  well short of `max_seconds`).
- Two mistakes of mine to avoid repeating: a background loop that was thought stopped kept running and submitted a
  take (kill by PID and verify); and the stall guard once matched the queue summary line instead of a take (fixed).

## Open

- Listening pass on everything (nothing has been heard), in particular: `podium` and `bumper` loop joins,
  `results_jingle` cut point, `title_vocal` (are the lyrics sung?), voices in the instrumentals, crowd effects.
- `ranking`: a YuE2 take that loops, or use `ranking_c2` as a one-shot build-up.
- Second candidates for sizzle, glide, trapdoor, bumper, practice; a prompted high-intensity glide take.
- Playback tests in Godot and on phones.
