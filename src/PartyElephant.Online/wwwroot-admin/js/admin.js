// Party Elephant Online admin console (docs/ONLINE_SERVICE_PLAN.md item 8, docs/ONLINE_CONTRACT.md "Admin").
// Vanilla JS, no build step. Screens: sign-in, not authorised, console (Live, Settings, Players, Health, Export).
// The markup (index.html) and styles (admin.css) follow astra's design; dynamic lists clone the <template>s there.
import { api, ApiError } from './api.js';
import { t, apply, getLang, setLang, onLang, fmtNum, fmtDate, fmtAgo } from './i18n.js';

const $ = (sel, root = document) => root.querySelector(sel);
const $$ = (sel, root = document) => [...root.querySelectorAll(sel)];
const POLL_MS = 2000;
const STALE_MS = 6000;
const HEALTH_MS = 15000;
const SERVICES = [['directory', 'DirectoryLookup'], ['tts', 'TTS'], ['writer', 'Writer'], ['tunnel', 'Tunnel']];
const PHASES = { Lobby: 'lobby', Practice: 'practice', Countdown: 'countdown', Playing: 'playing', RoundResults: 'results', Podium: 'podium', Pick: 'lobby' };
const GAME_NAMES = {
  rally: { en: 'Jingle Rally', zh: '叮噹飆車' }, pop: { en: 'Jingle Pop', zh: '叮噹爆爆樂' }, sizzle: { en: 'Sizzle Cube', zh: '滋滋骰子牛' },
  glide: { en: 'Glide Academy', zh: '滑翔學園' }, trapdoor: { en: 'Trapdoor Twirl', zh: '陷阱轉轉樂' }, bumper: { en: 'Bumper Bash', zh: '碰碰大亂鬥' },
};
const KNOWN_ORDER = Object.keys(GAME_NAMES);

const app = {
  me: null, tab: 'live',
  live: null, liveAt: 0, liveErr: null, pollTimer: 0, ageTimer: 0,
  settings: null, settingsLoaded: false,
  players: null, playersQ: null, profile: null, profileId: null, searchTimer: 0,
  health: null, healthTimer: 0,
};

/* ---------- helpers ---------- */

function gameName(id) {
  const k = (app.settings && app.settings.known || []).find((g) => g.id === id);
  const n = GAME_NAMES[id] || (k && { en: k.nameEn, zh: k.nameZh });
  if (!n) return String(id ?? '–');
  return getLang() === 'zh-TW' ? (n.zh || n.en) : (n.en || n.zh);
}

/** Sets a translated text by key (kept in data-i18n so a language switch re-translates it). */
function setKey(el, key, vars) {
  if (!el) return;
  if (vars) { delete el.dataset.i18n; el.textContent = t(key, vars); } else { el.dataset.i18n = key; el.textContent = t(key); }
}
/** Sets free text (names, ids, server text), never translated. */
function setText(el, s) { if (!el) return; delete el.dataset.i18n; el.textContent = s ?? '–'; }
const bind = (root, name) => root.querySelector(`[data-bind="${name}"]`);
const clone = (id) => document.getElementById(id).content.firstElementChild.cloneNode(true);

function listState(slotId, kind, msgKey, retry) {
  const slot = document.getElementById(slotId);
  if (!slot) return;
  if (!kind) { slot.hidden = true; slot.replaceChildren(); return; }
  const s = clone('tpl-list-state');
  s.dataset.kind = kind;
  setKey(bind(s, 'message'), msgKey || (kind === 'loading' ? 'common.loading' : kind === 'error' ? 'common.loadError' : 'common.empty'));
  const r = bind(s, 'retry');
  if (retry) { r.hidden = false; r.addEventListener('click', retry); }
  slot.replaceChildren(s);
  slot.hidden = false;
}

function toast(key, kind = 'success', vars) {
  const el = clone('tpl-toast');
  el.dataset.kind = kind;
  const use = el.querySelector('.toast-icon use');
  if (use) use.setAttribute('href', kind === 'error' ? '#i-warning' : kind === 'info' ? '#i-info' : '#i-check');
  setKey(bind(el, 'message'), key, vars);
  const close = () => { el.classList.add('leaving'); setTimeout(() => el.remove(), 250); };
  el.querySelector('.toast-close').addEventListener('click', close);
  apply(el);
  $('#toasts').append(el);
  setTimeout(close, kind === 'error' ? 7000 : 4000);
}

