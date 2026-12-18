// Party Elephant phone page: join / edit identity, "That's me" reclaim, sign-in popup hand-off, status screens.
import { h, t, env, prefs, savePrefs, nameKey, cleanName, getLang, PUBLIC_URL, nameWidth, nameRules, trimToBudget, graphemes } from './base.js';
import { btn, icon, avatarTile, avatars, avatarName, sheet, toast, toyTitle, garland, pao, tag, slotMarker } from './widgets.js';
import { S, send, changed, players, slotOf, avatarTaken, hooks } from './store.js';
import { play } from './fx.js';
import { tmcSigninForm } from './tmcsignin.js';

/** The game's name in the phone's language only (never both side by side). */
const heroTitle = () => h('div.hero-title', toyTitle(t('app.title'), getLang() === 'zh-TW' ? '' : 'latin'));

// ---------------------------------------------------------------- sign-in popup → real browser
export function browserUrl(withHint = true, keyInQuery = false, extra = null) {
  const base = env.dev ? location.origin + location.pathname : PUBLIC_URL;
  const q = new URLSearchParams();
  if (S.room) q.set('room', S.room);
  if (env.dev && env.qs.has('devws')) q.set('devws', '1');
  if (withHint && S.registered && S.playerId != null) q.set('me', String(S.playerId));
  // The private key lets the browser simply be this player (no "That's me"). Copied links carry it in the fragment
  // (never sent to a server); the Android intent:// link has to use a query parameter, because its own fragment is
  // the #Intent;…;end block. Either way the page consumes it on load and strips it from the address bar.
  if (withHint && keyInQuery) q.set('k', prefs.playerKey);
  if (extra) for (const [k, v] of Object.entries(extra)) q.set(k, v);
  return base + '?' + q.toString() + (withHint && !keyInQuery ? '#k=' + prefs.playerKey : '');
}
/** Android: opens the default browser from the sign-in popup; falls back to the same https address. */
export function intentUrl() {
  const url = browserUrl(true, true);
  return 'intent://' + url.replace(/^https?:\/\//, '') + '#Intent;scheme=' + (url.startsWith('https') ? 'https' : 'http') +
    ';action=android.intent.action.VIEW;category=android.intent.category.BROWSABLE;S.browser_fallback_url=' + encodeURIComponent(url) + ';end';
}
async function copyText(text) {
  try { await navigator.clipboard.writeText(text); return true; } catch { /* popup browsers often block it */ }
  try {
    const ta = h('textarea', { value: text, style: { position: 'fixed', opacity: '0' } });
    document.body.append(ta); ta.select();
    const ok = document.execCommand('copy'); ta.remove();
    return ok;
  } catch { return false; }
}
/** Explains how to move from the Wi-Fi sign-in popup to the phone's real browser, per OS. */
export function openBrowserSheet() {
  const url = browserUrl(false);
  const shown = url.replace(/^https?:\/\//, '');
  const os = env.isIOS ? 'ios' : env.isAndroid ? 'android' : 'other';
  const steps = [1, 2, 3].map((n) => h('li', h('b.stepno', String(n)), h('span', t(`portal.${os}.step${n}`))));
  const intent = env.isAndroid ? intentUrl() : null;
  const s = sheet([
    h('p.sheet-text', t('portal.why')),
    h('ul.why', env.reasons.includes('motion') && h('li', icon('phone'), t('portal.why.motion')), env.reasons.includes('camera') && h('li', icon('camera'), t('portal.why.camera')),
      env.reasons.includes('storage') && h('li', icon('lock'), t('portal.why.storage'))),
    h('ol.steps', steps),
    h('div.ticket.url', h('span.ticket-l', t('portal.address')), h('b.sel', shown), S.room && h('span.ticket-room', t('common.room'), ' ', h('b', S.room))),
    intent && h('a.btn.green.block', { href: intent, onclick: () => setTimeout(handoff, 400) }, icon('share'), h('span.lbl-wrap', h('span.lbl', t('portal.openNow')))),
    btn({ label: t('portal.copy'), icon: 'share', kind: 'cream', small: !!intent, onclick: async () => { toast((await copyText(browserUrl())) ? t('portal.copied') : t('portal.copyFailed')); } }),
    h('p.fine', t('portal.altHint')),
    btn({ label: t('portal.copyLight'), icon: 'share', kind: 'cream', small: true, onclick: async () => { toast((await copyText(browserUrl(true, false, { models: 'light' }))) ? t('portal.copied') : t('portal.copyFailed')); } }),
    btn({ label: t('portal.copy2d'), icon: 'share', kind: 'cream', small: true, onclick: async () => { toast((await copyText(browserUrl(true, false, { no3d: '' }))) ? t('portal.copied') : t('portal.copyFailed')); } }),
    btn({ label: t('portal.switching'), kind: intent ? 'cream' : 'green', small: !!intent, onclick: () => { s.close(); handoff(); } }),
    h('p.fine', t('portal.keep')),
  ], { title: t('portal.title'), tab: 'ice' });
}
function handoff() {
  S.handoff = true;
  if (S.conn) S.conn.close(); // the browser page can only claim this player once this popup has let go
  changed();
}
export function portalCard() {
  return h('div.card.notice', icon('info'), h('div', h('b', t('portal.cardTitle')), h('p', t('portal.cardText'))),
    btn({ label: t('portal.cardBtn'), kind: 'ice', small: true, block: false, onclick: openBrowserSheet }));
}

// ---------------------------------------------------------------- "That's me"
function claimCandidates() {
  return players().filter((p) => !p.connected && !p.isBot && !p.kicked && p.id !== S.playerId);
}
function claimSheet(p, hinted) {
  const s = sheet([
    h('div.claim-who', avatarTile(p.avatarId, 96), h('b.name', p.name)),
    h('p.sheet-text', t(hinted ? 'claim.textHint' : 'claim.text')),
    h('div.row2',
      btn({ label: t('claim.no'), kind: 'cream', onclick: () => { S.claimDismissed = true; s.close(); } }),
      btn({ label: t('claim.yes'), kind: 'green', icon: 'check', onclick: () => { S.claiming = p.id; send({ t: 'claim', playerId: p.id }); s.close(); } })),
  ], { title: t('claim.title'), tab: 'gold' });
  return s;
}

// ---------------------------------------------------------------- join / edit
/** Online with TMC sign-in: the real name (read-only, shortened only visually) and "Not you? Sign out" instead of the name box. */
function signedInNameCard(realName) {
  return h('section.giftbox.card.ol-name', h('h2.tab.red', t('join.name')),
    h('div.ol-name-row', h('span.ol-name-lock', { 'aria-hidden': 'true' }, icon('lock')), h('b.name.ol-realname', { title: realName, dir: 'auto' }, realName)),
    h('button.linkbtn.ol-notyou', { type: 'button', onclick: () => hooks.signOut && hooks.signOut() }, t('online.join.notYou')));
}
export function joinScreen() {
  const editing = S.registered;
  // TMC: the name is the person's AD name, set by the laptop (laptop TMC mode) or the online service (online sign-in); no name box
  const tmc = !!S.tmc || !!(S.online && S.tmcName);
  let name = tmc ? (S.you && S.you.name) || S.tmcName || '' : editing ? (S.you && S.you.name) || '' : (S.you && S.you.name) || prefs.name || '';
  let avatarId = editing ? S.you.avatarId : (S.you && S.you.avatarId) || prefs.avatarId || null;
  let sex = 'all', style = 'all', sentName = null, joining = false, hintShown = false, lastSig = '';

  // Name length is a display-width budget (PLAN §3, same table as the server's NameRules.Width), not a character
  // count: typing past it is undone at the end of the input. While an IME composes (Chinese, Japanese, Korean) the
  // text is left alone and checked when the composition ends, so a syllable is never cut in the middle.
  let composing = false, lastWidth = nameWidth(name);
  const input = h('input.name-input', {
    type: 'text', maxLength: 64, value: name, placeholder: t('join.namePh'), autocomplete: 'nickname', autocapitalize: 'words',
    spellcheck: false, enterKeyHint: 'done', 'aria-label': t('join.name'),
    oninput: (e) => { if (!composing && !e.isComposing) enforceBudget(); name = input.value; S.nameError = null; refreshName(); refreshBar(); },
    oncompositionstart: () => { composing = true; },
    oncompositionend: () => { composing = false; enforceBudget(); name = input.value; refreshName(); refreshBar(); },
    onkeydown: (e) => { if (e.key === 'Enter' && !e.isComposing) input.blur(); },
    onblur: () => { if (editing) commitName(); },
  });
  function enforceBudget() {
    const w = nameWidth(input.value);
    // only an edit that made the name wider is undone (a remembered over-long name can still be shortened)
    if (w > nameRules.budget + 1e-9 && w > lastWidth) {
      const pos = input.selectionStart;
      input.value = trimToBudget(input.value);
      if (pos != null) { const p = Math.min(pos, input.value.length); input.setSelectionRange(p, p); }
      fullFlash();
    }
    lastWidth = nameWidth(input.value);
  }
  let flashTimer = 0;
  function fullFlash() {
    play('error', 0.4);
    meter.classList.remove('bump'); void meter.offsetWidth; meter.classList.add('bump');
    clearTimeout(flashTimer); flashTimer = setTimeout(() => meter.classList.remove('bump'), 600);
  }
  const meterFill = h('i.room-fill');
  const meterText = h('span.room-text');
  const meter = h('div.room-meter', { 'aria-live': 'polite' }, h('span.room-bar', meterFill), meterText);
  function refreshMeter() {
    const c = cleanName(name);
    const w = nameWidth(c), b = nameRules.budget, u = nameRules.units;
    meter.hidden = !c;
    meterFill.style.width = Math.min(100, (w / b) * 100).toFixed(1) + '%';
    meter.classList.toggle('full', w > b - u.narrow + 1e-9);
    meter.classList.toggle('over', w > b + 1e-9);
    const left = Math.max(0, b - w);
    // count in the script being typed: Chinese characters when the name has one, letters otherwise
    const wideName = graphemes(c).some((el) => nameWidth(el) >= u.wide);
    const n = Math.floor((left + 1e-9) / (wideName ? u.wide : u.normal));
    meterText.textContent = w > b + 1e-9 ? t('join.roomOver') : n <= 0 ? t('join.roomNone')
      : t(wideName ? (n === 1 ? 'join.roomChar' : 'join.roomChars') : (n === 1 ? 'join.roomLetter' : 'join.roomLetters'), { n });
  }
  const nameMsg = h('div.field-msg');
  const grid = h('div.av-grid');
  const chip = (group, value, label, cls = '') => h('button.chip' + (cls ? '.' + cls : ''), {
    type: 'button', 'data-g': group, 'data-v': value,
    onclick: () => { if (group === 'sex') sex = value; else style = value; play('tap', 0.5); refreshChips(); renderGrid(true); },
  }, label);
  const chips = h('div.chips',
    h('div.chip-row', chip('sex', 'all', t('join.all')), chip('sex', 'f', t('join.female')), chip('sex', 'm', t('join.male'))),
    h('div.chip-row', chip('style', 'all', t('join.all')), chip('style', 'cute', t('join.cute'), 'cute'), chip('style', 'cool', t('join.cool'), 'cool'), chip('style', 'evil', t('join.evil'), 'evil')));
  const preview = h('div.bar-who');
  const go = btn({ label: t(editing ? 'join.done' : 'join.go'), kind: 'green', icon: 'check', sound: 'ready', onclick: submit });
  const claimBox = h('div.claim-box');
  const el = h('div.screen.join' + (tmc ? '.ol-join' : ''),
    h('div.scroll',
      !editing && h('div.hero' + (tmc ? '.ol-hero' : ''), garland(), pao('bob'), heroTitle()),
      editing && h('h2.title', t(tmc ? 'online.lobby.editAvatar' : 'join.editTitle')),
      claimBox,
      tmc ? (S.online ? signedInNameCard(name) : h('section.giftbox.card', h('div.tab.red', t('join.name')), h('div.tmc-name', icon('lock'), h('b.name', name), h('span.tmc-name-note', t('tmc.realName')))))
        : h('section.giftbox.card', h('div.tab.red', t('join.name')), h('div.name-row', input), meter, nameMsg),
      h('section.giftbox.card.avcard', h('div.tab.green', t('join.avatar')), chips, grid),
      h('div.bar-space')),
    h('div.bottombar', preview, go));

  function nameState() {
    if (tmc) return S.you && S.you.name ? 'ok' : 'idle';
    const c = cleanName(name);
    if (!c) return 'idle';
    if (tmc) return 'ok';
    if (S.nameError === 'taken' && nameKey(sentName) === nameKey(c)) return 'taken';
    if (S.nameError === 'invalid' && sentName === c) return 'invalid';
    if (nameWidth(c) > nameRules.budget + 1e-9 || (S.nameError === 'tooLong' && sentName === c)) return 'tooLong';
    const k = nameKey(c);
    return ((S.st && S.st.players) || []).some((p) => p.id !== S.playerId && p.name && nameKey(p.name) === k) ? 'taken' : 'ok';
  }
  function refreshName() {
    const st = nameState();
    input.classList.toggle('bad', st === 'taken' || st === 'invalid' || st === 'tooLong');
    refreshMeter();
    input.classList.toggle('good', st === 'ok');
    nameMsg.className = 'field-msg ' + st;
    const k = nameKey(cleanName(name));
    const ghost = st === 'taken' && !editing ? claimCandidates().find((p) => nameKey(p.name) === k) : null;
    nameMsg.replaceChildren(...(st === 'taken' ? [icon('close'), h('span', t('join.nameTaken')), ghost && h('button.linkbtn', { type: 'button', onclick: () => claimSheet(ghost, false) }, t('claim.yes'))] : st === 'ok' ? [icon('check'), t('join.nameOk')]
      : st === 'invalid' ? [t('join.nameInvalid')] : st === 'tooLong' ? [icon('close'), h('span', t('join.nameTooLong'))] : [t('join.nameHelp')]).filter(Boolean));
  }
  function refreshChips() {
    chips.querySelectorAll('.chip').forEach((c) => c.classList.toggle('on', (c.dataset.g === 'sex' ? sex : style) === c.dataset.v));
  }
  const ownerOf = (id) => ((S.st && S.st.players) || []).find((p) => p.avatarId === id && p.id !== S.playerId);
  function renderGrid(force) {
    const taken = new Set(S.taken || []);
    const mine = S.you && S.you.avatarId;
    const sig = [sex, style, avatarId, mine, getLang(), [...taken].join(','), ((S.st && S.st.players) || []).map((p) => p.avatarId + ':' + p.name).join('|')].join('#');
    if (!force && sig === lastSig) return;
    lastSig = sig;
    const list = avatars().filter((a) => (sex === 'all' || a.sex === sex) && (style === 'all' || a.style === style));
    grid.replaceChildren(...list.map((a) => {
      const isTaken = avatarTaken(a.id);
      const botHeld = !isTaken && a.id !== mine && !!(ownerOf(a.id) || {}).isBot; // free to pick: the bot moves over
      const owner = isTaken ? ownerOf(a.id) : null;
      const cell = h('button.av-cell.' + a.style + (a.id === avatarId ? '.sel' : '') + (isTaken ? '.taken' : ''), {
        type: 'button', 'aria-pressed': a.id === avatarId ? 'true' : 'false', 'aria-label': (getLang() === 'zh-TW' ? a.nameZh : a.nameEn),
        onclick: () => {
          if (isTaken) { play('error', 0.6); toast(t('join.avatarTakenBy', { name: owner ? owner.name : '?' })); return; }
          avatarId = a.id; S.avatarError = false;
          play('tap', 0.7);
          if (editing && S.you.avatarId !== a.id) send({ t: 'setAvatar', avatarId: a.id });
          renderGrid(true); refreshBar();
        },
      }, avatarTile(a.id, 0), h('span.av-name' + (isTaken && owner ? '.name' : ''), isTaken ? (owner ? owner.name : t('join.taken')) : (getLang() === 'zh-TW' ? a.nameZh : a.nameEn)),
        a.id === avatarId && h('i.av-check', icon('check')), isTaken && h('i.av-lock', icon('lock')), botHeld && a.id !== avatarId && h('i.av-bot', { title: t('join.botHas') }, icon('bot')));
      return cell;
    }));
    if (!list.length) grid.append(h('p.none', t('join.noAvatars')));
  }
  function refreshBar() {
    const ok = nameState() === 'ok' && !!avatarId && !avatarTaken(avatarId) || (editing && nameState() === 'ok' && !!avatarId);
    go.setDisabled(!ok || joining);
    if (tmc) name = (S.you && S.you.name) || name;
    preview.replaceChildren(avatarTile(avatarId, 52), h('div.bar-name', h('b.name', cleanName(name) || t('join.namePh')), h('span', avatarId ? avatarName(avatarId) : t('join.pickAvatar'))));
  }
  function commitName() {
    if (tmc) return;
    const c = cleanName(name);
    if (!c || nameState() !== 'ok' || (S.you && S.you.name === c)) return;
    sentName = c;
    send({ t: 'setName', name: c });
  }
  function submit() {
    if (editing) { if (!tmc) commitName(); S.editing = false; changed(); return; }
    const c = tmc ? (S.you && S.you.name) || '' : cleanName(name);
    if (!c || !avatarId) return;
    joining = true; sentName = c; S.nameError = null; S.avatarError = false;
    savePrefs({ name: c, avatarId });
    if (!tmc && (!S.you || S.you.name !== c)) send({ t: 'setName', name: c }); // TMC: the service sets the directory name
    send({ t: 'setAvatar', avatarId });
    refreshBar();
    setTimeout(() => { if (joining) { joining = false; refreshBar(); } }, 2500);
  }
  function refreshClaim() {
    if (editing || tmc) { claimBox.replaceChildren(); return; }
    const cands = claimCandidates();
    const sig = cands.map((p) => p.id + p.name + p.avatarId).join(',') + getLang();
    if (claimBox.dataset.sig !== sig) {
      claimBox.dataset.sig = sig;
      const openList = () => {
        const s = sheet([h('p.sheet-text', t('claim.listText')),
          h('div.claim-list', cands.map((p) => h('button.claim-chip', { type: 'button', onclick: () => { s.close(); claimSheet(p, false); } }, avatarTile(p.avatarId, 44), h('span.name', p.name))))],
        { title: t('claim.listTitle'), tab: 'gold' });
      };
      claimBox.replaceChildren(...(cands.length ? [h('button.claim-link', { type: 'button', onclick: () => { play('tap', 0.6); openList(); } }, icon('swap'), h('span', t('claim.listTitle')), h('b', t('claim.listGo')))] : []));
    }
    // A hint from the popup's link (?me=ID) or the remembered name + avatar: offer it straight away, once.
    if (!hintShown && !S.claimDismissed && cands.length) {
      const me = parseInt(env.qs.get('me') || '', 10);
      const hit = cands.find((p) => p.id === me) || cands.find((p) => prefs.name && nameKey(p.name) === nameKey(prefs.name) && p.avatarId === prefs.avatarId);
      if (hit) { hintShown = true; claimSheet(hit, true); }
    }
  }
  refreshChips();
  return {
    el,
    update() {
      if (S.nameError || S.avatarError) joining = false;
      if (S.avatarError && !editing) { toast(t('join.avatarTaken')); S.avatarError = false; if (avatarTaken(avatarId)) avatarId = null; }
      if (editing && S.you && document.activeElement !== input && !S.nameError && cleanName(name) !== S.you.name && sentName === S.you.name) { name = S.you.name; input.value = name; }
      if (editing && S.you) avatarId = S.you.avatarId || avatarId;
      if (!editing && avatarId && avatarTaken(avatarId)) avatarId = null;
      refreshName(); renderGrid(false); refreshBar(); refreshClaim();
    },
  };
}

// ---------------------------------------------------------------- status screens
function statusScreen(cls, parts) {
  return { el: h('div.screen.status.' + cls, garland(), h('div.status-in', parts)), update() { } };
}
export function roomScreen() {
  let code = '';
  const input = h('input.code-input', {
    type: 'text', maxLength: 6, autocapitalize: 'characters', autocomplete: 'off', spellcheck: false, placeholder: 'ABC234', 'aria-label': t('room.label'),
    oninput: () => { code = input.value.toUpperCase().replace(/[^A-Z0-9]/g, '').slice(0, 6); input.value = code; go.setDisabled(code.length < 3); },
    onkeydown: (e) => { if (e.key === 'Enter' && code.length >= 3) enter(); },
  });
  const enter = () => { const q = new URLSearchParams(location.search); q.set('room', code); location.search = q.toString(); };
  const go = btn({ label: t('room.go'), kind: 'green', onclick: enter, disabled: true });
  return statusScreen('room', [pao('bob'), heroTitle(),
    h('section.giftbox.card', h('div.tab.gold', t('room.label')), h('p', t('room.text')), input, go)]);
}
export function connectScreen() {
  const msg = h('p.status-msg');
  const sub = h('p.status-sub');
  const retry = btn({ label: t('conn.retry'), kind: 'cream', small: true, block: false, onclick: () => S.conn && S.conn.reconnect() });
  const scr = statusScreen('connect', [pao('bob'), heroTitle(), h('div.dots', h('i'), h('i'), h('i')), msg, sub, retry]);
  scr.update = () => {
    const off = S.link === 'offline';
    const r = S.linkDetail.reason;
    msg.textContent = off ? t('conn.offline.' + (['noHost', 'badRoom', 'full', 'hostLeft', 'busy', 'serviceDown', 'refused'].includes(r) ? r : 'network')) : t('conn.connecting');
    sub.textContent = S.room ? t('common.room') + ' ' + S.room : '';
    retry.hidden = !off || r === 'badRoom';
    scr.el.classList.toggle('off', off);
  };
  return scr;
}
/** TMC mode (docs/TMC_LAPTOP_MODE.md): this party's laptop wants a TMC sign-in before joining. The laptop checks the account through the
 *  online service and answers with its own token, which every later hello carries (prefs.tmcAuth). */
export function tmcScreen() {
  const form = tmcSigninForm({ h, t, btn, icon }, {
    error: S.tmcExpired ? 'expired' : null,
    submit: (account, password) => new Promise((resolve) => {
      if (S.tmcPending) S.tmcPending({ ok: false, error: 'busy' });
      S.tmcPending = resolve;
      if (!send({ t: 'tmcSignin', account, password })) { S.tmcPending = null; resolve({ ok: false, error: 'unreachable' }); }
    }),
    onSignedIn: (r) => {
      savePrefs({ tmcAuth: r.token });
      S.tmcExpired = false;
      play('ready');
      toast(t('tmc.signedIn', { name: r.name || '' }), 'good');
      send(helloAgainMessage());
    },
  });
  const scr = statusScreen('tmc', [pao('bob'), heroTitle(),
    h('section.giftbox.card.tmc-card', h('div.tab.gold', t('tmc.title')), h('p.tmc-text', t('tmc.text')), form.el),
    S.room && h('p.status-sub', t('common.room') + ' ' + S.room)]);
  return scr;
}
/** The hello the page sends (app.js builds it; set at boot) — resent once the laptop's token is saved. */
let helloBuilder = null;
export function setHelloBuilder(fn) { helloBuilder = fn; }
function helloAgainMessage() { return helloBuilder ? helloBuilder() : { t: 'hello', playerKey: prefs.playerKey, auth: prefs.tmcAuth }; }
export function handoffScreen() {
  return statusScreen('handoff', [pao('bob'), h('h2.title', t('portal.handoffTitle')), h('p.status-msg', t('portal.handoffText')),
    h('div.ticket.url', h('b.sel', browserUrl(false).replace(/^https?:\/\//, ''))),
    btn({ label: t('portal.stay'), kind: 'cream', onclick: () => { S.handoff = false; S.conn && S.conn.reconnect(); changed(); } })]);
}
export function byeScreen() {
  const why = S.bye || (S.you && S.you.kicked ? 'kicked' : 'quit');
  const over = S.phase === 'finished';
  const again = () => { S.bye = null; S.welcomed = false; if (S.conn) S.conn.reconnect(); changed(); };
  const parts = [pao(why === 'kicked' || why === 'full' ? 'sad' : 'bob'), h('h2.title', t('bye.' + why + '.title')), h('p.status-msg', t('bye.' + why + '.text'))];
  if (S.you && S.you.name && why === 'quit') parts.push(h('div.bye-who', avatarTile(S.you.avatarId, 64), tag(h('b.name', S.you.name)), h('span.pts', t('common.points', { n: S.you.points || 0 }))));
  if (why === 'quit' && !over) parts.push(btn({ label: t('bye.rejoin'), kind: 'green', onclick: again }));
  if (why === 'replaced') parts.push(btn({ label: t('bye.useHere'), kind: 'green', onclick: again }));
  if (why === 'full') parts.push(btn({ label: t('conn.retry'), kind: 'cream', onclick: again }));
  return statusScreen('bye.' + why, parts);
}
export { slotMarker, slotOf };
if (globalThis.__peBoot && globalThis.__peBoot.mod) globalThis.__peBoot.mod('screens-join.js'); // boot status line (index.html)
