// Party Elephant Online: the online screens and the settings rows (design: astra, .local/astra/astra-online-ui).
//   signinScreen  TMC sign-in (a plain form: in-app browsers and Wi-Fi sign-in popups, no popups / redirects)
//   olobbyScreen  the online lobby / wait screen: rotation strip, status card, "Watch the TV view" switch, the rotation's ranking
//   opodiumScreen the rotation podium (the podium screen with the online title and the next rotation's countdown)
//   tvScreen      the TV broadcast view (js/tv/), with "Back to playing" on a phone; a fallback screen when the view cannot load
//   settingsRows  Host voice (mute + volume) and the signed-in account, in the settings sheet
import { h, t, env, getLang, prefs } from '../base.js';
import { btn, icon, garland, pao, toyTitle, toast } from '../widgets.js';
import { S, changed, players, hooks } from '../store.js';
import { badgeImg } from '../icons3d.js';
import { rankList, podiumScreen, mgName, switchLang } from '../screens-game.js';
import { pageBase } from './api.js';
import { onSay } from './voice.js';

// online.js imports this file and this file uses online.js: an import cycle, fine since both only use each other inside functions
import * as ol from './online.js';
const O = () => ol.O || {};

const sigOf = (...a) => JSON.stringify(a);
const heroTitle = () => h('div.hero-title', toyTitle(t('app.title'), getLang() === 'zh-TW' ? '' : 'latin'));
const GLYPH = { sizzle: 'flame', glide: 'glider', trapdoor: 'trapdoor', bumper: 'bumper' };
const KART = new Set(['rally', 'pop']);
export const gameBadge = (id, px) => (KART.has(id) ? badgeImg(id, px, 'ol-rot-badge') : h('span.ol-rot-glyph.' + id, icon(GLYPH[id] || 'star')));

// ---------------------------------------------------------------- sign-in
export function signinScreen() {
  const account = h('input.text-input.ol-in', {
    type: 'text', name: 'username', id: 'ol-account', autocomplete: 'username', autocapitalize: 'off', spellcheck: false, inputMode: 'email',
    enterKeyHint: 'next', placeholder: t('online.signin.accountPh'), required: true,
  });
  const password = h('input.text-input.ol-in', {
    type: 'password', name: 'password', id: 'ol-password', autocomplete: 'current-password', enterKeyHint: 'go', placeholder: t('online.signin.passwordPh'), required: true,
  });
  const msg = h('p.ol-signin-msg', { role: 'alert', 'aria-live': 'assertive' });
  const goLbl = h('span.lbl', t('online.signin.go'));
  const go = h('button.btn.green.block.ol-signin-go', { type: 'submit' }, icon('lock'), h('span.lbl-wrap', goLbl));
  let busy = false;
  const setMsg = (kind, text) => { msg.className = 'ol-signin-msg ' + (kind || ''); msg.replaceChildren(...(text ? [icon(kind === 'ok' ? 'check' : 'info'), h('span', text)] : [])); };
  const form = h('form.ol-signin-form', {
    method: 'post', action: '#', autocomplete: 'on', novalidate: true,
    onsubmit: async (e) => {
      e.preventDefault();
      if (busy) return;
      const a = account.value.trim(), p = password.value;
      if (!a) { setMsg('bad', t('online.signin.needAccount')); account.focus(); return; }
      if (!p) { setMsg('bad', t('online.signin.needPassword')); password.focus(); return; }
      busy = true; go.classList.add('busy'); go.disabled = true; goLbl.textContent = t('online.signin.busy'); setMsg('', '');
      account.blur(); password.blur();
      const r = await ol.submitSignIn(a, p);
      busy = false; go.classList.remove('busy'); go.disabled = false; goLbl.textContent = t('online.signin.go');
      if (r.ok) { setMsg('ok', t('online.signin.ok', { name: r.name })); password.value = ''; return; }
      password.value = '';
      if (r.reason === 'throttled') {
        const min = r.retryAfter ? Math.max(1, Math.ceil(r.retryAfter / 60)) : null;
        setMsg('bad', min ? t('online.signin.throttledMin', { n: min }) : t('online.signin.throttled'));
      } else setMsg('bad', t('online.signin.' + (r.reason === 'bad' ? 'bad' : r.reason === 'missing' ? 'needPassword' : r.reason === 'network' ? 'network' : 'server')));
      (r.reason === 'bad' ? password : account).focus();
    },
  },
  h('label.field', { for: 'ol-account' }, h('span', t('online.signin.account')), account),
  h('label.field', { for: 'ol-password' }, h('span', t('online.signin.password')), password),
  msg, go);
  const watch = h('button.linkbtn.ol-signin-watch', { type: 'button', onclick: () => hooks.enterTvView && hooks.enterTvView() }, icon('tv'), h('span', t('online.signin.watch')));
  const el = h('div.screen.status.ol-signin', garland(),
    h('div.status-in',
      pao('bob'), heroTitle(),
      h('section.giftbox.card.ol-signin-card', h('div.tab.gold', t('online.signin.title')), h('p.ol-signin-lead', t('online.signin.lead')), form,
        h('p.fine.ol-signin-privacy', icon('lock'), h('span', t('online.signin.privacy')))),
      watch));
  return { el, update() { } };
}

