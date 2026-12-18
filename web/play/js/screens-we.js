// Party Elephant phone page: white elephant — your turn, jump-in countdown, gallery, steal picker, photo capture.
import { h, t, getLang, clamp } from './base.js';
import { btn, icon, avatarTile, slotMarker, slotInfo, sheet, toast, toyTitle, garland, pao } from './widgets.js';
import { S, send, changed, playerById, isMe, setBusy, slotOf } from './store.js';
import { play, vibrate, flash, confetti } from './fx.js';
import { photoThumb, openViewer, openCapture, closeCapture, isCapturing } from './photos.js';
import { priceTag, priceReceipt } from './price.js';

const nameOf = (id) => { const p = playerById(id); return p ? p.name : '?'; };
// avatar tile ringed in the player's slot colour, with the slot marker on larger tiles (same seat as on the TV)
const avOf = (id, size = 40) => {
  const p = playerById(id);
  const tile = avatarTile(p ? p.avatarId : null, size);
  if (!p) return tile;
  const n = slotOf(id);
  return h('span.slot-av', { style: { '--c': slotInfo(n).color } }, tile, size >= 40 && slotMarker(n, size >= 56 ? 24 : 20));
};
const who = (id, size = 40) => h('span.who', avOf(id, size), h('b.name', nameOf(id)));

function takePhoto(textKey) {
  return openCapture({ text: t(textKey || 'photo.prompt'), onBusy: (b) => setBusy(b) });
}
/** Why the current player cannot steal this gift (null = can). */
function lockReason(w, g) {
  if (g.bonus) return 'bonus';
  if (isMe(g.ownerId)) return 'own';
  if (g.giftId === w.forbiddenGiftId) return 'back';
  if (g.locked) return 'limit';
  if (!(w.stealable || []).includes(g.giftId)) return 'limit';
  return null;
}
function stealDots(w, g) {
  const limit = clamp(w.stealLimit || 0, 0, 6);
  const used = w.stealLimitScope === 'perOwner' ? ((w.timesRobbed || {})[g.ownerId] || 0) : g.stealCount;
  if (!limit) return null;
  return h('span.dots-steal', { title: t('we.steals', { n: used, of: limit }) }, Array.from({ length: limit }, (_, i) => h('i' + (i < used ? '.on' : ''))));
}
function confirmSteal(w, g) {
  const s = sheet([
    h('div.steal-preview', photoThumb(g), h('span.gift-no', '#' + g.number)),
    h('p.sheet-text', t('we.stealAsk', { name: nameOf(g.ownerId) })),
    h('div.row2', btn({ label: t('common.cancel'), kind: 'cream', onclick: () => s.close() }),
      btn({ label: t('we.steal'), icon: 'steal', kind: 'grape', sound: 'steal', onclick: () => { send({ t: 'we', act: 'steal', giftId: g.giftId }); S.wePick = false; s.close(); changed(); } })),
  ], { title: t('we.stealTitle'), tab: 'grape' });
}

