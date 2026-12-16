// Party Elephant Online: the TV's music, crowd and sound effects in the browser (online mode and the browser TV view only).
//
// The party laptop's phones stay silent outside Sizzle Cube (fx.js soundAllowed); nothing here runs in laptop mode: the module does
// nothing until enableGameAudio() is called, which only online.js (S.online) and the TV view (tv.js) do. No AudioContext, no fetch before.
//
// What plays (after the Godot TV, game/src: LobbyScreen, PickScreen, PracticeScreen, the minigame views, RoundResultsScreen,
// PodiumScreen, Broadcast/Logic/CrowdLogic.cs), from the files in play/audio/online/ (tools/web-audio/build-online-audio.mjs):
//   music  lobby `title`; pick / practice / countdown / playing: the minigame's track (pop: `pop_lobby` until play starts, glide: `glide_1`,
//          rally: `rally_final` from the last lap with its sting); round results: the results jingle; podium: drum roll, the reveal, then
//          `title`. Crossfades 0.6 s; loops from the TV's loop offset.
//   sfx    countdown beeps and GO, the last ten seconds' pips, the round's whistle and cheer, the podium's fanfare, and the minigame's key
//          effects from the frame events (TV view and the landscape games' phone views) or the player's own haptic cues (Rally, Pop).
//   crowd  TV view only: the three beds mixed by excitement in countdown, play and podium, and reactions with the TV's cooldowns.
//   ducking the host voice ducks music and crowd 9 dB and effects 6 dB (attack 0.25 s, release 0.8 s), as the TV ducks under the hosts.
// Downloads are lazy: effects for the current minigame when it is known, music for the current phase only once the game's own assets had
// their head start (the host's `ready()` gate), one file at a time, so music never competes with the models or the socket.
//
//   const ga = enableGameAudio({ role: 'tv' | 'phone' });  ga.state({ phase, game, round, endsIn });  ga.events(game, ev[]);  ga.haptic(name, s)
//   ga.speaking(on); ga.unlock(); ga.locked; ga.setMuted(on); ga.volumesChanged()
import { prefs, clamp, env } from '../base.js';

const AUDIO_BASE = new URL('../../audio/online/', import.meta.url);
const DB = (db) => Math.pow(10, db / 20);
const KART = new Set(['rally', 'pop']);
export const MUSIC_FOR = {
  /** the TV's cue for a phase (null: silence; undefined: keep what plays) */
  cue(phase, game, sub = '') {
    switch (phase) {
      case 'lobby': case 'finished': case 'whiteElephant': return 'title';
      case 'pick': case 'practice': case 'countdown': return game === 'pop' ? 'pop_lobby' : game === 'glide' ? 'glide_1' : game || 'title';
      case 'playing': return game === 'pop' ? 'pop' : game === 'glide' ? 'glide_1' : game === 'rally' && sub === 'final' ? 'rally_final' : game || null;
      case 'roundResults': return null;     // the results jingle plays instead
      case 'podium': return null;           // the drum roll; `title` comes back after the reveal
      default: return undefined;
    }
  },
};