function errorKey(e) {
  if (!(e instanceof ApiError)) return 'error.generic';
  if (e.status === 0) return 'error.network';
  if (e.status === 401) return 'error.signedOut';
  if (e.status === 403) return 'error.notAdmin';
  if (e.status >= 500) return 'error.server';
  return 'error.generic';
}

/** An admin call failed with 401 / 403: back to sign-in or the denied screen. Returns true when handled. */
function authLost(e) {
  if (!(e instanceof ApiError)) return false;
  if (e.status === 401) { stopConsole(); app.me = null; showScreen('signin'); toast('error.signedOut', 'info'); return true; }
  if (e.status === 403) { stopConsole(); showDenied(); return true; }
  return false;
}

/* ---------- screens ---------- */

function showScreen(name) {
  for (const s of ['signin', 'denied', 'console']) $('#screen-' + s).hidden = s !== name;
  if (name === 'signin') { $('#signin-password').value = ''; setTimeout(() => $('#signin-account').focus(), 0); }
}

function showDenied() {
  setText($('#denied-name'), app.me && app.me.name);
  setText($('#denied-id'), app.me && app.me.employeeId);
  showScreen('denied');
}

async function boot() {
  apply();
  wire();
  let me = null;
  try { me = await api.me(); } catch (e) { if (!(e instanceof ApiError) || e.status !== 401) console.warn('auth/me', e); }
  await enter(me);
}

/** After /auth/me or a sign-in: the console for an admin, the denied screen for anyone else. */
async function enter(me) {
  if (!me || !me.employeeId) { showScreen('signin'); return; }
  app.me = me;
  let admin = me.admin;
  if (admin === undefined) {
    // an API without the admin flag on /auth/me: the admin state call answers 403 for a non-admin
    try { app.live = await api.state(); app.liveAt = Date.now(); admin = true; } catch (e) { admin = !(e instanceof ApiError && (e.status === 403 || e.status === 401)); }
  }
  if (!admin) { showDenied(); return; }
  startConsole();
}

/* ---------- sign-in ---------- */

async function onSignIn(ev) {
  ev.preventDefault();
  const account = $('#signin-account').value.trim();
  const password = $('#signin-password').value;
  const err = $('#signin-error');
  if (!account || !password) { setKey(err, 'signin.errMissing'); err.hidden = false; return; }
  const btn = $('#signin-submit');
  btn.disabled = true; btn.classList.add('is-busy'); err.hidden = true;
  try {
    const r = await api.signIn(account, password);
    $('#signin-password').value = '';
    let me = r;
    try { me = await api.me(); } catch { /* use the sign-in answer */ }
    await enter({ employeeId: me.employeeId || r.employeeId, name: me.name || r.name, admin: me.admin });
  } catch (e) {
    const code = e instanceof ApiError ? e.body.error : '';
    if (e instanceof ApiError && (e.status === 429 || code === 'throttled')) setKey(err, 'signin.errThrottled', { n: e.body.retryAfter || 60 });
    else if (e instanceof ApiError && (e.status === 401 || e.status === 400 || code === 'badCredentials')) setKey(err, 'signin.errBad');
    else setKey(err, 'signin.errServer');
    err.hidden = false;
    $('#signin-password').select();
  } finally { btn.disabled = false; btn.classList.remove('is-busy'); }
}

async function signOut() {
  stopConsole();
  try { await api.signOut(); } catch { /* the cookie may be gone already */ }
  app.me = null; app.settings = null; app.settingsLoaded = false; app.profile = null; app.profileId = null; app.live = null;
  showScreen('signin');
}

/* ---------- console ---------- */

function startConsole() {
  setText($('#me-name'), app.me.name || app.me.employeeId);
  $('#export-link').href = api.exportUrl();
  showScreen('console');
  selectTab(tabFromHash() || app.tab || 'live', false);
  if (app.live) renderLive();
  pollLive();
  clearInterval(app.ageTimer);
  app.ageTimer = setInterval(renderConn, 1000);
  loadSettings();
}

function stopConsole() {
  clearTimeout(app.pollTimer); app.pollTimer = 0;
  clearInterval(app.ageTimer); clearInterval(app.healthTimer);
  const d = $('#confirm'); if (d.open) d.close();
}

const tabFromHash = () => { const h = location.hash.replace('#', ''); return ['live', 'settings', 'players', 'health', 'export'].includes(h) ? h : null; };

