// Party Elephant phone page: the 3D icons of the kart games, the same Blender renders as the TV (assets-src/ui/icons3d/build_icons.py, art:
// astra, stage 3) as 128 px WebP under img/icons3d/<set>/<id>.webp (export_web.py). Sets: badge (rally, pop), talent (TALENT_IDS), pop
// (Pop item ids), rally (Rally item ids), event. Plain <img> elements: the browser caches and decodes them; nothing loads until a screen
// shows one. The talents are defined here once (ids, TV colours, the disc) for the pick screen and both kart screens.
import { h } from './base.js';

/** KartTalents.Ids (popdrive.js TALENT_IDS has the same order). */
export const TALENT_IDS = ['sugarRush', 'groupHug', 'iceRink', 'towHook', 'sootCloud', 'switcheroo'];
/** The talent colours of the TV (TalentArt.Fills: Tangerine, Pink, Ice, Caramel, slate, Grape). */
export const TALENT_COLOR = ['#FF8A1F', '#FF6FA3', '#38B6FF', '#E08A1E', '#6E6880', '#8A5CF6'];

export const icon3dUrl = (set, id) => new URL(`../img/icons3d/${set}/${id}.webp`, import.meta.url).href;

/** An icon image (decorative: empty alt; the caller names it). */
export function icon3d(set, id, cls = '') {
  return h('img.ic3d' + (cls ? '.' + cls : ''), { src: icon3dUrl(set, id), alt: '', draggable: 'false', decoding: 'async' });
}

/**
 * A minigame's badge (badge set) at a fixed size in CSS px. The size is in the img's width / height attributes AND its inline style,
 * so it holds whatever the stylesheet does (a stale cached app.css, a WebView that drops a rule): a badge must never blow up to the page's width.
 */
export function badgeImg(id, px, cls = '') {
  const el = icon3d('badge', id, cls);
  el.width = px; el.height = px;
  el.style.width = px + 'px'; el.style.height = px + 'px'; el.style.maxWidth = px + 'px'; el.style.flex = 'none';
  return el;
}

/** A talent's disc in its colour with the render of its piece on it (index into TALENT_IDS, or the id). */
export function talentDisc(talent, cls = '') {
  const i = typeof talent === 'number' ? talent : TALENT_IDS.indexOf(talent);
  const id = TALENT_IDS[i] || TALENT_IDS[0];
  return h('span.tal-disc' + (cls ? '.' + cls : ''), { style: { '--tc': TALENT_COLOR[Math.max(0, i)] } }, icon3d('talent', id));
}

/** Jingle Pop's status chips (popscreen.js: guards and effects on the own kart) -> [set, id] of their icon. */
export const CHIP_ICON = {
  shield: ['pop', 'baubleShield'], mirror: ['pop', 'mirrorStar'], holly: ['pop', 'hollyWreath'], orbit: ['pop', 'tripleSnowball'],
  love: ['talent', 'groupHug'], soot: ['talent', 'sootCloud'], magnet: ['pop', 'mistletoeMagnet'], inv: ['event', 'safe'],
};

/** An icon from a 'set/id' key (the banners name theirs so), or null for none. */
export const iconKey = (key, cls = '') => (key ? icon3d(...key.split('/'), cls) : null);

/** Warm the browser cache for a set of icons (the roulette cycles through them, so they should be decoded before it starts). */
export function preload(set, ids) {
  for (const id of ids) { const im = new Image(); im.decoding = 'async'; im.src = icon3dUrl(set, id); }
}