// ---------------------------------------------------------------- the rotation strip
function rotationList() {
  const fromState = S.st && Array.isArray(S.st.minigameOrder) && S.st.minigameOrder.length ? S.st.minigameOrder.map((id) => ({ id })) : null;
  const list = fromState || ((O().config && O().config.minigames) || []);
  return list.map((m) => ({ id: m.id, name: m.nameEn || m.nameZh ? mgName(m) : t('online.mg.' + m.id) }));
}
function rotationStrip() {
  const el = h('div.ol-rot');
  let sig = '';
  el.update = () => {
    const list = rotationList();
    const cur = S.st && S.st.minigame ? S.st.minigame.id : null;
    const round = (S.st && S.st.round) || 0, rounds = (S.st && S.st.rounds) || list.length;
    const active = S.phase !== 'lobby' && cur;
    const s = sigOf(list.map((m) => m.id), cur, round, rounds, active, getLang());
    if (s === sig) return;
    sig = s;
    el.hidden = !list.length;
    const idx = active ? Math.max(0, round - 1) : -1;
    el.replaceChildren(
      h('div.ol-rot-head', h('b', t('online.rot.title')), active && h('span.ol-rot-count', t('online.rot.count', { n: round, of: rounds }))),
      h('ol.ol-rot-list', list.map((m, i) => h('li.ol-rot-item' + (i < idx ? '.done' : i === idx ? '.now' : ''), { title: m.name },
        h('span.ol-rot-ic', gameBadge(m.id, 34), i < idx && h('i.ol-rot-tick', icon('check'))), h('span.ol-rot-name', m.name)))));
  };
  return el;
}

// ---------------------------------------------------------------- "Watch the TV view" switch
export function watchSwitch() {
  const input = h('input', { type: 'checkbox', 'aria-label': t('online.watch.title'), onchange: () => { if (input.checked) hooks.enterTvView(); } });
  if (env.isIOS) input.setAttribute('switch', '');
  return h('div.ol-watch', icon('tv'), h('div.ol-watch-main', h('b', t('online.watch.title')), h('span.fine', t('online.watch.text'))), h('label.tgl', input, h('i')));
}

// ---------------------------------------------------------------- online lobby / wait
export function olobbyScreen() {
  const strip = rotationStrip();
  const tab = h('div.tab');
  const lead = h('p.lead');
  const sub = h('p.sub');
  const online = h('span.count');
  const list = h('div');
  let sig = '';
  const el = h('div.screen.lobby.ol-lobby', garland(),
    h('div.scroll',
      h('section.giftbox.card.waitcard.ol-status', tab, pao('bob'), h('div', lead, sub)),
      strip,
      watchSwitch(),
      h('div.sec-head', h('h3', t('online.rank.title')), online),
      list,
      h('div.bar-space')),
    h('div.bottombar', btn({ label: t(S.tmcName ? 'online.lobby.editAvatar' : 'lobby.edit'), icon: 'pencil', kind: 'cream', onclick: () => { S.editing = true; changed(); } })));
  return {
    el,
    update() {
      strip.update();
      const mg = S.st && S.st.minigame;
      const you = S.you || {};
      const running = S.phase !== 'lobby' && !!mg;
      const variant = !running ? 'idle' : (you.playing && !you.late) ? 'soon' : 'late';
      const humans = players().filter((p) => !p.isBot && !p.left && p.connected).length;
      const ranked = players().some((p) => (p.points || 0) > 0 || p.rank > 0);
      const s = sigOf(variant, mg && mg.id, S.st && S.st.phaseEndsIn, humans, players().map((p) => [p.id, p.points, p.rank, p.left, p.name, p.avatarId]), getLang(), S.canEdit);
      if (s === sig) return;
      sig = s;
      el.dataset.variant = variant;
      tab.className = 'tab ' + (variant === 'late' ? 'ice' : variant === 'soon' ? 'green' : 'gold');
      tab.textContent = t('online.status.' + variant + '.tab');
      lead.textContent = t('online.status.' + variant + '.lead');
      const n = S.st && S.st.phaseEndsIn;
      sub.replaceChildren(icon(variant === 'idle' ? 'bot' : 'tv'), variant === 'idle' ? t('online.status.idle.sub')
        : t('online.status.now', { game: mgName(mg) }) + (variant === 'late' && n != null && S.phase === 'playing' ? ' · ' + t('online.status.endsIn', { n }) : ''));
      online.textContent = t('online.count', { n: humans });
      list.replaceChildren(ranked ? rankList() : h('p.fine.ol-rank-empty', t('online.rank.empty')));
      el.querySelector('.bottombar').hidden = !S.canEdit;
    },
  };
}

