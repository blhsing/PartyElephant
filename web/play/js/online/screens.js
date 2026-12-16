// Party Elephant Online: the online screens and the settings rows. Design: astra (gpt-6.3-astra, thread astra-online-ui).
//   signinScreen  TMC sign-in (a plain form: in-app browsers and Wi-Fi sign-in popups, no popups / redirects)
//   olobbyScreen  the online lobby / wait screen: status card, rotation strip, "Watch the TV view" switch, the rotation's ranking
//   opodiumScreen the rotation podium (the podium screen with the online title and the next rotation's countdown)
//   tvScreen      the TV broadcast view (js/tv/), with "Back to playing" on a phone; a fallback screen when the view cannot load
//   settingsRows  Host voice (mute + volume) and the signed-in account, in the settings sheet
//   syncCaptionSlot  gives every mounted screen its host-caption slot (voice.js setCaptionSlot)
import { h, t, env, getLang, prefs } from '../base.js';
import { btn, icon, garland, pao, toyTitle, toast, avatarTile, slotMarker, slotInfo } from '../widgets.js';
import { S, changed, players, hooks, slotOf, isMe } from '../store.js';
import { badgeImg } from '../icons3d.js';
import { rankList, podiumScreen, mgName, botMark } from '../screens-game.js';
import { pageBase, wantsTvView } from './api.js';
import { onSay, setCaptionSlot, captionSlot, onCaption } from './voice.js';
import { adminSettingsRow, tvTools } from './adminlink.js';
// online.js imports this file and this file uses online.js: an import cycle, fine since both only use each other inside functions
import * as ol from './online.js';

const O = () => ol.O || {};
const sigOf = (...a) => JSON.stringify(a);
const heroTitle = () => h('div.hero-title', toyTitle(t('app.title'), getLang() === 'zh-TW' ? '' : 'latin'));
const GLYPH = { sizzle: 'flame', glide: 'glider', trapdoor: 'trapdoor', bumper: 'bumper' };
const KART = new Set(['rally', 'pop']);
export const gameBadge = (id, px) => (KART.has(id) ? badgeImg(id, px, 'ol-rot-badge') : h('span.ol-rot-glyph.' + id, icon(GLYPH[id] || 'star')));
const perp = () => (S.st && S.st.perpetual) || null;