/** 2-column gift gallery. pick = the current player is choosing a gift to steal. */
export function giftGrid(w, pick) {
  const myTurn = isMe(w.currentPlayerId) && w.turn === 'choosing';
  const gifts = (w.gifts || []).slice().sort((a, b) => a.number - b.number);
  if (!gifts.length) return h('div.empty-gifts', icon('gift'), h('p', t('we.noGifts')));
  return h('div.gifts' + (pick ? '.pick' : ''), gifts.map((g) => {
    const reason = myTurn ? lockReason(w, g) : (g.locked ? 'limit' : null);
    const can = myTurn && !reason;
    const mine = isMe(g.ownerId);
    return h('button.gift' + (mine ? '.mine' : '') + (pick && reason ? '.locked' : '') + (can && pick ? '.can' : ''), {
      type: 'button',
      onclick: () => {
        play('tap', 0.6);
        if (pick && can) { confirmSteal(w, g); return; }
        if (pick && reason) { toast(t('we.lock.' + reason)); play('error', 0.5); return; }
        openViewer(g, (close) => [who(g.ownerId, 36), can
          ? btn({ label: t('we.steal'), icon: 'steal', kind: 'grape', small: true, block: false, onclick: () => { close(); confirmSteal(w, g); } })
          : reason && myTurn ? h('span.lockline', icon('lock'), t('we.lock.' + reason)) : stealDots(w, g)], priceReceipt(g));
      },
    },
      h('div.photo-wrap', photoThumb(g), priceTag(g)), h('span.gift-no', '#' + g.number),
      mine && h('span.gift-mine', t('we.yours')),
      g.bonus && h('span.gift-bonus', icon('star'), t('we.bonusBadge')),
      pick && reason && !g.bonus ? h('span.gift-lock', icon('lock'), h('em', t('we.lockShort.' + reason)))
        : g.locked && !g.bonus && w.turn !== 'done' && h('span.gift-locked', { title: t('we.lock.limit') }, icon('lock')),
      h('span.gift-foot', avOf(g.ownerId, 30), h('b.name', nameOf(g.ownerId)), g.bonus ? null : stealDots(w, g)));
  }));
}