// ---------------------------------------------------------------- the minigames' key effects: frame event kind → [sfx, dB, extra]
const EFFECTS = {
  sizzle: { cooked: ['cook_ding', -5], land: ['cube_land', -9], lost: ['cube_flyoff', -5], done: ['sizzle_complete', -2, ['cheer_small', -6]] },
  glide: { hit: ['obstacle_hit', -3], out: ['glider_out', -3, ['player_out', -8]], bump: ['boing', -12] },
  trapdoor: { freeze: ['danger_freeze', -2], fell: ['elimination_fall', -3], shove: ['dash_whoosh', -8], shoved: ['bump', -5], flung: ['boing', -5] },
  bumper: { hit: (e) => [(e.v || 0) > 7 ? 'bump_big' : 'bump', -2], dash: ['dash_whoosh', -5], fell: ['elimination_fall', -2], pop: ['boing', -4] },
  pop: { elim: ['player_out', -4], steal: ['steal_whoosh', -5], fall: ['elimination_fall', -7], bang: ['bump_big', -5], shake: ['bump_big', -4] },
  rally: { crash: ['bump', -5], bump: (e) => ((e.v || 0) >= 6 ? ['bump', -10] : null), boost: ['dash_whoosh', -11], landHard: ['boing', -11],
    finish: (e) => ((e.v || 9) <= 3 ? [(e.v === 1 ? 'cheer_big' : 'cheer_small'), -5] : null) },
};
/** The player's own cues on a phone (Rally / Pop send no events in their phone views): haptic → [sfx, dB] */
const HAPTIC_EFFECTS = {
  hit: ['bump', -6], out: ['player_out', -5], pop: ['bump_big', -8], steal: ['steal_whoosh', -5], stolen: ['steal_whoosh', -5], last: ['timer_warning', -5],
  boost: ['dash_whoosh', -10], dash: ['dash_whoosh', -9], shoved: ['bump', -6], win: ['cheer_small', -5], itemUse: ['dash_whoosh', -12],
};
const GAME_SFX = {
  sizzle: ['cook_ding', 'cube_land', 'cube_flyoff', 'sizzle_complete', 'cheer_small'],
  glide: ['obstacle_hit', 'glider_out', 'player_out', 'boing'],
  trapdoor: ['danger_freeze', 'elimination_fall', 'dash_whoosh', 'bump', 'boing'],
  bumper: ['bump', 'bump_big', 'dash_whoosh', 'elimination_fall', 'boing'],
  pop: ['player_out', 'steal_whoosh', 'elimination_fall', 'bump_big', 'dash_whoosh', 'cheer_small'],
  rally: ['bump', 'dash_whoosh', 'boing', 'cheer_big', 'cheer_small', 'timer_warning'],
};
const FLOW_SFX = ['countdown_beep', 'countdown_go', 'whistle_end', 'cheer_big', 'timer_warning'];

// ---------------------------------------------------------------- the crowd (CrowdLogic.cs, simplified): significance and reactions
const CROWD_KINDS = {
  sizzle: { done: 0.6, cooked: 0.35, lost: 0.5 }, glide: { out: 0.7, hit: 0.5, bump: 0.35 }, trapdoor: { fell: 0.7, flung: 0.5, shoved: 0.4, freeze: 0.5 },
  bumper: { fell: 0.7, pop: 0.5, hit: 0.45 }, rally: { overtake: 0.5, crash: 0.5, finish: 0.7, fell: 0.6, steal: 0.6 }, pop: { steal: 0.6, elim: 0.5 },
};
// kind → rows [minSig, [[reaction, delay, level, probability], ...]] (the first row that fits)
const CROWD_RULES = {
  overtake: [[0.55, [['cheer', 0, 1, 1], ['ooh', 0.25, 0.7, 0.5]]], [0.25, [['cheer', 0.8, 1, 0.7]]]],
  crash: [[0.6, [['gasp', 0, 1, 1], ['laugh', 1, 0.8, 0.4]]], [0.3, [['ooh', 0, 1, 0.9]]]],
  finish: [[0, [['cheer', 0, 1, 1], ['applause', 0.8, 0.8, 0.6]]]],
  steal: [[0, [['ooh', 0, 0.8, 1], ['boo', 0.5, 0.9, 0.7]]]],
  done: [[0, [['cheer', 0, 1, 1], ['applause', 0.7, 0.7, 0.5]]]],
  cooked: [[0.3, [['cheer', 0, 0.6, 0.35]]]],
  lost: [[0, [['groan', 0, 1, 1]]]],
  out: [[0, [['gasp', 0, 1, 1], ['groan', 0.8, 0.8, 0.5]]]],
  elim: [[0, [['gasp', 0, 1, 1], ['groan', 0.8, 0.8, 0.5]]]],
  hit: [[0.55, [['gasp', 0, 1, 1]]], [0.35, [['ooh', 0, 0.9, 0.7]]]],
  bump: [[0.3, [['ooh', 0, 0.7, 0.4]]]],
  pop: [[0.45, [['ooh', 0, 1, 1], ['cheer', 0.4, 0.7, 0.4]]]],
  fell: [[0, [['gasp', 0, 1, 1], ['laugh', 1, 0.8, 0.4], ['groan', 1, 0.7, 0.25]]]],
  flung: [[0, [['ooh', 0, 1, 1], ['laugh', 0.9, 0.7, 0.3]]]],
  shoved: [[0, [['ooh', 0, 0.8, 1], ['boo', 0.3, 0.8, 0.5]]]],
  freeze: [[0.4, [['ooh', 0, 0.8, 0.7]]]],
  winner: [[0, [['roar', 0, 1, 1], ['applause', 1.2, 1, 1]]]],
};
const COOLDOWN = { gasp: 2, cheer: 2.5, ooh: 2.5, laugh: 3, groan: 3, chant: 3, boo: 4, applause: 4, roar: 5 };
const BIG = new Set(['roar', 'applause', 'chant']);
const smooth = (a, b, x) => { const t = clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); };
/** The three beds' levels for an excitement 0..1 (BedBlender). */
export function bedLevels(x) {
  return { roaring: smooth(0.55, 0.95, x), lively: smooth(0.08, 0.4, x) * (1 - smooth(0.6, 0.95, x)), murmur: 1 - 0.6 * smooth(0.25, 0.7, x) };
}
const CROWD_PHASES = new Set(['countdown', 'playing', 'podium']);