// ---------------------------------------------------------------- 1. sign-in
export function signinScreen() {
  const account = h('input.text-input.ol-in', {
    id: 'ol-account', type: 'text', name: 'username', autocomplete: 'username', autocapitalize: 'off', autocorrect: 'off', spellcheck: false,
    inputMode: 'email', enterKeyHint: 'next', placeholder: t('online.signin.accountPh'), required: true,
  });
  const password = h('input.text-input.ol-in', {
    id: 'ol-password', type: 'password', name: 'password', autocomplete: 'current-password', enterKeyHint: 'go', placeholder: t('online.signin.passwordPh'), required: true,
  });
  const error = h('div.ol-signin-msg.ol-error', { id: 'ol-signin-error', role: 'alert', 'aria-atomic': 'true' });
  const success = h('div.ol-signin-msg.ol-success', { role: 'status', 'aria-live': 'polite', 'aria-atomic': 'true' });
  const goIcon = h('span.ol-go-icon', { 'aria-hidden': 'true' }, icon('lock'));
  const goLbl = h('span.lbl', t('online.signin.go'));
  // a native submit button (btn() is a checkbox-backed label on iOS): Enter submits, password managers see a normal form
  const go = h('button.btn.green.block.ol-signin-go', { type: 'submit' }, goIcon, h('span.lbl-wrap', goLbl));
  let busy = false, signedIn = false, dead = false, retryAt = 0, retryTimer = 0;
  const form = h('form.ol-signin-form', { method: 'post', action: '#', autocomplete: 'on', noValidate: true, onsubmit: submit },
    h('label.field', { for: 'ol-account' }, h('span', t('online.signin.account')), account),
    h('label.field', { for: 'ol-password' }, h('span', t('online.signin.password')), password),
    error, success, go);
  const watch = h('button.linkbtn.ol-signin-watch', { type: 'button', onclick: () => { if (!busy && !signedIn) hooks.enterTvView(); } },
    icon('tv'), h('span', t('online.signin.watch')));
  const el = h('div.screen.ol-signin',
    h('div.scroll.ol-signin-scroll',
      h('div.hero.ol-hero', garland(), pao('bob'), heroTitle()),
      h('div.ol-signin-content',
        h('section.giftbox.card.ol-signin-card',
          h('h2.tab.gold', t('online.signin.title')),
          h('p.ol-signin-lead', t('online.signin.lead')),
          form,
          h('p.ol-signin-privacy', icon('lock'), h('span', t('online.signin.privacy')))),
        watch)));
  // no connection badge before signing in: app.css hides it on body[data-screen="signin"] (the header rebuilds its classes itself)

  function clearError() {
    error.replaceChildren();
    for (const f of [account, password]) { f.removeAttribute('aria-invalid'); f.removeAttribute('aria-describedby'); }
  }
  function showError(key, field, args, glyph = 'info') {
    clearError();
    error.replaceChildren(icon(glyph), h('span', t('online.signin.' + key, args)));
    if (field) { field.setAttribute('aria-invalid', 'true'); field.setAttribute('aria-describedby', 'ol-signin-error'); field.focus(); }
  }
  function setBusy(v) {
    busy = v;
    form.setAttribute('aria-busy', String(v));
    account.readOnly = v || signedIn;
    password.readOnly = v || signedIn;
    go.disabled = v || signedIn || retryAt > Date.now();
    watch.disabled = v || signedIn;
    go.classList.toggle('ol-busy', v);
    goIcon.replaceChildren(icon(signedIn ? 'check' : v ? 'hourglass' : 'lock'));
    goLbl.textContent = t(signedIn ? 'online.signin.done' : v ? 'online.signin.busy' : 'online.signin.go');
  }
  function refreshThrottle() {
    if (dead) return;
    const remaining = retryAt - Date.now();
    if (remaining <= 0) { retryAt = 0; clearTimeout(retryTimer); clearError(); setBusy(false); return; }
    const n = Math.ceil(remaining / 60000);
    showError('throttledMin', null, { n }, 'hourglass');
    go.disabled = true;
    clearTimeout(retryTimer);
    retryTimer = setTimeout(refreshThrottle, Math.min(remaining, remaining - (n - 1) * 60000 + 50));
  }
  const edited = () => { if (!busy && !signedIn && retryAt <= Date.now()) clearError(); };
  account.addEventListener('input', edited);
  password.addEventListener('input', edited);
  async function submit(e) {
    e.preventDefault();
    if (busy || signedIn || dead || retryAt > Date.now()) return;
    const a = account.value.trim(), p = password.value;
    if (!a) { showError('needAccount', account); return; }
    if (!p) { showError('needPassword', password); return; }
    clearError();
    setBusy(true);
    account.blur(); password.blur();
    let r;
    try { r = await ol.submitSignIn(a, p); } catch { r = { ok: false, reason: 'network' }; }
    if (dead) return;
    password.value = '';
    if (r.ok) {
      signedIn = true;
      setBusy(false);
      success.replaceChildren(icon('check'), h('span', t('online.signin.ok', { name: r.name })));
      watch.hidden = true;
      return;  // online.js moves on after the success dwell
    }
    setBusy(false);
    switch (r.reason) {
      case 'bad': showError('bad', password); break;
      case 'missing': showError('needPassword', password); break;
      case 'banned': showError('banned', null, undefined, 'lock'); break;
      case 'throttled':
        if (Number.isFinite(Number(r.retryAfter)) && r.retryAfter > 0) { retryAt = Date.now() + r.retryAfter * 1000; refreshThrottle(); }
        else showError('throttled', null, undefined, 'hourglass');
        break;
      case 'network': showError('network', null, undefined, 'offline'); break;
      default: showError('server', null);
    }
  }
  return {
    el,
    update() { },
    destroy() { dead = true; clearTimeout(retryTimer); password.value = ''; },
  };
}