function selectTab(tab, push = true) {
  app.tab = tab;
  for (const b of $$('[data-tab]')) { if (b.dataset.tab === tab) b.setAttribute('aria-current', 'page'); else b.removeAttribute('aria-current'); }
  for (const s of ['live', 'settings', 'players', 'health', 'export']) $('#' + s).hidden = s !== tab;
  if (push && location.hash !== '#' + tab) history.replaceState(null, '', '#' + tab);
  clearInterval(app.healthTimer);
  if (tab === 'settings' && !app.settingsLoaded) loadSettings();
  if (tab === 'players' && !app.players) searchPlayers('');
  if (tab === 'health') { loadHealth(); app.healthTimer = setInterval(loadHealth, HEALTH_MS); }
}

/* ---------- live ---------- */

async function pollLive() {
  clearTimeout(app.pollTimer);
  try {
    app.live = await api.state();
    app.liveAt = Date.now(); app.liveErr = null;
    $('#live-error').hidden = true;
    renderLive();
  } catch (e) {
    if (authLost(e)) return;
    app.liveErr = e;
    const n = $('#live-error');
    setKey(bind(n, 'message'), errorKey(e));
    n.hidden = false;
    if (!app.live) { listState('live-players-state', 'error', errorKey(e)); }
  }
  renderConn();
  if (!$('#screen-console').hidden) app.pollTimer = setTimeout(pollLive, POLL_MS);
}

function renderConn() {
  const conn = $('#conn');
  const age = app.liveAt ? Date.now() - app.liveAt : Infinity;
  const state = app.liveErr && age > STALE_MS ? 'error' : !app.liveAt ? 'connecting' : age > STALE_MS ? 'stale' : 'ok';
  conn.dataset.state = state;
  const label = $('#conn-label');
  const key = 'conn.' + state;
  if (label.dataset.i18n !== key) setKey(label, key);
  $('#conn-age').textContent = app.liveAt ? t('conn.updated', { ago: fmtAgo(app.liveAt) }) : '—';
}

function renderLive() {
  const s = app.live;
  if (!s) return;
  const live = $('#live');
  live.classList.toggle('is-idle', !!s.idle);
  setText($('#live-rotation'), s.rotation ? fmtNum(s.rotation) : '—');

  // minigame and phase
  const phaseId = PHASES[s.phase] || 'lobby';
  const phase = $('#live-phase');
  phase.dataset.phase = phaseId;
  setKey(phase, 'phase.' + phaseId);
  const mg = $('#live-minigame');
  if (s.minigame) setText(mg, gameName(s.minigame));
  else setKey(mg, phaseId === 'podium' ? 'live.podiumTitle' : 'live.noGame');
  const hasLeft = s.secondsLeft != null && Number.isFinite(Number(s.secondsLeft));
  $('#live-timer').hidden = !hasLeft;
  $('#live-left').textContent = hasLeft ? fmtNum(Math.max(0, Math.ceil(s.secondsLeft))) : '—';

  // the rotation's sequence: done / current / upcoming
  const games = s.minigames || [];
  const seq = $('#live-sequence');
  const podium = phaseId === 'podium';
  seq.replaceChildren(...games.map((g, i) => {
    const li = clone('tpl-sequence');
    const step = s.idle ? 'upcoming' : podium || i < s.index ? 'done' : i === s.index ? 'current' : 'upcoming';
    li.dataset.step = step;
    if (step === 'current') li.setAttribute('aria-current', 'step'); else li.removeAttribute('aria-current');
    bind(li, 'index').textContent = String(i + 1);
    setText(bind(li, 'game'), gameName(g));
    setKey(bind(li, 'stepLabel'), 'step.' + step);
    return li;
  }));
  listState('live-sequence-state', games.length ? null : 'empty', 'live.noSequence');

  // players
  const players = s.players || [];
  $('#live-player-count').textContent = fmtNum(players.length);
  $('#live-players tbody').replaceChildren(...players.map((p) => {
    const tr = clone('tpl-live-player');
    setText(bind(tr, 'name'), p.name || p.employeeId);
    setText(bind(tr, 'employeeId'), p.employeeId);
    const cell = tr.querySelector('.ping');
    const ping = Number(p.ping);
    if (p.status === 'disconnected' || !Number.isFinite(ping) || ping <= 0) {
      delete cell.dataset.ping;
      bind(tr, 'ping').textContent = '—';
      tr.querySelector('.small-unit').hidden = true;
      bind(tr, 'pingLabel').remove();
    } else {
      const grade = ping < 80 ? 'good' : ping < 200 ? 'ok' : 'bad';
      cell.dataset.ping = grade;
      bind(tr, 'ping').textContent = fmtNum(Math.round(ping));
      setKey(bind(tr, 'pingLabel'), 'ping.' + grade);
    }
    const chip = bind(tr, 'status');
    const st = ['connected', 'late', 'spectating', 'disconnected'].includes(p.status) ? p.status : 'connected';
    chip.dataset.status = st;
    setKey(chip, 'status.' + st);
    apply(tr);
    return tr;
  }));
  listState('live-players-state', players.length ? null : 'empty', s.idle ? 'live.noPlayersIdle' : 'live.noPlayers');

  // bots
  const bots = s.bots || [];
  $('#live-bot-count').textContent = fmtNum(bots.length);
  $('#live-bots').replaceChildren(...bots.map((b) => { const li = clone('tpl-live-bot'); setText(bind(li, 'name'), b.name); return li; }));
  listState('live-bots-state', bots.length ? null : 'empty', 'live.noBots');

  // standings
  const rows = s.standings || [];
  $('#live-standings tbody').replaceChildren(...rows.map((r) => {
    const tr = clone('tpl-standing');
    tr.dataset.left = r.gone ? 'true' : 'false';
    const rank = bind(tr, 'place');
    rank.textContent = fmtNum(r.place);
    rank.dataset.rank = String(r.place);
    setText(bind(tr, 'name'), r.name);
    bind(tr, 'botBadge').hidden = !r.isBot;
    bind(tr, 'leftBadge').hidden = !r.gone;
    bind(tr, 'points').textContent = fmtNum(r.points);
    bind(tr, 'rounds').textContent = fmtNum(r.rounds);
    apply(tr);
    return tr;
  }));
  listState('live-standings-state', rows.length ? null : 'empty', 'live.noStandings');

  $('#btn-skip').disabled = false;
  $('#btn-reset').disabled = false;
}