export function weScreen() {
  const status = h('section.we-status');
  const order = h('div.we-order');
  const galleryHead = h('div.sec-head');
  const gallery = h('div');
  const moment = h('div.stolen', { hidden: true });
  const el = h('div.screen.we', h('div.scroll', status, order, galleryHead, gallery, h('div.bar-space')), moment);
  let sSig = '', gSig = '', oSig = '', ring = null, ringNum = null, lastTurnKey = '', autoShot = '';

  function jumpCard(w) {
    const eligible = (w.jumpEligible || []).includes(S.playerId);
    const next = w.nextInLineId;
    const res = S.jumpResult;
    ring = h('div.ring', { html: '<svg viewBox="0 0 120 120"><circle class="ring-bg" cx="60" cy="60" r="52"/><circle class="ring-fg" cx="60" cy="60" r="52" pathLength="100"/></svg>' });
    ringNum = h('b.ring-num');
    ring.append(ringNum);
    const head = h('div.jump-head', ring, h('div', h('span.small', t('we.nextUp')), who(next, 44), isMe(next) && h('em.you', t('we.youNext'))));
    let action;
    if (res && !res.ok) action = h('p.jump-res.bad', icon('close'), t('we.jump.' + (res.reason || 'taken')));
    else if (res && res.ok) action = h('p.jump-res.good', icon('check'), t('we.jump.ok'));
    else if (eligible) {
      action = btn({
        label: t('we.jump'), sub: t('we.jumpSub'), icon: 'hand', kind: 'gold', cls: 'jump', quiet: true,
        onclick: () => { send({ t: 'we', act: 'jump' }); play('your_turn'); vibrate('tap'); S.jumpResult = { pending: true }; changed(); },
      });
      if (res && res.pending) action.setDisabled(true);
    } else action = h('p.jump-res', t(isMe(next) ? 'we.jumpWaitYou' : 'we.jumpWait'));
    return ['jump' + (eligible ? '.eligible' : ''), t('we.jumpTitle'), 'gold', [head, action]];
  }
  function bonusCard(w) {
    const winner = w.bonusWinnerId;
    if (w.bonusMode === 'lowest') {
      if (winner == null) return ['bonus', t('we.bonusTitle'), 'gold', [h('p.lead', t('we.bonusWaiting'))]];
      const prices = w.bonusPrices || {};
      const rows = Object.entries(prices)
        .map(([id, p]) => [Number(id), p])
        .sort((a, b) => (a[1] < 0 ? Infinity : a[1]) - (b[1] < 0 ? Infinity : b[1]))
        .map(([id, p]) => h('div.bonus-odds-row' + (id === winner ? '.won' : '') + (isMe(id) ? '.me' : ''),
          avOf(id, 28), h('b.name', nameOf(id)),
          h('em', p < 0 ? t('we.bonusNoPrice') : 'NT$' + Math.round(p).toLocaleString())));
      return ['bonus', t('we.bonusTitle'), 'gold', [
        h('div.turn-who', who(winner, 56), h('span', t(isMe(winner) ? 'we.bonusYou' : 'we.bonusWinner', { name: nameOf(winner) }))),
        h('p.small', t('we.bonusLowest')),
        h('div.bonus-odds', rows),
        w.bonusRemaining > 0 && h('p.small', t('we.bonusLeft', { n: w.bonusRemaining })),
      ]];
    }
    const weights = w.bonusWeights || {};
    const total = Object.values(weights).reduce((a, b) => a + b, 0) || 1;
    const rows = Object.entries(weights)
      .map(([id, wt]) => [Number(id), wt / total])
      .sort((a, b) => b[1] - a[1])
      .map(([id, p]) => h('div.bonus-odds-row' + (id === winner ? '.won' : '') + (isMe(id) ? '.me' : ''),
        avOf(id, 28), h('b.name', nameOf(id)),
        h('span.bonus-bar', h('i', { style: { width: Math.max(3, Math.round(p * 100)) + '%' } })),
        h('em', Math.round(p * 100) + '%')));
    return ['bonus', t('we.bonusTitle'), 'gold', [
      h('div.turn-who', who(winner, 56), h('span', t(isMe(winner) ? 'we.bonusYou' : 'we.bonusWinner', { name: nameOf(winner) }))),
      h('p.small', t('we.bonusOdds')),
      h('div.bonus-odds', rows),
      w.bonusRemaining > 0 && h('p.small', t('we.bonusLeft', { n: w.bonusRemaining })),
    ]];
  }
  function buildStatus(w) {
    const cur = w.currentPlayerId;
    const mine = isMe(cur);
    const myGift = (w.gifts || []).find((g) => !g.bonus && isMe(g.ownerId));
    const myBonus = (w.gifts || []).find((g) => g.bonus && isMe(g.ownerId));
    let cls = '', title = '', tab = 'red', parts = [];
    if (w.turn === 'bonusDraw') [cls, title, tab, parts] = bonusCard(w);
    else if (w.turn === 'jumpWindow') [cls, title, tab, parts] = jumpCard(w);
    else if (w.turn === 'choosing' && mine && S.wePick) {
      cls = 'pick'; title = t('we.pickTitle'); tab = 'grape';
      parts = [h('p.lead', t('we.pickText')), btn({ label: t('common.back'), icon: 'back', kind: 'cream', small: true, onclick: () => { S.wePick = false; changed(); } })];
    } else if (w.turn === 'choosing' && mine) {
      cls = 'mine'; title = t('we.yourTurn'); tab = 'gold';
      const canSteal = (w.stealable || []).length > 0;
      parts = [
        w.jumpedBy != null && isMe(w.jumpedBy) && h('p.small', t('we.youJumped')),
        h('div.choice',
          btn({ label: t('we.unwrap'), sub: t('we.unwrapSub', { n: w.wrapped }), icon: 'giftOpen', kind: 'red', cls: 'tall', disabled: !w.canUnwrap, onclick: () => send({ t: 'we', act: 'unwrap' }) }),
          btn({ label: t('we.steal'), sub: t(canSteal ? 'we.stealSub' : 'we.stealNone'), icon: 'steal', kind: 'grape', cls: 'tall', disabled: !canSteal, onclick: () => { S.wePick = true; changed(); } }))];
    } else if (w.turn === 'choosing') {
      cls = 'other'; title = t('we.turnOf'); tab = 'ice';
      parts = [h('div.turn-who', who(cur, 56), h('span', t('we.choosing'))),
        w.jumpedBy != null && h('p.small', t('we.jumpedIn', { name: nameOf(w.jumpedBy), over: nameOf(w.jumpedOver) }))];
    } else if (w.turn === 'awaitingPhoto' && w.bonusPending) {
      cls = mine ? 'mine shot bonus' : 'other shot bonus'; title = t(mine ? 'we.bonusPhotoMine' : 'we.bonusPhotoOther'); tab = 'gold';
      parts = [mine ? h('p.lead', t('we.bonusPhotoMineText')) : h('div.turn-who', who(cur, 56), h('span', t('we.bonusUnwrapping'))),
        btn({ label: t(mine ? 'photo.take' : 'photo.takeFor', { name: nameOf(cur) }), icon: 'camera', kind: mine ? 'red' : 'cream', small: !mine, onclick: () => takePhoto(mine ? 'photo.prompt' : 'photo.promptFor') })];
    } else if (w.turn === 'awaitingPhoto') {
      cls = mine ? 'mine shot' : 'other shot'; title = t(mine ? 'we.photoMine' : 'we.photoOther'); tab = mine ? 'gold' : 'ice';
      parts = [mine ? h('p.lead', t('we.photoMineText')) : h('div.turn-who', who(cur, 56), h('span', t('we.unwrapping'))),
        btn({ label: t(mine ? 'photo.take' : 'photo.takeFor', { name: nameOf(cur) }), icon: 'camera', kind: mine ? 'red' : 'cream', small: !mine, onclick: () => takePhoto(mine ? 'photo.prompt' : 'photo.promptFor') })];
    } else {
      cls = 'done'; title = t('we.doneTitle'); tab = 'green';
      parts = [pao('bob'), h('p.lead', myGift ? t('we.doneYours', { n: myGift.number }) : t('we.doneText')),
        myBonus && h('p.lead.bonus-done', icon('star'), t('we.bonusYours'))];
    }
    const out = [h('div.giftbox.card.we-card.' + (cls || 'x').replace(/ /g, '.'), h('div.tab.' + tab, title), parts)];
    if (w.retakeGiftId) {
      const g = (w.gifts || []).find((x) => x.giftId === w.retakeGiftId);
      out.push(h('div.card.notice', icon('camera'), h('div', h('b', t('we.retake', { n: g ? g.number : '?' })), h('p', t('we.retakeText'))),
        btn({ label: t('photo.take'), kind: 'ice', small: true, block: false, onclick: () => takePhoto('photo.promptRetake') })));
    }
    if (w.turn !== 'done' && myGift && !mine) out.push(h('p.mygift', icon('gift'), t('we.youHold', { n: myGift.number })));
    if (w.turn !== 'done' && myBonus) out.push(h('p.mygift.bonus-hold', icon('star'), t('we.bonusHold', { n: myBonus.number })));
    if (w.turn !== 'done' && w.turn !== 'bonusDraw' && (w.bonusRemaining || 0) > 0)
      out.push(h('p.mygift.bonus-left', icon('star'), t('we.bonusLeft', { n: w.bonusRemaining })));
    return out;
  }

  return {
    el,
    update() {
      const w = S.we;
      if (!w) { status.replaceChildren(h('div.giftbox.card', pao('bob'), h('p.lead', t('we.starting')))); return; }
      const mine = isMe(w.currentPlayerId);
      // a new turn clears the jump result and steal-pick mode
      const turnKey = w.turn + ':' + w.currentPlayerId + ':' + (w.log || []).length + ':' + w.nextInLineId;
      if (turnKey !== lastTurnKey) {
        S.jumpResult = null;
        if (!(mine && w.turn === 'choosing')) S.wePick = false;
        lastTurnKey = turnKey;
      }
      const s = JSON.stringify([w.turn, w.currentPlayerId, w.nextInLineId, w.jumpEligible, w.jumpedBy, w.canUnwrap, (w.stealable || []).length, w.wrapped, w.retakeGiftId,
        w.bonusWinnerId, w.bonusPending, w.bonusRemaining, w.bonusWeights, w.bonusMode, w.bonusPrices,
        S.wePick, S.jumpResult, getLang(), (w.gifts || []).filter((g) => isMe(g.ownerId)).map((g) => g.number)]);
      if (s !== sSig) {
        sSig = s;
        ring = null;
        status.replaceChildren(...buildStatus(w));
        el.classList.toggle('picking', !!S.wePick);
      }
      if (ring && w.turn === 'jumpWindow') {
        const total = Math.max(1, w.jumpInSeconds || 5), left = clamp(w.jumpSecondsLeft ?? total, 0, total);
        ring.style.setProperty('--p', String(left / total));
        const n = String(Math.ceil(left));
        if (ringNum.textContent !== n) { ringNum.textContent = n; if ((w.jumpEligible || []).includes(S.playerId) && !S.jumpResult) play('tap', 0.5); }
      }
      // the current player just chose "unwrap": open the camera for them right away
      const shotKey = w.turn === 'awaitingPhoto' && mine ? 'shot:' + (w.log || []).length : '';
      if (shotKey && shotKey !== autoShot && !isCapturing()) takePhoto('photo.prompt');
      autoShot = shotKey || autoShot;
      if (w.turn !== 'awaitingPhoto' && !w.retakeGiftId && isCapturing()) closeCapture();

      const o = JSON.stringify([w.order, w.queue, w.currentPlayerId, w.turn]);
      if (o !== oSig) {
        oSig = o;
        const waiting = new Set(w.queue || []);
        order.replaceChildren(h('span.small', t('we.order')), h('div.order-strip', (w.order || []).map((id) => h('span.ord' + (id === w.currentPlayerId ? '.cur' : '') + (!waiting.has(id) && id !== w.currentPlayerId ? '.done' : '') + (isMe(id) ? '.me' : ''),
          avOf(id, 34), !waiting.has(id) && id !== w.currentPlayerId && h('i', icon('check'))))));
        const cur = order.querySelector('.cur'), strip = order.querySelector('.order-strip');
        if (cur && strip) strip.scrollLeft = Math.max(0, cur.offsetLeft - strip.clientWidth / 2 + cur.offsetWidth / 2);
      }
      const g = JSON.stringify([(w.gifts || []).map((x) => [x.giftId, x.ownerId, x.stealCount, x.locked, x.bonus, x.photoVersion, x.priceStatus, x.priceHidden, x.price && [x.price.totalLow, x.price.totalHigh, x.price.unpriced, (x.price.items || []).length]]), w.stealable, w.forbiddenGiftId, S.wePick, mine, w.turn, w.timesRobbed, w.stealLimit, getLang()]);
      if (g !== gSig) {
        gSig = g;
        galleryHead.replaceChildren(h('h3', t('we.gallery')), h('span.count', t('we.galleryCount', { n: (w.gifts || []).length, wrapped: w.wrapped })));
        gallery.replaceChildren(giftGrid(w, !!S.wePick && mine && w.turn === 'choosing'));
      }
      // "stolen from you" moment
      const m = S.stolenMoment;
      if (m && !m.shown) {
        m.shown = true;
        moment.hidden = false;
        moment.replaceChildren(h('div.stolen-card', icon('steal'), h('b.stolen-title', toyTitle(t('we.stolenTitle'))),
          h('div.turn-who', who(m.by, 64)), h('p', t('we.stolenText', { name: nameOf(m.by), n: m.number })), h('p.small', t('we.stolenNext')),
          btn({ label: t('common.ok'), kind: 'gold', onclick: () => { moment.hidden = true; S.stolenMoment = null; } })));
        setTimeout(() => { if (S.stolenMoment === m) { moment.hidden = true; S.stolenMoment = null; } }, 7000);
      }
    },
    destroy() { closeCapture(); },
  };
}
export { garland, confetti, flash };