// ---------------------------------------------------------------- 3. the rotation strip
function rotationList() {
  const config = (O().config && O().config.minigames) || [];
  const byId = new Map(config.map((m) => [m.id, m]));
  const p = perp();
  const order = (p && Array.isArray(p.minigames) && p.minigames.length ? p.minigames : null) || (S.st && Array.isArray(S.st.minigameOrder) && S.st.minigameOrder.length ? S.st.minigameOrder : null);
  const source = order ? order.map((id) => byId.get(id) || { id }) : config;
  return source.map((m) => ({ id: m.id, name: m.nameEn || m.nameZh ? mgName(m) : t('online.mg.' + m.id), short: t('online.short.' + m.id) }));
}
function rotationStrip() {
  const el = h('section.card.ol-rot', { 'aria-label': t('online.rot.title') });
  let sig = '';
  el.update = () => {
    const list = rotationList();
    const total = list.length;
    const round = Number((S.st && S.st.round) || 0);
    const rounds = Number((S.st && S.st.rounds) || total);
    const active = S.phase !== 'lobby' && !!(S.st && S.st.minigame) && round >= 1 && round <= total && !(perp() && perp().idle);
    const idx = active ? round - 1 : -1;
    const next = sigOf(list.map((m) => [m.id, m.name, m.short]), idx, rounds, getLang());
    if (next === sig) return;
    sig = next;
    el.hidden = !total;
    if (!total) return;
    el.replaceChildren(
      h('div.ol-rot-head', h('h3', t('online.rot.title')), h('span.ol-rot-count', active ? t('online.rot.count', { n: round, of: rounds }) : t('online.rot.total', { n: total }))),
      h('ol.ol-rot-list', list.map((m, i) => {
        const done = i < idx, now = i === idx;
        const state = t(done ? 'online.rot.done' : now ? 'online.rot.current' : 'online.rot.upcoming');
        return h('li.ol-rot-item' + (done ? '.ol-done' : now ? '.ol-now' : ''),
          { title: m.name, 'aria-label': t('online.rot.item', { n: i + 1, game: m.name, state }), ...(now ? { 'aria-current': 'step' } : {}) },
          h('span.ol-rot-ic', { 'aria-hidden': 'true' }, gameBadge(m.id, 36), done && h('i.ol-rot-tick', icon('check'))),
          h('span.ol-rot-name', { 'aria-hidden': 'true' }, m.short));
      })));
  };
  return el;
}

// ---------------------------------------------------------------- 4. "Watch the TV view" switch
export function watchSwitch() {
  const input = h('input', {
    type: 'checkbox', role: 'switch', 'aria-labelledby': 'ol-watch-title', 'aria-describedby': 'ol-watch-desc',
    onchange: () => { if (!input.checked || input.disabled) return; input.disabled = true; hooks.enterTvView(); },
  });
  if (env.isIOS) input.setAttribute('switch', '');
  return h('label.card.ol-watch',
    h('span.ol-watch-top', icon('tv'), h('b', { id: 'ol-watch-title' }, t('online.watch.title')), h('span.tgl.ol-switch', input, h('i', { 'aria-hidden': 'true' }))),
    h('span.ol-watch-desc', { id: 'ol-watch-desc' }, t('online.watch.text')));
}