/* ---------- confirm dialog ---------- */

/** Opens the confirm dialog; action runs on Confirm (the dialog stays open with the error when it fails). */
function confirmAction({ title, text, ok, danger, action, vars }) {
  const d = $('#confirm');
  d.classList.toggle('danger', !!danger);
  setKey($('#confirm-title'), title);
  setKey($('#confirm-text'), text, vars);
  setKey($('#confirm-ok'), ok || 'common.confirm');
  const okBtn = $('#confirm-ok');
  okBtn.className = 'btn ' + (danger ? 'btn-danger' : 'btn-primary');
  okBtn.disabled = false;
  $('#confirm-error').hidden = true;
  d._action = action;
  d.showModal();
  $('#confirm-cancel').focus();
}

async function onConfirmOk() {
  const d = $('#confirm');
  const okBtn = $('#confirm-ok');
  if (!d._action || okBtn.disabled) return;
  okBtn.disabled = true; okBtn.classList.add('is-busy');
  try {
    await d._action();
    d._action = null;
    d.close();
  } catch (e) {
    if (authLost(e)) { d.close(); return; }
    setKey($('#confirm-error'), errorKey(e));
    $('#confirm-error').hidden = false;
  } finally { okBtn.disabled = false; okBtn.classList.remove('is-busy'); }
}

function onSkip() {
  const s = app.live || {};
  const next = s.minigames && s.index >= 0 && s.index + 1 < s.minigames.length ? gameName(s.minigames[s.index + 1]) : null;
  confirmAction({
    title: 'confirm.skipTitle', text: next ? 'confirm.skipText' : 'confirm.skipTextPodium', vars: { next: next || '' }, ok: 'live.skip',
    action: async () => { await api.skip(); toast('toast.skipped'); pollLive(); },
  });
}

function onReset() {
  confirmAction({
    title: 'confirm.resetTitle', text: 'confirm.resetText', vars: { n: app.live && app.live.rotation || '' }, ok: 'live.reset', danger: true,
    action: async () => { await api.reset(); toast('toast.reset'); pollLive(); },
  });
}

/* ---------- settings ---------- */

const NUMBERS = ['minPlayers', 'practiceCapSeconds', 'podiumSeconds', 'idleGraceSeconds', 'rallyLaps',
  'banterQuietSeconds', 'banterGapSeconds', 'lobbyChatGapSeconds'];
const FLAGS = ['writerEnabled', 'voiceEnabled'];