// ---------------------------------------------------------------- rotation podium
export function opodiumScreen() {
  const scr = podiumScreen(false);
  const title = scr.el.querySelector('h2.title');
  if (title) title.replaceChildren(toyTitle(t('online.podium.title')));
  const next = scr.el.querySelector('p.next');
  scr.update = () => {
    const n = S.st && S.st.phaseEndsIn;
    if (next) next.replaceChildren(icon('hourglass'), n != null ? t('online.podium.next', { n }) : t('online.podium.nextSoon'));
  };
  return scr;
}

// ---------------------------------------------------------------- TV view
/**
 * The TV broadcast view is built in js/tv/ by the TV-view helper. Its entry is `js/tv/tvview.js`:
 *   export function mountTvView(host, { base, config, phone, say, exit }) → { destroy() }
 *   host: the element to fill; base: the page root URL; config: api/online/config; phone: true on a phone ("Back to playing" is ours);
 *   say(m): hand the feed's `say` frames here (voice + caption, deduplicated with the phone socket's); exit(): leave the view (phone).
 * If it cannot load, a fallback screen offers to play on this device instead.
 */
export function tvScreen() {
  const host = h('div.ol-tv-host');
  const phone = !!O().watching;
  const back = phone && h('button.ol-tv-back', { type: 'button', onclick: () => ol.leaveTvView() }, icon('back'), h('span', t('online.tv.back')));
  const el = h('div.screen.ol-tv', host, back);
  let view = null, dead = false;
  import('../tv/tvview.js').then((m) => {
    if (dead) return;
    if (typeof m.mountTvView !== 'function') throw new Error('tvview.js: no mountTvView');
    view = m.mountTvView(host, { base: pageBase().href, config: O().config, phone, say: (x) => onSay(x), exit: () => ol.leaveTvView() });
  }).catch((e) => {
    console.warn('TV view', e);
    if (dead) return;
    el.classList.add('missing');
    host.replaceChildren(h('div.status-in', pao('sad'), h('h2.title', t('online.tv.missingTitle')), h('p.status-msg', t('online.tv.missingText')),
      btn({ label: t(phone ? 'online.tv.back' : 'online.tv.playHere'), icon: phone ? 'back' : 'phone', kind: 'green', onclick: () => ol.leaveTvView() })));
  });
  return { el, update() { }, destroy() { dead = true; if (view && view.destroy) try { view.destroy(); } catch (e) { console.error(e); } } };
}

// ---------------------------------------------------------------- settings rows (openSettings, online mode only)
export function settingsRows(row, toggle, slider) {
  const rows = [];
  if (O().config && O().config.voice) {
    const r = row('volume', t('online.voice.title'), toggle(!prefs.voiceMute, (on) => { hooks.setVoiceMuted(!on); if (on) toast(t('online.voice.on')); }, t('online.voice.title')),
      [slider(hooks.voiceVolume(), (v) => hooks.setVoiceVolume(v), t('online.voice.volume')), h('p.fine', t('online.voice.desc'))]);
    r.classList.add('ol-voice');
    rows.push(r);
  }
  const a = O().auth;
  if (a) {
    rows.push(row('lock', t('online.account.title'), null, [
      h('p.ol-acct', h('span', t('online.account.as')), ' ', h('b.name', a.name), ' ', h('span.ol-acct-id', '(' + a.employeeId + ')')),
      btn({ label: t('online.account.signOut'), icon: 'door', kind: 'cream', small: true, block: false, onclick: () => hooks.signOut() }),
    ]));
  }
  return rows;
}
export { switchLang };