// ---------------------------------------------------------------- the rotation's ranking
/** The rotation's standings from `state.perpetual` (players who left included); the session's ranking when the service sends none. */
function standingsList() {
  const p = perp();
  const rows = p && Array.isArray(p.standings) ? p.standings : null;
  if (!rows) return players().some((x) => (x.points || 0) > 0 || x.rank > 0) ? rankList() : null;
  if (!rows.length) return null;
  return h('ol.rank', rows.map((r, i) => {
    const me = r.playerId != null && isMe(r.playerId);
    const n = r.playerId != null ? slotOf(r.playerId) : 0;
    const live = r.playerId != null && players().some((x) => x.id === r.playerId && !x.left);
    const cls = r.place === 1 ? 'gold' : r.place === 2 ? 'silver' : r.place === 3 ? 'bronze' : 'plain';
    return h('li.rk' + (me ? '.me' : '') + (!live ? '.left' : ''), { style: { '--i': String(Math.min(i, 14)), '--c': n ? slotInfo(n).color : '#C9D3E6' } },
      h('span.rosette.' + cls, r.place > 0 ? String(r.place) : '–'),
      h('span.rost-av', avatarTile(r.avatarId, 38), n ? slotMarker(n, 20) : null, botMark(r)),
      h('span.rk-name', h('b.name', r.name), !live && h('em', t('common.left'))),
      h('span.rk-pts', String(r.points || 0)));
  }));
}

// ---------------------------------------------------------------- 3. online lobby / wait
export function olobbyScreen() {
  const phone = !wantsTvView();   // a desktop that chose to play anyway gets no watch switch
  const strip = rotationStrip();
  const tab = h('h2.tab');
  const lead = h('p.lead');
  const sub = h('p.sub.ol-status-sub');
  const online = h('span.count.ol-online-count');
  const list = h('div.ol-rank-list');
  const status = h('section.giftbox.card.waitcard.ol-status', tab, pao('bob'), h('div.ol-status-copy', lead, sub));
  const edit = btn({ label: t(S.tmcName ? 'online.lobby.editAvatar' : 'lobby.edit'), icon: 'pencil', kind: 'cream', onclick: () => { S.editing = true; changed(); } });
  const bar = h('div.bottombar', edit);
  const el = h('div.screen.lobby.ol-lobby.ol-with-rail',
    h('div.ol-cap-slot.ol-page-slot', garland()),
    h('div.scroll.ol-lobby-scroll', status, strip, phone && watchSwitch(),
      h('section.ol-ranking', h('div.sec-head', h('h3', t('online.rank.title')), online), list),
      h('div.bar-space')),
    bar);
  let statusSig = '', rankSig = '', countSig = '';
  return {
    el,
    update() {
      strip.update();
      const mg = S.st && S.st.minigame;
      const you = S.you || {};
      const running = S.phase !== 'lobby' && !!mg && !(perp() && perp().idle);
      const variant = !running ? 'idle' : you.playing && !you.late ? 'soon' : 'late';
      const n = S.st && S.st.phaseEndsIn;
      const seconds = variant === 'late' && S.phase === 'playing' && n != null && Number.isFinite(Number(n)) ? Math.max(0, Math.ceil(Number(n))) : null;
      const people = players();
      const humans = people.filter((p) => !p.isBot && !p.left && p.connected).length;
      const game = mg ? (mg.nameEn || mg.nameZh ? mgName(mg) : t('online.mg.' + mg.id)) : '';
      const ns = sigOf(variant, game, seconds, getLang());
      if (ns !== statusSig) {
        statusSig = ns;
        el.dataset.variant = variant;
        tab.className = 'tab ' + (variant === 'late' ? 'ice' : variant === 'soon' ? 'green' : 'gold');
        tab.textContent = t('online.status.' + variant + '.tab');
        lead.textContent = t('online.status.' + variant + '.lead');
        const detail = variant === 'idle' ? t('online.status.idle.sub') : variant === 'soon' ? t('online.status.next', { game }) : t('online.status.now', { game });
        sub.replaceChildren(icon(variant === 'idle' ? 'bot' : variant === 'soon' ? 'star' : 'tv'),
          h('span.ol-status-detail', detail, seconds != null && h('span.ol-status-time', ' · ', t('online.status.endsIn', { n: seconds }))));
      }
      const nc = sigOf(humans, getLang());
      if (nc !== countSig) { countSig = nc; online.textContent = t('online.count', { n: humans }); }
      // the ranking is rebuilt only when it changes (never for a countdown tick: no replayed row animations, no scroll jumps)
      const nr = sigOf(getLang(), S.playerId, perp() && perp().standings, people.map((p) => [p.id, p.slot, p.points, p.rank, p.left, p.connected, p.isBot, p.name, p.avatarId]));
      if (nr !== rankSig) {
        rankSig = nr;
        list.replaceChildren(standingsList() || h('p.ol-rank-empty', icon('star'), h('span', t('online.rank.empty'))));
      }
      bar.hidden = !S.canEdit;
      el.classList.toggle('ol-no-bar', !S.canEdit);
    },
  };
}