// ---------------------------------------------------------------- mixes
const MIX = {
  tv: { music: 0.7, sfx: 0.85, crowd: 0.55, jingle: DB(-2) },
  phone: { music: 0.6, sfx: 0.9, crowd: 0, jingle: DB(-2) },   // × the player's music / effects volume (settings)
};
const DUCK = { music: DB(-9), crowd: DB(-9), sfx: DB(-6), attack: 0.08, release: 0.27 };     // setTargetAtTime τ for 0.25 s / 0.8 s

let engine = null;
/** The engine (null until enabled). */
export const gameAudio = () => engine;
if (env.dev) Object.defineProperty(globalThis, '__peGameAudio', { get: () => engine, configurable: true });   // tests (dev server only)

/**
 * Switches the game audio on (online mode or the TV view; laptop mode never calls this). `role` 'tv' (music, effects and crowd at the TV's
 * mix) or 'phone' (music and effects at the phone mix, the player's settings). Calling it again changes the role (a phone opening the TV view).
 * opts: AC (AudioContext constructor), fetch, now() in ms, ready() → may music downloads start now, base (URL of the audio folder).
 */
export function enableGameAudio(opts = {}) {
  if (!engine) engine = createEngine(opts);
  if (opts.role) engine.setRole(opts.role, opts);
  return engine;
}

