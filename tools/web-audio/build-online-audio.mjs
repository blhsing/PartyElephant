// Party Elephant Online: the TV's music, crowd and sound effects for the browser (web/online-audio/), converted to AAC in .m4a
// (decodeAudioData plays it in Chrome, Edge, Firefox and Safari / iOS alike, unlike Ogg on older iPhones). Only what
// web/play/js/online/gameaudio.js plays is converted; the Godot TV keeps its own files in game/assets/audio.
//
//   node tools/web-audio/build-online-audio.mjs [path\to\ffmpeg.exe]
//
// ffmpeg: the argument, else $FFMPEG, else CapCut's bundled one (this laptop has no ffmpeg on PATH). Output: web/online-audio/*.m4a
// and manifest.json (loop points from game/assets/audio/manifest.json and crowd/crowd.json). The online service publish and the Azure
// deploy copy web/online-audio to play/audio/online (PartyElephant.Online.csproj, PartyElephant.Cloud.csproj, deploy-azure.ps1).
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const src = path.join(repo, 'game/assets/audio');
const out = path.join(repo, 'web/online-audio');
const ffmpeg = process.argv[2] || process.env.FFMPEG || 'C:/Program Files/CapCut/Apps/3.7.0.1379/ffmpeg.exe';

// what the browser plays (gameaudio.js): the TV's cue per phase, its stings and jingles, the crowd and the key effects
const MUSIC = ['title', 'sizzle', 'trapdoor', 'bumper', 'glide_1', 'rally', 'rally_final', 'pop_lobby', 'pop'];
const JINGLES = ['results_jingle_synth', 'rally_sting_final_lap', 'rally_sting_win', 'pop_sting_win'];
const SFX = ['countdown_beep', 'countdown_go', 'whistle_end', 'cheer_big', 'cheer_small', 'confetti', 'applause', 'drumroll_loop', 'drumroll_end',
  'podium_hit_1', 'score_up', 'timer_warning', 'elimination_fall', 'player_out', 'bump', 'bump_big', 'boing', 'dash_whoosh', 'cook_ding',
  'cube_land', 'cube_flyoff', 'sizzle_complete', 'obstacle_hit', 'glider_out', 'danger_freeze', 'steal_whoosh'];
const CROWD_TAKES = 2;     // takes per reaction kind (the TV has 3-5; two keep "never the same take twice" and the download small)

const manifest = JSON.parse(fs.readFileSync(path.join(src, 'manifest.json'), 'utf8'));
const crowd = JSON.parse(fs.readFileSync(path.join(src, 'crowd/crowd.json'), 'utf8'));
fs.mkdirSync(out, { recursive: true });
for (const f of fs.readdirSync(out)) if (f.endsWith('.m4a')) fs.rmSync(path.join(out, f));

let total = 0;
function convert(rel, name, { kbps, mono }) {
  const dst = name + '.m4a';
  execFileSync(ffmpeg, ['-nostdin', '-hide_banner', '-loglevel', 'error', '-y', '-i', path.join(src, rel), '-map_metadata', '-1', '-vn',
    ...(mono ? ['-ac', '1'] : ['-ac', '2']), '-ar', '44100', '-c:a', 'aac', '-b:a', kbps + 'k', '-movflags', '+faststart', path.join(out, dst)], { stdio: 'inherit' });
  const size = fs.statSync(path.join(out, dst)).size;
  total += size;
  return { file: dst, bytes: size };
}

const res = { version: 1, notes: 'Built by tools/web-audio/build-online-audio.mjs from game/assets/audio. AAC in m4a. loopStart in seconds (the TV\'s loop_offset).', music: {}, sfx: {}, crowd: { beds: {}, oneshots: {} } };
for (const id of MUSIC) {
  const m = manifest.music[id];
  const c = convert(m.file, 'music_' + id, { kbps: 64 });
  res.music[id] = { ...c, loop: !!m.loop, loopStart: m.loop_offset || 0, duration: m.duration };
}
for (const id of JINGLES) {
  const m = manifest.music[id];
  res.music[id] = { ...convert(m.file, 'music_' + id, { kbps: 64 }), loop: false, duration: m.duration };
}
for (const id of SFX) {
  const m = manifest.sfx[id];
  res.sfx[id] = { files: [convert(m.files[0], 'sfx_' + id, { kbps: 48, mono: true }).file], loop: !!m.loop };
}
for (const [id, b] of Object.entries(crowd.beds)) res.crowd.beds[id] = convert(b.file, 'crowd_bed_' + id, { kbps: 40, mono: true });
for (const [kind, takes] of Object.entries(crowd.oneshots)) {
  res.crowd.oneshots[kind] = takes.slice(0, CROWD_TAKES).map((t, i) => convert(t.file, `crowd_${kind}_${i + 1}`, { kbps: 40, mono: true }).file);
}
fs.writeFileSync(path.join(out, 'manifest.json'), JSON.stringify(res, null, 1) + '\n');
console.log(`web/online-audio: ${fs.readdirSync(out).filter((f) => f.endsWith('.m4a')).length} files, ${(total / 1024).toFixed(0)} kB`);