// ---------------------------------------------------------------- 7. rotation podium
function onlinePodiumTitle() {
  const text = t('online.podium.title');
  return h('h2.title.big.ol-podium-title', { 'aria-label': text },
    getLang() === 'zh-TW' ? h('span.ol-podium-word', { 'aria-hidden': 'true' }, toyTitle(text))
      : text.split(' ').map((w) => h('span.ol-podium-word', { 'aria-hidden': 'true' }, toyTitle(w))));
}
export function opodiumScreen() {
  const scr = podiumScreen(false);
  scr.el.classList.add('ol-podium', 'ol-with-rail');
  const oldGarland = [...scr.el.children].find((c) => c.classList.contains('garland'));
  scr.el.prepend(h('div.ol-cap-slot.ol-page-slot', oldGarland || garland()));
  const oldTitle = scr.el.querySelector('h2.title');
  const title = onlinePodiumTitle();
  if (oldTitle) oldTitle.replaceWith(title);
  let next = scr.el.querySelector('p.next');
  if (!next) next = h('p.next');
  next.classList.add('ol-podium-next');
  if (title.parentNode) title.after(next);
  let last = '';
  const updateCountdown = () => {
    const rem = S.st && S.st.phaseEndsIn;
    const n = rem != null && Number.isFinite(Number(rem)) ? Math.max(0, Math.ceil(Number(rem))) : null;
    const s = sigOf(n, getLang());
    if (s === last) return;
    last = s;
    next.replaceChildren(icon('hourglass'), h('span', n != null && n > 0 ? t('online.podium.next', { n }) : t('online.podium.nextSoon')));
  };
  updateCountdown();
  const base = scr.update && scr.update.bind(scr);
  scr.update = () => { if (base) base(); updateCountdown(); };
  return scr;
}

// ---------------------------------------------------------------- 4 + 8. TV view
/**
 * The TV broadcast view is built in js/tv/ by the TV-view helper. Its entry is `js/tv/tvview.js`:
 *   export function mountTvView(host, { base, config, phone, say, feed, exit, getControlExclusion }) → { destroy() }
 *   host: the element to fill; base: the page root URL; config: api/online/config; phone: true on a phone (the way back is ours, top
 *   right); say(m): hand the view's own `say` frames here (voice + caption, deduplicated with the phone socket's); feed: on a phone that
 *   joined and switched to watching, the socket already carries the TV frames — feed.subscribe(f) → unsubscribe gives them ({t:'tv'});
 *   null on a desktop / before joining (the view opens its own ?role=tv socket); exit(): leave the view (phone);
 *   getControlExclusion() → {left, top, right, bottom, width, height} | null: the top-right controls (Admin, Back to playing) in the
 *   host's CSS pixels with clearance: a top-right broadcast graphic that would meet it moves below it (adminlink.js tvTools).
 *   The page's own controls are drawn over the view by this screen; a TV view used elsewhere can build the same with tvTools().
 * If it cannot load, a fallback screen offers to play on this device instead.
 */