async function loadSettings() {
  if (!$('#settings-form')) return;
  listState('settings-state', 'loading');
  try {
    const s = await api.settings();
    app.settings = s; app.settingsLoaded = true;
    listState('settings-state', null);
    fillSettings(s);
    if (app.live) renderLive();          // game names from `known`
  } catch (e) {
    if (authLost(e)) return;
    listState('settings-state', 'error', errorKey(e), loadSettings);
  }
}

function fillSettings(s) {
  const f = $('#settings-form');
  for (const k of NUMBERS) if (f.elements[k]) f.elements[k].value = s[k] ?? '';
  for (const k of FLAGS) if (f.elements[k]) f.elements[k].checked = !!s[k];
  const known = (s.known && s.known.length ? s.known.map((g) => g.id) : KNOWN_ORDER).slice();
  for (const g of s.minigames || []) if (!known.includes(g)) known.push(g);
  const enabled = new Set(s.minigames || []);
  $('#minigame-options').replaceChildren(...known.map((id) => {
    const el = clone('tpl-minigame-option');
    setText(bind(el, 'game'), gameName(id));
    const cb = el.querySelector('input');
    cb.value = id; cb.checked = enabled.has(id);
    return el;
  }));
  clearInvalid();
  updateDirty();
}

function readSettings() {
  const f = $('#settings-form');
  const out = {};
  for (const k of NUMBERS) { const v = f.elements[k].value.trim(); out[k] = v === '' ? NaN : Number(v); }
  for (const k of FLAGS) out[k] = f.elements[k].checked;
  out.minigames = $$('#minigame-options input[name=minigames]').filter((c) => c.checked).map((c) => c.value);
  return out;
}

function fieldOf(name) {
  if (name === 'minigames') return $('#set-minigames');
  const el = $('#settings-form').elements[name];
  return el && el.closest('.field');
}

function setInvalid(name, key, vars) {
  const field = fieldOf(name);
  if (!field) return;
  field.classList.add('invalid');
  setKey(field.querySelector('.field-error'), key, vars);
  const ctl = name === 'minigames' ? field : $('#settings-form').elements[name];
  if (ctl && ctl.setAttribute) ctl.setAttribute('aria-invalid', 'true');
}

function clearInvalid() {
  for (const f of $$('#settings-form .field.invalid')) {
    f.classList.remove('invalid');
    const e = f.querySelector('.field-error'); if (e) e.textContent = '';
  }
  for (const c of $$('#settings-form [aria-invalid]')) c.removeAttribute('aria-invalid');
  $('#settings-error').hidden = true;
}

/** Client-side checks from the inputs' min / max (the server checks again). Returns the error count. */
function validateSettings(s) {
  clearInvalid();
  let n = 0;
  const f = $('#settings-form');
  for (const k of NUMBERS) {
    const el = f.elements[k];
    const lo = Number(el.min), hi = Number(el.max);
    if (!Number.isFinite(s[k]) || !Number.isInteger(s[k]) || s[k] < lo || s[k] > hi) { setInvalid(k, 'settings.errRange', { min: lo, max: hi }); n++; }
  }
  if (!s.minigames.length) { setInvalid('minigames', 'settings.errGames'); n++; }
  return n;
}

const sameSettings = (a, b) => NUMBERS.every((k) => Number(a[k]) === Number(b[k])) && FLAGS.every((k) => !!a[k] === !!b[k])
  && [...(a.minigames || [])].sort().join() === [...(b.minigames || [])].sort().join();

function updateDirty() {
  if (!app.settings) return;
  const cur = readSettings();
  const dirty = !sameSettings(cur, app.settings);
  $('#settings-savebar').dataset.dirty = String(dirty);
  $('#settings-nav-dirty').hidden = !dirty;
  setKey($('#settings-dirty-text'), dirty ? 'settings.unsaved' : 'settings.upToDate');
  $('#settings-save').disabled = !dirty;
  const n = cur.minigames.length;
  $('#enabled-count').textContent = t('settings.enabledCount', { n, of: $$('#minigame-options input').length });
  return dirty;
}

function onSettingsInput() {
  if (updateDirty()) validateSettings(readSettings()); else clearInvalid();
}