function createEngine(opts) {
  const AC = opts.AC || globalThis.AudioContext || globalThis.webkitAudioContext;
  const doFetch = opts.fetch || ((u) => fetch(u, { credentials: 'same-origin' }));
  const now = opts.now || (() => (typeof performance !== 'undefined' ? performance.now() : Date.now()));
  const base = opts.base || AUDIO_BASE;
  const rand = opts.random || Math.random;
  let role = 'phone', ready = opts.ready || (() => true);
  let ctx = null, master = null, bus = {}, duckGain = {}, manifest = null, manifestP = null;
  let muted = false, speaking = false, destroyed = false;
  const buffers = new Map();       // file → Promise<AudioBuffer|null>
  const queue = [];                // pending downloads { file, music, resolve }
  let loading = 0;
  const st = { phase: '', game: '', round: -1, sub: '', since: 0, endsIn: null, endsAt: 0, timers: [], seen: new Set(), seenGame: '' };
  const music = { id: null, want: null, src: null, gain: null, startedAt: 0, speed: 1 };
  const lastSfx = new Map(), voices = new Set();
  const crowd = { beds: null, exc: [], last: new Map(), lastAny: -1e9, recent: [], timer: 0, override: null };
  const log = [];                  // tests: what happened

  // ------------------------------------------------------------ context and buses
  function ensureCtx() {
    if (ctx || destroyed || !AC) return ctx;
    try {
      ctx = new AC({ latencyHint: 'playback' });
      master = ctx.createGain(); master.connect(ctx.destination);
      for (const k of ['music', 'sfx', 'crowd']) {
        duckGain[k] = ctx.createGain(); duckGain[k].connect(master);
        bus[k] = ctx.createGain(); bus[k].connect(duckGain[k]);
      }
      applyVolumes();
      log.push('ctx');
    } catch { ctx = null; }
    return ctx;
  }
  const mix = () => MIX[role] || MIX.phone;
  function levels() {
    const m = mix();
    if (role === 'tv') return { music: m.music, sfx: m.sfx, crowd: m.crowd };
    return { music: prefs.musicOn === false ? 0 : m.music * clamp(prefs.musicVol ?? 0.5, 0, 1), sfx: prefs.sfxOn === false ? 0 : m.sfx * clamp(prefs.sfxVol ?? 0.8, 0, 1), crowd: 0 };
  }
  function applyVolumes() {
    if (!ctx) return;
    const l = levels();
    master.gain.value = muted ? 0 : 1;
    for (const k of ['music', 'sfx', 'crowd']) bus[k].gain.value = l[k];
    if (l.music <= 0.0001 && music.src) stopMusic(0.2);
    if (l.music > 0.0001 && !music.src) syncMusic();
  }
  function setDuck(on) {
    if (!ctx) return;
    const t0 = ctx.currentTime;
    for (const k of ['music', 'sfx', 'crowd']) {
      const g = duckGain[k].gain;
      try { g.cancelScheduledValues(t0); g.setTargetAtTime(on ? DUCK[k] : 1, t0, on ? DUCK.attack : DUCK.release); } catch { g.value = on ? DUCK[k] : 1; }
    }
  }

  // ------------------------------------------------------------ files
  async function loadManifest() {
    if (manifest) return manifest;
    if (!manifestP) manifestP = (async () => {
      try { const r = await doFetch(new URL('manifest.json', base).href); manifest = r.ok ? await r.json() : null; } catch { manifest = null; }
      if (!manifest) { manifest = { music: {}, sfx: {}, crowd: { beds: {}, oneshots: {} } }; log.push('nomanifest'); }
      return manifest;
    })();
    return manifestP;
  }
  /** A decoded file (null when missing). Music waits for the host's ready() gate; one download at a time. */
  function load(file, isMusic = false) {
    if (!file) return Promise.resolve(null);
    if (buffers.has(file)) return buffers.get(file);
    const p = new Promise((resolve) => { queue.push({ file, music: isMusic, resolve }); });
    buffers.set(file, p);
    pump();
    return p;
  }
  let pumpTimer = 0;
  function pump() {
    if (loading > 0 || destroyed) return;
    let i = queue.findIndex((q) => !q.music);
    if (i < 0 && queue.length) {
      if (!ready()) { clearTimeout(pumpTimer); pumpTimer = setTimeout(pump, 500); return; }
      i = 0;
    }
    if (i < 0) return;
    const q = queue.splice(i, 1)[0];
    loading++;
    (async () => {
      let buf = null;
      try {
        const r = await doFetch(new URL(q.file, base).href);
        if (r.ok && ensureCtx()) {
          const data = await r.arrayBuffer();
          buf = await new Promise((ok, no) => { const d = ctx.decodeAudioData(data, ok, no); if (d && d.then) d.then(ok, no); });
        }
      } catch { buf = null; }
      log.push((buf ? 'load ' : 'fail ') + q.file);
      if (!buf) buffers.delete(q.file);     // asked again next time
      q.resolve(buf);
      loading--;
      pump();
    })();
  }
  const running = () => !!ctx && ctx.state === 'running' && !muted;

  // ------------------------------------------------------------ music
  /** Wants a track (null = silence). A new track crossfades in once loaded, if still wanted then. */
  async function wantMusic(id, fade = 0.6) {
    if (id === undefined) return;
    music.want = id;
    if (music.id === id && music.src) return;
    if (!id) { stopMusic(fade); return; }
    if (levels().music <= 0.0001 || !ensureCtx()) return;
    const m = (await loadManifest()).music[id];
    if (!m) return;
    const buf = await load(m.file, true);
    if (!buf || music.want !== id || (music.id === id && music.src) || destroyed) return;
    startMusic(id, m, buf, fade);
  }
  function startMusic(id, m, buf, fade) {
    const t0 = ctx.currentTime;
    // the same piece at another tempo (rally → rally_final) keeps its place in the music, as the TV's SwitchMusic
    let offset = 0;
    if (music.src && music.id === 'rally' && id === 'rally_final') {
      const el = (now() - music.startedAt) / 1000;
      offset = (m.loopStart || 0) + (el % Math.max(1, buf.duration - (m.loopStart || 0))) / 1.1;
      if (offset >= buf.duration) offset = m.loopStart || 0;
      fade = 1.2;
    }
    stopMusic(fade);
    try {
      const src = ctx.createBufferSource(); src.buffer = buf;
      if (m.loop) { src.loop = true; src.loopStart = Math.min(m.loopStart || 0, buf.duration - 0.5); src.loopEnd = buf.duration; }
      const g = ctx.createGain(); g.gain.value = 0.0001;
      src.connect(g); g.connect(bus.music);
      src.start(t0, offset);
      g.gain.setTargetAtTime(1, t0, fade / 3);
      Object.assign(music, { id, src, gain: g, startedAt: now() - offset * 1000 });
      log.push('music ' + id);
    } catch { /* audio is a nicety */ }
  }
  function stopMusic(fade = 0.6) {
    const { src, gain } = music;
    music.src = null; music.gain = null; music.id = null;
    if (!src) return;
    try { const t0 = ctx.currentTime; gain.gain.cancelScheduledValues(t0); gain.gain.setTargetAtTime(0, t0, Math.max(0.02, fade / 3)); src.stop(t0 + fade + 0.1); } catch { }
  }
  const syncMusic = () => { if (music.want) wantMusic(music.want); };
  /** A one-shot on the music bus (stings, the results jingle). */
  async function jingle(id) {
    if (!running()) return;
    const m = (await loadManifest()).music[id];
    if (!m) return;
    const buf = await load(m.file, false);
    if (buf && running()) playBuffer(buf, bus.music, mix().jingle, 'jingle ' + id);
  }

  // ------------------------------------------------------------ effects
  function playBuffer(buf, dest, vol, what, rate = 1, loop = false) {
    try {
      const src = ctx.createBufferSource(); src.buffer = buf; src.loop = loop;
      if (rate !== 1) src.playbackRate.value = rate;
      const g = ctx.createGain(); g.gain.value = vol;
      src.connect(g); g.connect(dest);
      src.start();
      const v = { src, g };
      if (!loop) { voices.add(v); src.onended = () => voices.delete(v); }   // loops (beds, the drum roll) are not counted
      log.push(what);
      return v;
    } catch { return null; }
  }
  /** Plays an effect (preloaded ones at once; one that is not loaded yet plays if it arrives within 0.4 s, else is dropped). */
  async function sfx(id, db = 0, minGap = 0.06) {
    if (!running() || levels().sfx <= 0.0001) return null;
    const t = now();
    if (t - (lastSfx.get(id) || -1e9) < minGap * 1000 || voices.size >= 10) return null;
    lastSfx.set(id, t);
    const m = (await loadManifest()).sfx[id];
    if (!m) return null;
    const buf = await load(m.files[Math.floor(rand() * m.files.length)]);
    if (!buf || !running() || now() - t > 400) return null;
    return playBuffer(buf, bus.sfx, DB(db), 'sfx ' + id, 1, !!m.loop);
  }
  async function preload(ids) {
    if (!ensureCtx()) return;
    const m = await loadManifest();
    for (const id of ids) { const s = m.sfx[id]; if (s) load(s.files[0]); }
  }
  let drum = null;
  function stopDrum() { if (drum) { try { drum.src.stop(); } catch { } drum = null; } }

  // ------------------------------------------------------------ crowd (TV)
  function excitement() {
    if (crowd.override != null) return crowd.override;
    const t = now() / 1000;
    let x = 0;
    crowd.exc = crowd.exc.filter((e) => t - e.at < 20);
    for (const e of crowd.exc) x += e.sig * Math.pow(0.5, (t - e.at) / 4);
    return clamp(x / 1.5, 0, 1);
  }
  async function syncCrowd() {
    const on = role === 'tv' && CROWD_PHASES.has(st.phase) && running();
    if (!on) { if (crowd.beds) { for (const b of Object.values(crowd.beds)) { try { b.g.gain.setTargetAtTime(0, ctx.currentTime, 0.3); b.src.stop(ctx.currentTime + 1.5); } catch { } } crowd.beds = null; } return; }
    if (!crowd.beds) {
      crowd.beds = {};
      const m = await loadManifest();
      const bufs = await Promise.all(['murmur', 'lively', 'roaring'].map((k) => load((m.crowd.beds[k] || {}).file)));
      if (!crowd.beds || !running()) return;
      ['murmur', 'lively', 'roaring'].forEach((k, i) => { if (bufs[i]) { const v = playBuffer(bufs[i], bus.crowd, 0.0001, 'bed ' + k, 1, true); if (v) crowd.beds[k] = v; } });
    }
    const lv = bedLevels(excitement());
    for (const [k, v] of Object.entries(crowd.beds)) {
      const target = Math.max(0.0001, lv[k]);
      try { const g = v.g.gain, cur = g.value; g.setTargetAtTime(target, ctx.currentTime, target > cur ? 0.7 : 2); } catch { }
    }
  }
  function react(kind, delay = 0, level = 1, big = false) {
    if (role !== 'tv' || !CROWD_PHASES.has(st.phase)) return;
    const due = now() + delay * 1000;
    setTimeout(async () => {
      const t = now(), ts = t / 1000;
      if (!running() || levels().crowd <= 0.0001 || !CROWD_PHASES.has(st.phase) || t - due > 1500) return;
      if (ts - crowd.lastAny < 0.35 || ts - (crowd.last.get(kind) || -1e9) < (COOLDOWN[kind] || 2.5)) return;
      crowd.recent = crowd.recent.filter((x) => ts - x < 10);
      if (!BIG.has(kind) && !big && crowd.recent.length >= 5) return;
      const takes = (((await loadManifest()).crowd || {}).oneshots || {})[kind];
      if (!takes || !takes.length) return;
      crowd.lastAny = ts; crowd.last.set(kind, ts);
      if (!BIG.has(kind)) crowd.recent.push(ts);
      const buf = await load(takes[Math.floor(rand() * takes.length)]);
      if (buf && running()) playBuffer(buf, bus.crowd, level * 1.4, 'crowd ' + kind, 0.97 + rand() * 0.06);
    }, Math.max(0, delay * 1000));
  }
  function crowdEvent(kind, sig) {
    crowd.exc.push({ at: now() / 1000, sig });
    const rows = CROWD_RULES[kind];
    if (!rows) return;
    const row = rows.find((r) => sig >= r[0]);
    if (!row) return;
    for (const [k, d, lvl, p] of row[1]) if (p >= 1 || rand() < p) react(k, d, lvl, sig >= 0.8);
  }

  // ------------------------------------------------------------ the show: phases
  function clearTimers() { st.timers.forEach(clearTimeout); st.timers = []; }
  const later = (ms, f) => { st.timers.push(setTimeout(() => { if (!destroyed) f(); }, ms)); };

  /** The session: { phase, game, round, endsIn (seconds left in the phase, or null) }. Called on every state; acts on changes. */
  function state(s) {
    if (!s || destroyed) return;
    const phase = s.phase || 'lobby', game = s.game || '';
    const changedPhase = phase !== st.phase || (s.round ?? -1) !== st.round || game !== st.game;
    if (typeof s.endsIn === 'number') { st.endsIn = s.endsIn; st.endsAt = now() + s.endsIn * 1000; } else st.endsIn = null;
    if (!changedPhase) return;
    const prev = st.phase, prevGame = st.game;
    Object.assign(st, { phase, game, round: s.round ?? -1, since: now() });
    if (game !== st.seenGame) { st.seen.clear(); st.seenGame = game; st.sub = ''; }
    clearTimers();
    if (phase !== 'podium') stopDrum();
    crowd.override = phase === 'podium' ? 0.75 : phase === 'countdown' ? 0.2 : null;
    if (!ensureCtx()) return;
    if (game && GAME_SFX[game]) preload([...FLOW_SFX, ...GAME_SFX[game]]);
    switch (phase) {
      case 'countdown': {
        const n = Math.max(0, Math.min(5, Math.ceil(st.endsIn ?? 3)));
        for (let i = 0; i < n; i++) later(i * 1000 + ((st.endsIn ?? 3) - n) * 1000, () => sfx('countdown_beep', -2));
        react('chant', 0.2, 1, true);
        break;
      }
      case 'playing':
        if (prev === 'countdown' || prev === 'practice' || prev === 'pick') sfx('countdown_go', -1);
        scheduleWarnings();
        break;
      case 'roundResults':
        if (prev === 'playing' && prevGame && !KART.has(prevGame)) { sfx('whistle_end', -2); sfx('cheer_big', -4); }
        else if (prev === 'playing' && role === 'phone' && KART.has(prevGame)) jingle(prevGame === 'rally' ? 'rally_sting_win' : 'pop_sting_win');
        later(1200, () => jingle('results_jingle_synth'));
        later(4100, () => sfx('score_up', -6));
        break;
      case 'podium':
        // the TV's reveal: drum roll, the three hits, the winner's fanfare with cheering, then the title music again
        (async () => { const m = (await loadManifest()).sfx.drumroll_loop; const b = m && await load(m.files[0]); if (b && running() && st.phase === 'podium' && !drum) drum = playBuffer(b, bus.sfx, DB(-6), 'sfx drumroll_loop', 1, true); })();
        preload(['drumroll_end', 'podium_hit_1', 'cheer_big', 'confetti', 'applause']);
        later(1000, () => react('applause', 0, 0.7));
        later(2300, () => { react('cheer', 0, 1); react('applause', 0.3, 0.9); });
        later(3900, () => { stopDrum(); sfx('drumroll_end', -3); sfx('podium_hit_1', -3); sfx('cheer_big', -4); sfx('confetti', -6); react('roar', 0, 1, true); react('applause', 0.8, 1, true); });
        later(5000, () => { sfx('applause', -6); music.want = 'title'; wantMusic('title'); });
        break;
      default: break;
    }
    wantMusic(MUSIC_FOR.cue(phase, game, st.sub), phase === 'podium' ? 0.4 : 0.6);
    syncCrowd();
  }
  /** The last ten seconds of a timed round: two pips a second (PlayingScreen's timer_warning). */
  function scheduleWarnings() {
    if (st.endsIn == null || st.game === 'rally' || st.game === 'pop') return;
    const left = st.endsIn;
    for (let s = Math.min(10, Math.floor(left)); s >= 1; s--) later((left - s) * 1000, () => { if (st.phase === 'playing') sfx('timer_warning', -6); });
  }

  /** A minigame's frame events (TV frames, the landscape games' phone views): effects, the crowd, stings, the final-lap music. */
  function events(game, list) {
    if (!Array.isArray(list) || !list.length || destroyed || !game) return;
    if (game !== st.seenGame) { st.seen.clear(); st.seenGame = game; }
    const fx = EFFECTS[game] || {};
    for (const e of list) {
      if (!e || typeof e.k !== 'string') continue;
      const key = e.t + ':' + e.k + ':' + e.p;
      if (st.seen.has(key)) continue;
      st.seen.add(key);
      if (st.seen.size > 4000) st.seen = new Set([...st.seen].slice(-1000));
      if (st.phase !== 'playing') continue;
      let r = fx[e.k];
      if (typeof r === 'function') r = r(e);
      if (r) { sfx(r[0], r[1], 0.08); if (r[2]) sfx(r[2][0], r[2][1], 0.08); }
      if (game === 'rally' && e.k === 'lastLap') finalLap();
      if (game === 'rally' && e.k === 'finish' && e.v === 1) { jingle('rally_sting_win'); crowdEvent('winner', 1); }
      if (game === 'pop' && (e.k === 'win' || e.k === 'end')) { jingle('pop_sting_win'); crowdEvent('winner', 1); }
      if (role === 'tv') {
        let sig = (CROWD_KINDS[game] || {})[e.k];
        if (sig != null) {
          if ((e.k === 'hit' || e.k === 'shoved' || e.k === 'pop') && game !== 'pop') sig += Math.min((e.v || 0) / 20, 0.2);
          crowdEvent(e.k, sig);
        }
      }
    }
    syncCrowd();
  }
  function finalLap() {
    if (st.sub === 'final') return;
    st.sub = 'final';
    jingle('rally_sting_final_lap');
    sfx('timer_warning', -4);
    wantMusic('rally_final', 1.2);
  }
  /** The player's own cue on a phone (`fb` haptic). Rally and Pop only: the other games' phone views carry their events. */
  function haptic(name) {
    if (role !== 'phone' || st.phase !== 'playing' || !KART.has(st.game)) return;
    if (st.game === 'rally' && name === 'bell') { finalLap(); return; }
    const r = HAPTIC_EFFECTS[name];
    if (r) sfx(r[0], r[1], 0.12);
  }

  let crowdTick = 0;
  function setRole(r, o = {}) {
    const was = role;
    role = r === 'tv' ? 'tv' : 'phone';
    if (o.ready) ready = o.ready;
    applyVolumes();
    if (role !== 'tv') syncCrowd();
    clearInterval(crowdTick);
    if (role === 'tv') crowdTick = setInterval(() => { if (crowd.beds) syncCrowd(); }, 500);
    if (was !== role) { st.phase = ''; st.round = -2; }   // the next state() starts the new role's cue
  }

  if (typeof document !== 'undefined' && document.addEventListener) {
    document.addEventListener('visibilitychange', () => {
      if (!ctx) return;
      if (document.hidden) ctx.suspend && ctx.suspend().catch(() => { });
      else if (unlocked) ctx.resume && ctx.resume().catch(() => { });
    });
  }
  let unlocked = false;
  const api = {
    state, events, haptic, setRole,
    get role() { return role; },
    /** From a user gesture: starts (or resumes) audio; until then browsers keep it silent. */
    unlock() {
      if (destroyed || !ensureCtx()) return;
      unlocked = true;
      if (ctx.state !== 'running') ctx.resume().then(() => { syncMusic(); syncCrowd(); api.onUnlock && api.onUnlock(); }).catch(() => { });
      else { syncMusic(); }
    },
    /** True while the browser keeps audio off until a click or tap. */
    get locked() { return !ctx || ctx.state !== 'running'; },
    onUnlock: null,
    /** The host voice is speaking: duck music, crowd and effects. */
    speaking(on) { on = !!on; if (on === speaking) return; speaking = on; setDuck(on); log.push(on ? 'duck' : 'unduck'); },
    setMuted(m) { muted = !!m; applyVolumes(); if (!muted) { syncMusic(); syncCrowd(); } else syncCrowd(); },
    get muted() { return muted; },
    /** The player's music / effects settings changed (phone). */
    volumesChanged() { applyVolumes(); },
    stopAll() { clearTimers(); stopMusic(0.3); stopDrum(); music.want = null; st.phase = ''; syncCrowd(); voices.forEach((v) => { try { v.src.stop(); } catch { } }); },
    get music() { return music.id; },
    get wanted() { return music.want; },
    log, bedLevels, excitement,
    destroy() { destroyed = true; api.stopAll(); clearInterval(crowdTick); if (ctx && ctx.close) ctx.close().catch(() => { }); if (engine === api) engine = null; },
  };
  return api;
}