function tvUnavailable(phone, guest) {
  return h('div.screen.status.ol-tv-missing', garland(),
    h('div.status-in', h('div.ol-missing-content', pao('sad'), h('h2.title', t('online.tv.missingTitle')), h('p.status-msg', t('online.tv.missingText')),
      btn({ label: t(phone ? (guest ? 'online.tv.backSignIn' : 'online.tv.back') : 'online.tv.playHere'), icon: phone ? 'back' : 'phone', kind: 'green', block: true, onclick: () => ol.leaveTvView() }))));
}
export function tvScreen() {
  const phone = ol.tvOnPhone();
  const guest = phone && !O().auth && !S.registered;
  const host = h('div.ol-tv-host');
  const back = phone && h('button.ol-tv-back', { type: 'button', onclick: () => ol.leaveTvView() },
    h('span.ol-tv-back-face', icon('back'), h('span', t(guest ? 'online.tv.backSignIn' : 'online.tv.back'))));
  const tools = tvTools({ phone, back, host });   // top right: the admin's Admin control, then the phone's way back
  const el = h('div.screen.ol-tv', host, h('div.ol-cap-slot.ol-tv-slot'), tools.el);
  let view = null, dead = false;
  const feed = O().watching ? { subscribe: (f) => ol.subscribeTvFeed(f) } : null;
  import('../tv/tvview.js').then((m) => {
    if (dead) return;
    if (typeof m.mountTvView !== 'function') throw new Error('tvview.js: no mountTvView');
    view = m.mountTvView(host, { base: pageBase().href, config: O().config, phone, say: (x) => onSay(x), feed, exit: () => ol.leaveTvView(), getControlExclusion: tools.exclusion });
  }).catch((e) => {
    console.warn('TV view', e);
    if (dead) return;
    try { if (view && view.destroy) view.destroy(); } catch { }
    view = null;
    setCaptionSlot(null);
    el.classList.remove('ol-tv');
    el.classList.add('ol-tv-fallback');
    el.replaceChildren(tvUnavailable(phone, guest));
  });
  return { el, update() { tools.sync(); }, destroy() { dead = true; tools.destroy(); if (view && view.destroy) try { view.destroy(); } catch (e) { console.error(e); } } };
}

// ---------------------------------------------------------------- 6. settings rows (openSettings, online mode only)
export function settingsRows(row, toggle, slider) {
  const rows = [];
  if (O().config && O().config.voice) {
    let volumeInput = null, voiceRow = null;
    const voiceToggle = toggle(!prefs.voiceMute, (on) => {
      hooks.setVoiceMuted(!on);
      if (volumeInput) volumeInput.disabled = !on;
      if (voiceRow) voiceRow.classList.toggle('ol-muted', !on);
      if (on) toast(t('online.voice.on'));
    }, t('online.voice.title'));
    const volume = slider(hooks.voiceVolume(), (v) => hooks.setVoiceVolume(v), t('online.voice.volume'));
    volumeInput = volume.matches && volume.matches('input') ? volume : volume.querySelector('input');
    if (volumeInput) volumeInput.disabled = !!prefs.voiceMute;
    voiceRow = row('volume', t('online.voice.title'), voiceToggle, [volume, h('p.fine.ol-voice-desc', t('online.voice.desc'))]);
    voiceRow.classList.add('ol-voice');
    voiceRow.classList.toggle('ol-muted', !!prefs.voiceMute);
    rows.push(voiceRow);
  }
  const a = O().auth;
  if (a) {
    const signOut = btn({ label: t('online.account.signOut'), icon: 'door', kind: 'cream', small: true, block: true, onclick: () => hooks.signOut() });
    const accountRow = row('lock', t('online.account.title'), null, [
      h('div.ol-acct', h('span.ol-acct-as', t('online.account.as')),
        h('div.ol-acct-person', h('b.ol-acct-name', { dir: 'auto' }, a.name || S.tmcName || ''), ' ', a.employeeId != null && h('span.ol-acct-id', t('online.account.id', { id: a.employeeId })))),
      signOut,
    ]);
    accountRow.classList.add('ol-account');
    rows.push(accountRow);
    const adminRow = adminSettingsRow(row);   // the admin only (adminlink.js)
    if (adminRow) rows.push(adminRow);
  }
  return rows;
}