async function onSettingsSave(ev) {
  ev.preventDefault();
  const s = readSettings();
  if (validateSettings(s)) { const first = $('#settings-form .field.invalid input, #settings-form .field.invalid'); if (first && first.focus) first.focus(); return; }
  const btn = $('#settings-save');
  btn.disabled = true; btn.classList.add('is-busy');
  try {
    const r = await api.saveSettings(s);
    const saved = r && r.settings ? r.settings : s;
    app.settings = { ...app.settings, ...saved };
    fillSettings(app.settings);
    toast('toast.saved');
  } catch (e) {
    if (authLost(e)) return;
    const errs = e instanceof ApiError && e.body && e.body.errors;
    if (errs) for (const [k, v] of Object.entries(errs)) setInvalid(k, v === 'empty' ? 'settings.errGames' : 'settings.errServerField');
    setKey($('#settings-error'), errs ? 'settings.errFix' : errorKey(e));
    $('#settings-error').hidden = false;
    toast('toast.saveFailed', 'error');
    updateDirty();
  } finally { btn.classList.remove('is-busy'); }
}

/* ---------- players ---------- */

async function searchPlayers(q) {
  app.playersQ = q;
  listState('players-list-state', 'loading');
  try {
    const r = await api.players(q);
    if (app.playersQ !== q) return;          // a newer search is on its way
    app.players = r.players || [];
    renderPlayers();
  } catch (e) {
    if (authLost(e)) return;
    $('#players-list').replaceChildren();
    listState('players-list-state', 'error', errorKey(e), () => searchPlayers(q));
  }
}

function renderPlayers() {
  const list = app.players || [];
  $('#players-count').textContent = fmtNum(list.length);
  $('#players-list').replaceChildren(...list.map((p) => {
    const li = clone('tpl-player-result');
    const b = li.querySelector('.directory-person');
    b.dataset.id = p.employeeId;
    b.setAttribute('aria-pressed', String(p.employeeId === app.profileId));
    setText(bind(li, 'name'), p.name || p.employeeId);
    setText(bind(li, 'employeeId'), p.employeeId);
    bind(li, 'bannedBadge').hidden = !p.banned;
    const ls = bind(li, 'lastSeen');
    ls.textContent = p.lastSeen ? fmtAgo(p.lastSeen) : '—';
    if (p.lastSeen) { ls.dateTime = p.lastSeen; ls.title = fmtDate(p.lastSeen); }
    bind(li, 'rounds').textContent = fmtNum(p.rounds);
    b.addEventListener('click', () => openProfile(p.employeeId));
    apply(li);
    return li;
  }));
  listState('players-list-state', list.length ? null : 'empty', app.playersQ ? 'players.noMatch' : 'players.none');
}

async function openProfile(id) {
  app.profileId = id;
  for (const b of $$('#players-list .directory-person')) b.setAttribute('aria-pressed', String(b.dataset.id === id));
  $('#profile-content').hidden = true;
  const st = $('#profile-state');
  st.hidden = false;
  const s = clone('tpl-list-state'); setKey(bind(s, 'message'), 'common.loading'); st.replaceChildren(s);
  try {
    const p = await api.player(id);
    if (app.profileId !== id) return;
    app.profile = p;
    renderProfile();
  } catch (e) {
    if (authLost(e)) return;
    const s2 = clone('tpl-list-state'); s2.dataset.kind = 'error';
    setKey(bind(s2, 'message'), e instanceof ApiError && e.status === 404 ? 'profile.notFound' : errorKey(e));
    const r = bind(s2, 'retry'); r.hidden = false; r.addEventListener('click', () => openProfile(id));
    apply(s2);
    st.replaceChildren(s2);
  }
}

function perGameOf(p) {
  if (Array.isArray(p.perGame)) return p.perGame;
  const by = new Map();
  for (const r of p.rounds || []) {
    const g = by.get(r.game) || { game: r.game, rounds: 0, wins: 0, places: 0, points: 0 };
    g.rounds++; if (r.place === 1) g.wins++; g.places += Number(r.place) || 0; g.points += Number(r.points) || 0;
    by.set(r.game, g);
  }
  return [...by.values()].map((g) => ({ ...g, avgPlace: g.rounds ? g.places / g.rounds : null }));
}