// ---------------------------------------------------------------- 5. caption slots
/**
 * After app.js mounts a screen: its caption slot. The online lobby, podium and TV view have their own; the results screen gets the
 * garland band, the portrait controller a band above its title row, the drive screens a slot in the gap between the HUD clusters
 * (it turns with them). Sign-in, join, connect and the kart pick show no caption.
 */
export function syncCaptionSlot(scr) {
  const el = scr && scr.el;
  if (!el) { setCaptionSlot(null); return; }
  let slot = el.querySelector('.ol-cap-slot');
  const mid = !slot && el.querySelector('.ra-topmid');   // the drive screens (.screen.play too): the HUD gap
  if (mid) { slot = h('div.ol-cap-slot.ol-drive-slot'); mid.append(slot); }
  else if (!slot && el.classList.contains('results')) {
    const g = [...el.children].find((c) => c.classList.contains('garland'));
    slot = h('div.ol-cap-slot.ol-page-slot', g || garland());
    el.prepend(slot);
    el.classList.add('ol-with-rail');
  } else if (!slot && el.classList.contains('play')) {
    const top = [...el.children].find((c) => c.classList.contains('play-top'));
    slot = h('div.ol-cap-slot.ol-play-slot');
    if (top) top.before(slot); else el.prepend(slot);
    el.classList.add('ol-play');
  }
  setCaptionSlot(slot || null);
  driveWatch(slot && slot.classList.contains('ol-drive-slot') ? el : null);
}

// The drive screens: a caption never covers the banner, the practice buttons, the countdown, a warning or the item slots (rectangles
// as drawn, so it works on the turned screens); checked when a caption shows and a few times a second while it does.
let driveRoot = null, driveTimer = 0;
const BLOCKERS = ['.ra-banner.show', '.ra-practice button', '.ra-practice .btn', '.ra-slowhint', '.ra-count.show', '.ri-warn', '.po-zonearrow', '.ra-finish', '.po-out', '.ra-card', '.dr-items', '.ra-topbtns'].join(',');
function driveCheck() {
  const root = driveRoot;
  const slot = root && root.querySelector('.ol-drive-slot');
  const cap = slot && slot.querySelector('.ol-cap');
  if (!slot || !cap || cap.hidden) return;
  const r = cap.getBoundingClientRect(), gap = 8;
  let blocked = slot.clientWidth < 150 || !!document.querySelector('#sheets .sheet-wrap');
  for (const node of root.querySelectorAll(BLOCKERS)) {
    if (blocked) break;
    if (!node.getClientRects().length || getComputedStyle(node).visibility === 'hidden') continue;
    const b = node.getBoundingClientRect();
    if (!b.width || !b.height) continue;
    blocked = r.left < b.right + gap && r.right > b.left - gap && r.top < b.bottom + gap && r.bottom > b.top - gap;
  }
  slot.classList.toggle('ol-blocked', blocked);
}
function driveWatch(root) {
  driveRoot = root;
  clearInterval(driveTimer); driveTimer = 0;
  onCaption(root ? (on) => {
    clearInterval(driveTimer); driveTimer = 0;
    if (on && driveRoot) { requestAnimationFrame(driveCheck); driveTimer = setInterval(() => requestAnimationFrame(driveCheck), 300); }
  } : null);
  if (root && captionSlot()) requestAnimationFrame(driveCheck);
}