function renderProfile() {
  const p = app.profile;
  if (!p) return;
  $('#profile-state').hidden = true;
  $('#profile-content').hidden = false;
  setText($('#profile-name'), p.name || p.employeeId);
  setText($('#profile-id'), p.employeeId);
  $('#profile-banned').hidden = !p.banned;
  setText($('#profile-last-seen'), p.lastSeen ? t('player.lastSeenAgo', { ago: fmtAgo(p.lastSeen) }) : '');

  const ban = $('#profile-ban');
  ban.dataset.action = p.banned ? 'unban' : 'ban';
  ban.className = 'btn ' + (p.banned ? 'btn-secondary' : 'btn-danger-outline');
  setKey(ban.querySelector('span'), p.banned ? 'profile.unban' : 'profile.ban');

  // prefs
  const pr = p.prefs || {};
  const prefs = $('#profile-prefs');
  const put = (k, v) => { const el = bind(prefs, k); if (el) el.textContent = v == null || v === '' ? '—' : String(v); };
  put('avatar', pr.avatar); put('car', pr.car); put('talent', pr.talent);
  put('graphics', pr.gfx);
  put('language', pr.lang === 'zh-TW' ? '中文' : pr.lang === 'en' ? 'English' : pr.lang);
  put('voiceMute', pr.voiceMute == null ? null : t(pr.voiceMute ? 'common.yes' : 'common.no'));
  const paint = bind(prefs, 'paint');
  paint.textContent = pr.paint || '—';
  if (/^#[0-9a-f]{3,8}$/i.test(pr.paint || '')) {
    const sw = document.createElement('span'); sw.className = 'paint-swatch'; sw.style.background = pr.paint; sw.setAttribute('aria-hidden', 'true');
    paint.prepend(sw);
  }

  // per minigame
  const games = perGameOf(p);
  $('#profile-games tbody').replaceChildren(...games.map((g) => {
    const tr = clone('tpl-profile-game');
    setText(bind(tr, 'game'), gameName(g.game));
    bind(tr, 'rounds').textContent = fmtNum(g.rounds);
    bind(tr, 'wins').textContent = fmtNum(g.wins);
    bind(tr, 'avgPlace').textContent = g.avgPlace == null ? '—' : fmtNum(g.avgPlace, 1);
    bind(tr, 'points').textContent = fmtNum(g.points);
    return tr;
  }));
  listState('profile-games-state', games.length ? null : 'empty', 'profile.noGames');

  // recent rounds
  const rounds = p.rounds || [];
  $('#profile-rounds').replaceChildren(...rounds.map((r) => {
    const li = clone('tpl-profile-round');
    setText(bind(li, 'game'), gameName(r.game));
    const d = bind(li, 'date'); d.textContent = fmtDate(r.date); if (r.date) d.dateTime = r.date;
    const src = bind(li, 'source'); const sk = r.source === 'party' ? 'party' : 'online';
    src.dataset.status = sk; setKey(src, 'source.' + sk);
    bind(li, 'place').textContent = r.of ? `${fmtNum(r.place)}/${fmtNum(r.of)}` : fmtNum(r.place);
    bind(li, 'points').textContent = fmtNum(r.points);
    apply(li);
    return li;
  }));
  listState('profile-rounds-state', rounds.length ? null : 'empty', 'profile.noRounds');

  // rotations
  const rots = p.rotations || [];
  $('#profile-rotations').replaceChildren(...rots.map((r) => {
    const li = clone('tpl-profile-rotation');
    bind(li, 'number').textContent = fmtNum(r.rotation);
    const d = bind(li, 'date'); d.textContent = fmtDate(r.date); if (r.date) d.dateTime = r.date;
    const rank = bind(li, 'place');
    rank.textContent = r.of ? `${fmtNum(r.place)}/${fmtNum(r.of)}` : fmtNum(r.place);
    rank.dataset.rank = String(r.place);
    apply(li);
    return li;
  }));
  listState('profile-rotations-state', rots.length ? null : 'empty', 'profile.noRotations');
}

function onBan() {
  const p = app.profile;
  if (!p) return;
  const on = !p.banned;
  confirmAction({
    title: on ? 'confirm.banTitle' : 'confirm.unbanTitle', text: on ? 'confirm.banText' : 'confirm.unbanText',
    vars: { name: p.name || p.employeeId, id: p.employeeId }, ok: on ? 'profile.ban' : 'profile.unban', danger: on,
    action: async () => {
      await api.ban(p.employeeId, on);
      toast(on ? 'toast.banned' : 'toast.unbanned', 'success', { name: p.name || p.employeeId });
      await openProfile(p.employeeId);
      if (app.players) { const x = app.players.find((y) => y.employeeId === p.employeeId); if (x) { x.banned = on; renderPlayers(); } }
    },
  });
}

/* ---------- health ---------- */

async function loadHealth() {
  if (!app.health) listState('health-cards-state', 'loading');
  try {
    const r = await api.health();
    app.health = r.checks || r;
    listState('health-cards-state', null);
    renderHealth();
  } catch (e) {
    if (authLost(e)) return;
    if (!app.health) { $('#health-cards').replaceChildren(); listState('health-cards-state', 'error', errorKey(e), loadHealth); }
    else toast(errorKey(e), 'error');
  }
}

function renderHealth() {
  const h = app.health || {};
  $('#health-cards').replaceChildren(...SERVICES.map(([id, name]) => {
    const c = h[id] || { state: 'down', detail: '' };
    const state = ['ok', 'degraded', 'down', 'disabled'].includes(c.state) ? c.state : c.ok === true ? 'ok' : c.ok === false ? 'down' : 'down';
    const el = clone('tpl-health-card');
    el.dataset.state = state;
    el.dataset.service = id;
    setText(bind(el, 'service'), name);
    setKey(bind(el, 'purpose'), 'service.' + id);
    setKey(bind(el, 'state'), 'health.' + state);
    const ms = Number(c.ms);
    bind(el, 'latency').textContent = c.ms != null && Number.isFinite(ms) ? fmtNum(Math.round(ms)) : '—';
    bind(el, 'latencyUnit').hidden = !(c.ms != null && Number.isFinite(ms));
    setText(bind(el, 'detail'), c.detail || '—');
    const at = bind(el, 'checked'); at.textContent = c.checkedAt ? fmtAgo(c.checkedAt) : '—'; if (c.checkedAt) { at.dateTime = c.checkedAt; at.title = fmtDate(c.checkedAt); }
    apply(el);
    return el;
  }));
}

/* ---------- wiring ---------- */

function rerender() {
  if ($('#screen-console').hidden) { if (!$('#screen-denied').hidden) showDenied(); return; }
  renderLive(); renderConn();
  if (app.settings) { const cur = readSettings(); fillSettings(app.settings); restoreForm(cur); }
  if (app.players) renderPlayers();
  if (app.profile && !$('#profile-content').hidden) renderProfile();
  if (app.health) renderHealth();
}

/** Puts unsaved form values back after the game toggles were rebuilt (a language switch). */
function restoreForm(cur) {
  const f = $('#settings-form');
  for (const k of NUMBERS) f.elements[k].value = Number.isFinite(cur[k]) ? cur[k] : '';
  for (const k of FLAGS) f.elements[k].checked = cur[k];
  for (const c of $$('#minigame-options input')) c.checked = cur.minigames.includes(c.value);
  onSettingsInput();
}

function wire() {
  $('#signin-form').addEventListener('submit', onSignIn);
  $('#denied-signout').addEventListener('click', signOut);
  $('#signout').addEventListener('click', signOut);
  for (const b of $$('[data-lang-toggle]')) b.addEventListener('click', () => setLang(getLang() === 'zh-TW' ? 'en' : 'zh-TW'));
  onLang(rerender);
  for (const b of $$('[data-tab]')) b.addEventListener('click', () => selectTab(b.dataset.tab));
  window.addEventListener('hashchange', () => { const tab = tabFromHash(); if (tab && tab !== app.tab && !$('#screen-console').hidden) selectTab(tab, false); });
  $('#btn-skip').addEventListener('click', onSkip);
  $('#btn-reset').addEventListener('click', onReset);
  $('#confirm-ok').addEventListener('click', onConfirmOk);
  $('#confirm-cancel').addEventListener('click', () => $('#confirm').close());
  $('#confirm').addEventListener('close', () => { $('#confirm')._action = null; });
  $('[data-retry="live"]').addEventListener('click', pollLive);
  const form = $('#settings-form');
  form.addEventListener('input', onSettingsInput);
  form.addEventListener('change', onSettingsInput);
  form.addEventListener('submit', onSettingsSave);
  $('#players-search').addEventListener('submit', (e) => { e.preventDefault(); clearTimeout(app.searchTimer); searchPlayers($('#players-q').value.trim()); });
  $('#players-q').addEventListener('input', () => { clearTimeout(app.searchTimer); app.searchTimer = setTimeout(() => searchPlayers($('#players-q').value.trim()), 250); });
  $('#profile-ban').addEventListener('click', onBan);
  window.addEventListener('beforeunload', (e) => { if (!$('#screen-console').hidden && $('#settings-savebar').dataset.dirty === 'true') { e.preventDefault(); e.returnValue = ''; } });
  document.addEventListener('visibilitychange', () => { if (!document.hidden && !$('#screen-console').hidden) pollLive(); });
}

boot();
