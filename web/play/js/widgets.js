// Party Elephant phone page: icons, candy buttons, avatar tiles, slot markers, sheets, toasts.
import { h, t, env, prefs, getLang } from './base.js';
import { tagOfSlot } from './store.js';
import { isGlyph, isEmoji, clusters } from './maptags.js';

const INK = '#3A2348';
const S = `stroke="${INK}" stroke-width="4" stroke-linejoin="round" stroke-linecap="round"`;
const svg = (body, vb = '0 0 64 64') => `<svg viewBox="${vb}" aria-hidden="true">${body}</svg>`;

// Filled, rounded, two-tone icons with an ink outline (DESIGN §5). 64-unit grid.
export const ICONS = {
  gear: svg(`<path ${S} fill="#FFC93C" d="M32 6l5 6 8-2 2 8 8 3-3 8 5 6-6 5 1 8-8 1-4 7-7-4-7 4-4-7-8-1 1-8-6-5 5-6-3-8 8-3 2-8 8 2z"/><circle ${S} fill="#FFF6E5" cx="32" cy="33" r="9"/>`),
  check: svg(`<path fill="none" stroke="${INK}" stroke-width="16" stroke-linecap="round" stroke-linejoin="round" d="M14 34l12 12 24-26"/><path fill="none" stroke="#fff" stroke-width="8" stroke-linecap="round" stroke-linejoin="round" d="M14 34l12 12 24-26"/>`),
  hourglass: svg(`<path ${S} fill="#EAF4FF" d="M16 8h32v8c0 8-10 12-10 16s10 8 10 16v8H16v-8c0-8 10-12 10-16S16 24 16 16z"/><path fill="#FFC93C" d="M24 50c0-5 8-7 8-12 0 5 8 7 8 12v2H24z"/><path ${S} fill="#E08A1E" d="M12 6h40v6H12zM12 52h40v6H12z"/>`),
  wifi: svg(`<path fill="none" ${S} stroke-width="7" d="M8 26c14-13 34-13 48 0M17 36c9-8 21-8 30 0"/><circle ${S} fill="#27B36A" cx="32" cy="48" r="6"/>`),
  cloud: svg(`<path ${S} fill="#EAF4FF" d="M18 50a12 12 0 01-2-24 16 16 0 0131-4 13 13 0 013 28z"/><path fill="none" ${S} d="M26 40l6-7 6 7M32 33v12"/>`),
  offline: svg(`<path fill="none" ${S} stroke-width="7" d="M8 26c14-13 34-13 48 0M17 36c9-8 21-8 30 0"/><circle ${S} fill="#FF8A1F" cx="32" cy="48" r="6"/><path fill="none" stroke="${INK}" stroke-width="11" stroke-linecap="round" d="M12 54L52 10"/><path fill="none" stroke="#F2364B" stroke-width="5" stroke-linecap="round" d="M12 54L52 10"/>`),
  lock: svg(`<path fill="none" ${S} stroke-width="7" d="M20 30V20a12 12 0 0124 0v10"/><rect ${S} fill="#FFC93C" x="12" y="28" width="40" height="30" rx="8"/><circle fill="${INK}" cx="32" cy="41" r="4"/><path stroke="${INK}" stroke-width="4" stroke-linecap="round" d="M32 42v7"/>`),
  gift: svg(`<rect ${S} fill="#F2364B" x="10" y="26" width="44" height="32" rx="6"/><rect ${S} fill="#FF6F7F" x="6" y="18" width="52" height="12" rx="5"/><path ${S} fill="#FFC93C" d="M27 18h10v40H27z"/><path ${S} fill="#FFC93C" d="M32 18c-6-12-20-10-16-3 2 4 10 3 16 3zm0 0c6-12 20-10 16-3-2 4-10 3-16 3z"/>`),
  giftOpen: svg(`<rect ${S} fill="#27B36A" x="10" y="32" width="44" height="26" rx="6"/><path ${S} fill="#FFC93C" d="M27 32h10v26H27z"/><path ${S} fill="#5FD694" d="M6 22l50-12 3 10-50 12z"/><path fill="#FFC93C" ${S} stroke-width="3" d="M46 28l3 6 6 1-5 4 2 6-6-3-5 4 1-7-5-4 6-1z"/>`),
  steal: svg(`<path ${S} fill="#8A5CF6" d="M18 34V16a4 4 0 018 0v-4a4 4 0 018 0v2a4 4 0 018 0v6a4 4 0 018 0v20c0 12-8 20-18 20S12 52 8 42l-2-6c-1-4 4-7 7-3z"/><path fill="none" stroke="${INK}" stroke-width="3" stroke-linecap="round" d="M26 16v14M34 14v16M42 20v12"/>`),
  camera: svg(`<path ${S} fill="#38B6FF" d="M8 20h10l5-8h18l5 8h10a4 4 0 014 4v26a4 4 0 01-4 4H8a4 4 0 01-4-4V24a4 4 0 014-4z"/><circle ${S} fill="#FFF6E5" cx="32" cy="36" r="11"/><circle fill="${INK}" cx="32" cy="36" r="5"/>`),
  volume: svg(`<path ${S} fill="#FF6FA3" d="M8 24h10l14-12v40L18 40H8z"/><path fill="none" ${S} stroke-width="5" d="M40 24c4 4 4 12 0 16M47 16c9 8 9 24 0 32"/>`),
  mute: svg(`<path ${S} fill="#C9D3E6" d="M8 24h10l14-12v40L18 40H8z"/><path fill="none" stroke="${INK}" stroke-width="6" stroke-linecap="round" d="M42 24l14 16M56 24L42 40"/>`),
  music: svg(`<path ${S} fill="#38B6FF" d="M24 10l28-6v36a8 8 0 11-6-8V16l-16 4v28a8 8 0 11-6-8z"/>`),
  vibrate: svg(`<rect ${S} fill="#FFF6E5" x="20" y="8" width="24" height="48" rx="6"/><rect fill="#38B6FF" x="25" y="15" width="14" height="28" rx="2"/><path fill="none" ${S} stroke-width="5" d="M10 22v20M54 22v20M3 27v10M61 27v10"/>`),
  lang: svg(`<rect ${S} fill="#38B6FF" x="4" y="8" width="34" height="34" rx="8"/><rect ${S} fill="#FFC93C" x="26" y="22" width="34" height="34" rx="8"/><path fill="none" stroke="#fff" stroke-width="4" stroke-linecap="round" d="M12 18h18M21 14v4M14 34c8-3 12-8 13-16M16 24c3 5 7 8 12 10"/><path fill="none" stroke="${INK}" stroke-width="4.5" stroke-linecap="round" stroke-linejoin="round" d="M35 50l8-20 8 20M38 44h10"/>`),
  close: svg(`<path fill="none" stroke="${INK}" stroke-width="9" stroke-linecap="round" d="M16 16l32 32M48 16L16 48"/>`),
  back: svg(`<path fill="none" stroke="${INK}" stroke-width="9" stroke-linecap="round" stroke-linejoin="round" d="M38 12L18 32l20 20"/>`),
  star: svg(`<path ${S} fill="#FFC93C" d="M32 5l8 17 19 3-14 13 4 19-17-9-17 9 4-19L5 25l19-3z"/>`),
  crown: svg(`<path ${S} fill="#FFC93C" d="M8 48L4 20l16 12 12-20 12 20 16-12-4 28z"/><path ${S} fill="#E08A1E" d="M8 48h48v8H8z"/>`),
  tv: svg(`<rect ${S} fill="#4B3F8F" x="4" y="10" width="56" height="38" rx="8"/><rect fill="#8FD0FF" x="11" y="17" width="42" height="24" rx="4"/><path ${S} fill="#FFC93C" d="M20 54h24v5H20z"/>`),
  phone: svg(`<rect ${S} fill="#FFF6E5" x="17" y="4" width="30" height="56" rx="7"/><rect fill="#38B6FF" x="22" y="11" width="20" height="36" rx="3"/><circle fill="${INK}" cx="32" cy="53" r="3"/>`),
  stick: svg(`<circle ${S} fill="#FFF6E5" cx="32" cy="34" r="25"/><circle ${S} fill="#F2364B" cx="39" cy="28" r="11"/><path fill="none" stroke="${INK}" stroke-opacity=".3" stroke-width="3" stroke-linecap="round" d="M20 34h-6M50 34h-4M32 14v-4M32 56v-4"/>`),
  door: svg(`<path ${S} fill="#C9D3E6" d="M12 6h28v52H12z"/><circle fill="${INK}" cx="33" cy="33" r="3"/><path fill="none" stroke="${INK}" stroke-width="7" stroke-linecap="round" stroke-linejoin="round" d="M46 32h14M54 24l8 8-8 8"/>`),
  zoom: svg(`<circle ${S} fill="#EAF4FF" cx="27" cy="27" r="18"/><path stroke="${INK}" stroke-width="9" stroke-linecap="round" d="M41 41l16 16"/><path stroke="${INK}" stroke-width="5" stroke-linecap="round" d="M19 27h16M27 19v16"/>`),
  bolt: svg(`<path ${S} fill="#FFC93C" d="M38 4L12 36h16l-4 24 28-34H36z"/>`),
  gfx: svg(`<rect ${S} fill="#8FD0FF" x="5" y="10" width="54" height="44" rx="8"/><circle ${S} fill="#FFC93C" cx="44" cy="23" r="6"/><path ${S} fill="#27B36A" d="M8 50l14-20 10 13 7-8 17 15z"/><path fill="#fff" d="M18 36l4-6 4 5z"/>`),
  bot: svg(`<path stroke="${INK}" stroke-width="4" stroke-linecap="round" d="M32 6v10"/><circle ${S} fill="#F2364B" cx="32" cy="6" r="4"/><rect ${S} fill="#EAF4FF" x="10" y="16" width="44" height="36" rx="10"/><circle fill="${INK}" cx="23" cy="32" r="5"/><circle fill="${INK}" cx="41" cy="32" r="5"/><path fill="none" stroke="${INK}" stroke-width="4" stroke-linecap="round" d="M24 43h16"/><path ${S} fill="#C9D3E6" d="M4 28h6v12H4zM54 28h6v12h-6z"/>`),
  pencil: svg(`<path ${S} fill="#FFC93C" d="M44 6l14 14-34 34-18 4 4-18z"/><path ${S} fill="#FF6FA3" d="M44 6l14 14-7 7-14-14z"/><path fill="${INK}" d="M6 58l3-10 7 7z"/>`),
  heart: svg(`<path ${S} fill="#F2364B" d="M32 56C8 40 4 26 10 16c5-8 16-8 22 2 6-10 17-10 22-2 6 10 2 24-22 40z"/><path fill="none" stroke="#fff" stroke-opacity=".6" stroke-width="4" stroke-linecap="round" d="M15 22c2-4 5-5 8-4"/>`),
  heartEmpty: svg(`<path ${S} fill="#E4DCEB" d="M32 56C8 40 4 26 10 16c5-8 16-8 22 2 6-10 17-10 22-2 6 10 2 24-22 40z"/>`),
  bell: svg(`<path ${S} fill="#FFC93C" d="M32 8c-11 0-18 8-18 20v10l-6 10h48l-6-10V28c0-12-7-20-18-20z"/><circle ${S} fill="#E08A1E" cx="32" cy="53" r="6"/>`),
  hand: svg(`<path ${S} fill="#FFC93C" d="M22 30V12a4 4 0 018 0v-2a4 4 0 018 0v4a4 4 0 018 0v6a4 4 0 018 0v18c0 12-8 20-18 20s-16-6-20-16l-4-10c-1-4 4-7 7-3z"/>`),
  share: svg(`<rect ${S} fill="#EAF4FF" x="12" y="24" width="40" height="34" rx="7"/><path fill="none" stroke="${INK}" stroke-width="7" stroke-linecap="round" stroke-linejoin="round" d="M32 40V6M21 16L32 5l11 11"/>`),
  flame: svg(`<path ${S} fill="#FF8A1F" d="M32 4c4 12 18 16 18 34a18 18 0 01-36 0c0-8 4-12 8-18 2 6 4 8 6 8 2-8-2-14 4-24z"/><path fill="#FFC93C" d="M32 34c4 6 8 8 8 14a8 8 0 01-16 0c0-6 5-8 8-14z"/>`),
  info: svg(`<circle ${S} fill="#38B6FF" cx="32" cy="32" r="26"/><circle fill="#fff" cx="32" cy="19" r="4.5"/><path stroke="#fff" stroke-width="8" stroke-linecap="round" d="M32 30v17"/>`),
  glider: svg(`<path ${S} fill="#fff" d="M4 30L60 6 44 56 30 38z"/><path ${S} fill="#38B6FF" d="M30 38L60 6 28 50z"/><path fill="none" stroke="${INK}" stroke-width="3" stroke-linecap="round" stroke-dasharray="1 7" d="M6 48c6 4 10 6 16 8"/>`),
  trapdoor: svg(`<circle ${S} fill="#FFC93C" cx="32" cy="32" r="26"/><path ${S} fill="#F2364B" d="M32 32L52 15a26 26 0 016 17z"/><circle ${S} fill="#27B36A" cx="32" cy="32" r="9"/>`),
  bumper: svg(`<circle ${S} fill="#38B6FF" cx="21" cy="38" r="16"/><circle ${S} fill="#F2364B" cx="45" cy="38" r="14"/><path fill="#FFC93C" ${S} stroke-width="3" d="M34 4l3 8 8 1-6 6 2 8-7-4-7 4 2-8-6-6 8-1z"/>`),
  puff: svg(`<path ${S} fill="#fff" d="M14 50a12 12 0 01-1-24 14 14 0 0126-6 12 12 0 0116 12 9 9 0 01-3 18z"/><path fill="none" stroke="${INK}" stroke-opacity=".3" stroke-width="3" stroke-linecap="round" d="M22 40c4 2 8 2 12 0M38 32c3 1 6 1 8-1"/>`, '0 0 64 60'),
  swap: svg(`<path fill="none" stroke="${INK}" stroke-width="7" stroke-linecap="round" stroke-linejoin="round" d="M10 22h40M40 10l12 12-12 12M54 44H14M24 32L12 44l12 12"/>`),
  book: svg(`<path ${S} fill="#38B6FF" d="M6 12c10-4 18-2 26 4 8-6 16-8 26-4v38c-10-4-18-2-26 4-8-6-16-8-26-4z"/><path stroke="${INK}" stroke-width="4" stroke-linecap="round" d="M32 16v38"/><path stroke="#fff" stroke-width="3" stroke-linecap="round" opacity=".8" d="M13 22c5-1 9 0 13 2M13 31c5-1 9 0 13 2M38 24c4-2 8-3 13-2M38 33c4-2 8-3 13-2"/>`),
};
// Jingle Rally's race items (rallyitems.js ITEM_ICON; star, bell, gift and swap above serve too)
Object.assign(ICONS, {
  snowball: svg(`<circle ${S} fill="#FFFFFF" cx="32" cy="33" r="23"/><path fill="#CFE3F4" d="M12 42a23 23 0 0040 0c-9 6-31 6-40 0z"/><circle fill="#fff" cx="24" cy="24" r="5"/>`),
  snowball3: svg(`<circle ${S} fill="#FFFFFF" cx="20" cy="42" r="14"/><circle ${S} fill="#FFFFFF" cx="44" cy="42" r="14"/><circle ${S} fill="#FFFFFF" cx="32" cy="20" r="14"/><path fill="#CFE3F4" d="M9 48a14 14 0 0022 0c-6 3-16 3-22 0zM33 48a14 14 0 0022 0c-6 3-16 3-22 0zM21 26a14 14 0 0022 0c-6 3-16 3-22 0z"/>`),
  curling: svg(`<path ${S} fill="#8E8AA3" d="M6 42c0-9 12-14 26-14s26 5 26 14c0 7-12 12-26 12S6 49 6 42z"/><path fill="#5B5470" d="M8 44c4 4 14 6 24 6s20-2 24-6v4c-4 4-14 6-24 6S12 52 8 48z"/><ellipse ${S} fill="#F2364B" cx="32" cy="36" rx="15" ry="6"/><path fill="none" stroke="${INK}" stroke-width="9" stroke-linecap="round" stroke-linejoin="round" d="M30 35V20h18"/><path fill="none" stroke="#FFC93C" stroke-width="4" stroke-linecap="round" stroke-linejoin="round" d="M30 35V20h18"/>`),
  robin: svg(`<path ${S} fill="#6B4A3A" d="M8 46l6-6c-2-14 8-26 22-26 7 0 12 4 14 10l9 3-9 3c0 13-10 21-22 21-6 0-11-2-14-5z"/><path ${S} fill="#E8622C" d="M50 33c-1 11-9 18-19 18-6 0-9-4-9-9 0-8 10-11 18-11 4 0 7 0 10 2z"/><circle fill="${INK}" cx="41" cy="24" r="3.5"/><path ${S} stroke-width="3" fill="#F2B33D" d="M50 25l10 3-10 4z"/>`),
  owl: svg(`<path ${S} fill="#FFFFFF" d="M12 16l9 7c3-2 7-3 11-3s8 1 11 3l9-7 1 20c0 14-9 23-21 23S11 50 11 36z"/><circle ${S} fill="#FFC93C" cx="24" cy="33" r="7"/><circle ${S} fill="#FFC93C" cx="40" cy="33" r="7"/><circle fill="${INK}" cx="24" cy="33" r="3.2"/><circle fill="${INK}" cx="40" cy="33" r="3.2"/><path ${S} stroke-width="3" fill="#FF8A1F" d="M28 41h8l-4 6z"/><path fill="none" stroke="#8E8AA3" stroke-width="3" stroke-linecap="round" d="M21 50l3-2M30 53l3-2M39 50l3-2"/>`),
  cane: svg(`<path fill="none" stroke="${INK}" stroke-width="17" stroke-linecap="round" d="M22 58V24a11 11 0 0122 0v5"/><path fill="none" stroke="#fff" stroke-width="10" stroke-linecap="round" d="M22 58V24a11 11 0 0122 0v5"/><path fill="none" stroke="#F2364B" stroke-width="10" stroke-dasharray="6 6" d="M22 58V24a11 11 0 0122 0v5"/>`),
  cocoa: svg(`<path fill="none" stroke="#fff" stroke-width="4" stroke-linecap="round" d="M22 16c-4-4 4-6 0-11M33 16c-4-4 4-6 0-11"/><path ${S} fill="#FFF6E5" d="M10 22h36v22a12 12 0 01-12 12H22a12 12 0 01-12-12z"/><path fill="none" ${S} stroke-width="5" d="M46 28h4a8 8 0 010 16h-4"/><path fill="#7A4B2B" d="M13 25h30v6H13z"/><path fill="#F2364B" d="M14 38h28v5H14z"/>`),
  eggnog: svg(`<path ${S} fill="#F7E6B0" d="M4 48c0-6 10-9 18-9 5-4 15-4 21 0 9 0 17 3 17 8 0 6-13 10-28 10S4 54 4 48z"/><path ${S} fill="#FFF6E5" d="M21 6h22l-3 25a8 8 0 01-16 0z"/><path fill="#F7E6B0" d="M23 16h18l-2 15a7 7 0 01-14 0z"/><path ${S} stroke-width="3" fill="none" d="M32 39v-1"/>`),
  jack: svg(`<rect ${S} fill="#2F6FD8" x="10" y="36" width="38" height="22" rx="3"/><path fill="#FFC93C" d="M10 36h38v5H10z"/><path fill="none" ${S} stroke-width="4" d="M29 36c-7-2 7-4 0-7s7-4 0-6"/><circle ${S} fill="#F6D2B0" cx="29" cy="16" r="8"/><path ${S} stroke-width="3" fill="#F2364B" d="M22 10l7-9 7 9z"/><circle fill="#F2364B" cx="29" cy="18" r="2.5"/><path fill="none" ${S} stroke-width="5" d="M48 46h9v-7"/>`),
  pudding: svg(`<path ${S} fill="#6A3A22" d="M7 40c0-14 11-24 25-24s25 10 25 24c0 10-11 17-25 17S7 50 7 40z"/><path ${S} fill="#FFF1C9" d="M9 32c4-10 12-16 23-16s19 6 23 16c-3 3-5 0-7 3s-3 7-6 4-3-5-6-3-4 7-8 4-3-6-7-4-6 2-12-4z"/><path ${S} stroke-width="3" fill="#27B36A" d="M32 16c-6-7-15-3-15-3 4 7 11 7 15 3zm0 0c6-7 15-3 15-3-4 7-11 7-15 3z"/><circle ${S} stroke-width="2.5" fill="#F2364B" cx="32" cy="15" r="4"/><circle fill="#2A140C" cx="22" cy="46" r="2.5"/><circle fill="#2A140C" cx="38" cy="49" r="2.5"/><circle fill="#2A140C" cx="45" cy="43" r="2.5"/>`),
  snowflake: svg(`<g fill="none" stroke="${INK}" stroke-width="9" stroke-linecap="round"><path d="M32 5v54M8.6 18.5l46.8 27M8.6 45.5l46.8-27"/></g><g fill="none" stroke="#fff" stroke-width="4.5" stroke-linecap="round" stroke-linejoin="round"><path d="M32 5v54M8.6 18.5l46.8 27M8.6 45.5l46.8-27M25 9l7 7 7-7M25 55l7-7 7 7"/></g>`),
  mistletoe: svg(`<path fill="none" stroke="${INK}" stroke-width="3" d="M32 4v14"/><path ${S} fill="#1F9A5A" d="M32 30C21 31 9 24 7 13c11-2 21 5 25 17z"/><path ${S} fill="#5FD694" d="M32 30c11 1 23-6 25-17-11-2-21 5-25 17z"/><path ${S} fill="#F2364B" d="M24 20l8 6 8-6v8l-8-2-8 2z"/><circle ${S} stroke-width="3" fill="#fff" cx="26" cy="38" r="6"/><circle ${S} stroke-width="3" fill="#fff" cx="38" cy="38" r="6"/><circle ${S} stroke-width="3" fill="#fff" cx="32" cy="48" r="6"/>`),
  bauble: svg(`<circle ${S} fill="#38B6FF" cx="32" cy="38" r="21"/><rect ${S} fill="#FFC93C" x="25" y="11" width="14" height="9" rx="2"/><path fill="none" ${S} stroke-width="3" d="M32 11a5 5 0 010-7"/><path fill="none" stroke="#fff" stroke-width="4" stroke-linecap="round" opacity=".85" d="M13 40c7 5 31 5 38 0"/><circle fill="#fff" opacity=".85" cx="24" cy="30" r="4.5"/>`),
});
export const icon = (name, cls = '') => h('span.ic' + (cls ? '.' + cls : ''), { html: ICONS[name] || '' });

// ---------------------------------------------------------------- player slots (DESIGN §6)
const HUES = [
  ['#F2364B', '#FF9AA5', '#A3182B'], ['#38B6FF', '#A5DDFF', '#1378B8'], ['#FFC93C', '#FFE59A', '#B38600'],
  ['#27B36A', '#8FE0B4', '#12754A'], ['#8A5CF6', '#C6B0FB', '#5330B0'], ['#FF8A1F', '#FFC48A', '#B85A00'],
  ['#FF6FA3', '#FFB9D2', '#C2356E'], ['#14C8B8', '#8BE6DC', '#0B7F78'], ['#3D6BFF', '#A3B8FF', '#1F3BB3'],
  ['#9BD53A', '#CDEB98', '#5E8F12'], ['#E24BD6', '#F2A8EC', '#9A2191'], ['#B5733C', '#DDB892', '#6E4322'],
];
const SHAPES = {
  circle: '<circle cx="32" cy="32" r="26"/>',
  triangle: '<path d="M32 6l27 48H5z"/>',
  square: '<rect x="8" y="8" width="48" height="48" rx="8"/>',
  diamond: '<path d="M32 4l28 28-28 28L4 32z"/>',
  star: '<path d="M32 3l9 18 20 3-15 14 4 20-18-10-18 10 4-20L3 24l20-3z"/>',
  heart: '<path d="M32 58C6 41 2 26 8 15c5-9 18-9 24 2 6-11 19-11 24-2 6 11 2 26-24 43z"/>',
};
const SHAPE_ORDER = ['circle', 'triangle', 'square', 'diamond', 'star', 'heart'];
/** slot: 1..36 → {n, color, light, deep, tone, shape, textOn} */
export function slotInfo(n) {
  n = ((Math.max(1, n | 0) - 1) % 36) + 1;
  const hue = (n - 1) % 12, tone = Math.floor((n - 1) / 12);
  const whiteText = tone === 2 || (tone === 0 && (hue === 0 || hue === 4 || hue === 8));
  return {
    n, hue, tone, color: HUES[hue][tone], vivid: HUES[hue][0], light: HUES[hue][1], deep: HUES[hue][2],
    shape: SHAPE_ORDER[((n - 1) + 2 * tone) % 6], textOn: whiteText ? '#FFFFFF' : INK,
  };
}
/** Where the tag sits in each shape (viewBox 64): font size for a single glyph (Chinese character, kana, emoji) / two letters / one letter or digit, the centre
 *  line, the widest the text may be. The TV's BadgeText (game/src/Ui/PlayerTags.cs) uses the same proportions. */
const TAG_LAYOUT = {
  circle: { cjk: 31, two: 25, one: 29, cy: 32, w: 43 },
  triangle: { cjk: 25, two: 19.5, one: 23.5, cy: 40, w: 31 },
  square: { cjk: 30, two: 25, one: 29, cy: 32, w: 42 },
  diamond: { cjk: 26, two: 22, one: 25, cy: 32, w: 34 },
  star: { cjk: 26, two: 21, one: 24, cy: 34.5, w: 36 },
  heart: { cjk: 27, two: 22, one: 25.5, cy: 30, w: 38 },
};
const glyphW = (ch) => (isGlyph(ch) ? 1 : /[WM]/.test(ch) ? 0.92 : /[IJ1]/.test(ch) ? 0.42 : 0.66);
const EMOJI_FONTS = "'Apple Color Emoji','Segoe UI Emoji','Noto Color Emoji',sans-serif";
const esc = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]);
/** The dark, desaturated slot colour of the lost part of a dial (as the TV's MgBadge.LostColor). */
function lostColor(hex) {
  const v = parseInt(hex.slice(1), 16), r = (v >> 16) / 255, g = ((v >> 8) & 255) / 255, b = (v & 255) / 255;
  const l = 0.2126 * r + 0.7152 * g + 0.0722 * b;
  const ch = (c) => Math.round((l + (c - l) * 0.35) * 0.55 * 255).toString(16).padStart(2, '0');
  return '#' + ch(r) + ch(g) + ch(b);
}
let dialId = 0;
/** A badge that doubles as a life meter (TV: MgBadge.DrawDial): the slot colour covers `lives` (0..1) of the shape as a clock wedge
 *  from 12 o'clock, clockwise; the rest is the dark lost colour; the ink outline goes over both. */
function dialShape(s, lives) {
  const f = Math.max(0, Math.min(1, lives)), shape = SHAPES[s.shape], id = 'dl' + (++dialId);
  let wedge = '';
  if (f >= 0.999) wedge = `<g fill="${s.color}">${shape}</g>`;
  else if (f > 0.001) {
    const a = -Math.PI / 2 + Math.PI * 2 * f, x = (32 + 72 * Math.cos(a)).toFixed(2), y = (32 + 72 * Math.sin(a)).toFixed(2);
    wedge = `<clipPath id="${id}">${shape}</clipPath><path clip-path="url(#${id})" fill="${s.color}" d="M32 32L32 -40A72 72 0 ${f > 0.5 ? 1 : 0} 1 ${x} ${y}Z"/>`;
  }
  return `<g fill="${lostColor(s.color)}">${shape}</g>${wedge}<g fill="none" stroke="${INK}" stroke-width="5" stroke-linejoin="round">${shape}</g>`;
}
/** Marker: shape in the slot colour carrying the player's tag (store.js tagOfSlot: one glyph such as a Chinese character or an emoji, or two characters, the same as on the
 *  TV; the slot number when there is no game). `tag` overrides it. Too small for its tag, the badge grows (up to a quarter) instead. */
export function slotMarker(n, size = 28, tag = null, lives = null) {
  const s = slotInfo(n);
  const text = String(tag ?? tagOfSlot(s.n) ?? s.n);
  const L = TAG_LAYOUT[s.shape];
  const parts = clusters(text);
  const glyph = parts.length === 1 && isGlyph(text);
  const emoji = glyph && isEmoji(text);           // drawn in its own colours, a little smaller so it stays inside the shape
  let fs = glyph ? (emoji ? L.cjk * 0.9 : L.cjk) : parts.length > 1 ? L.two : L.one;
  const grow = Math.min(1.25, Math.max(1, (8.5 * 64) / (fs * size)));     // the tag stays 8.5 css px or more
  const est = parts.reduce((a, ch) => a + glyphW(ch), 0) * fs;
  const squeeze = !emoji && est > L.w ? ` textLength="${L.w}" lengthAdjust="spacingAndGlyphs"` : '';
  const white = s.textOn !== INK;
  const pattern = s.tone === 1
    ? `<g fill="#fff" opacity=".8"><circle cx="20" cy="22" r="3"/><circle cx="44" cy="22" r="3"/><circle cx="20" cy="44" r="3"/><circle cx="44" cy="44" r="3"/></g>` : '';
  const el = h('span.slot', { style: { width: size + 'px', height: size + 'px' }, title: text });
  el.innerHTML = `<svg viewBox="0 0 64 64"><g${grow > 1 ? ` transform="translate(32 32) scale(${grow.toFixed(3)}) translate(-32 -32)"` : ''}>` +
    (lives == null ? `<g fill="${s.color}" stroke="${INK}" stroke-width="5" stroke-linejoin="round">${SHAPES[s.shape]}</g>` : dialShape(s, lives)) + pattern +
    (emoji
      ? `<text x="32" y="${(L.cy + fs * 0.36).toFixed(1)}" text-anchor="middle" font-family="${EMOJI_FONTS}" font-size="${fs}">${esc(text)}</text></g></svg>`
      : `<text x="32" y="${(L.cy + fs * 0.36).toFixed(1)}" text-anchor="middle" font-family="Fredoka,sans-serif" font-weight="700" font-size="${fs}"${squeeze}` +
    ` fill="${s.textOn}" stroke="${white ? INK : s.color}" stroke-width="${(fs * (white ? 0.24 : 0.2)).toFixed(1)}" stroke-linejoin="round" paint-order="stroke">${esc(text)}</text></g></svg>`);
  return el;
}
/** The marker as an image for a canvas (kart tags over the 3D view, the 2D fallback), cached per slot and tag; `lives` (0..1) makes it a dial. */
const markerImages = new Map();
export function slotMarkerImage(n, lives = null) {
  const key = n + '|' + (tagOfSlot(n) ?? '') + '|' + (lives == null ? '' : Math.round(lives * 1000));
  let im = markerImages.get(key);
  if (im) return im;
  const svg = slotMarker(n, 64, null, lives).querySelector('svg');
  svg.setAttribute('xmlns', 'http://www.w3.org/2000/svg'); svg.setAttribute('width', '64'); svg.setAttribute('height', '64');
  im = new Image();
  im.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg.outerHTML.replace(/font-family="Fredoka,sans-serif"/g, 'font-family="sans-serif"'));
  markerImages.set(key, im);
  return im;
}

/** A floating name label for a canvas (labelStyle 'name', as on the TV's name-only MgNameTag): the name in full on a cream pill
 *  with the slot-colour border and an ink outline, its bottom centre at (x, y). `px` is the text size in canvas pixels; a name
 *  wider than `maxW` (canvas px, 0 = no limit) shrinks down to 70 % and is never cut. Returns the pill's width (canvas px). */
const NAME_FONT = '"Fredoka","PingFang TC","Noto Sans TC","Microsoft JhengHei",system-ui,sans-serif';
export function drawNameLabel(c, x, y, name, slot, px, alpha = 1, maxW = 0) {
  const s = slotInfo(slot), text = String(name ?? '');
  if (!text) return 0;
  let fs = px;
  c.font = `700 ${fs}px ${NAME_FONT}`;
  let tw = c.measureText(text).width;
  if (maxW > 0 && tw + px * 1.1 > maxW) { fs = Math.max(px * 0.7, fs * (maxW - px * 1.1) / tw); c.font = `700 ${fs}px ${NAME_FONT}`; tw = c.measureText(text).width; }
  const hgt = px * 1.5, w = tw + px * 1.1, r = hgt / 2, x0 = x - w / 2, y0 = y - hgt;
  const pill = (i) => {                                              // a stadium (no roundRect on older phones)
    const rr = Math.max(1, r - i), l = x0 + i + rr, rt = x0 + w - i - rr, cy = y0 + hgt / 2;
    c.beginPath(); c.arc(l, cy, rr, Math.PI / 2, Math.PI * 1.5); c.arc(Math.max(l, rt), cy, rr, -Math.PI / 2, Math.PI / 2); c.closePath();
  };
  const fr = Math.max(1.5, px * 0.09), br = Math.max(2, px * 0.13);       // ink outline, slot-colour border (TV: 3 + 4 of 48)
  c.save();
  c.globalAlpha = alpha;
  pill(0); c.fillStyle = INK; c.fill();
  pill(fr); c.fillStyle = s.color; c.fill();
  pill(fr + br); c.fillStyle = '#FFF6E5'; c.fill();
  c.fillStyle = INK; c.textAlign = 'center'; c.textBaseline = 'middle';
  c.fillText(text, x, y0 + hgt / 2 + fs * 0.04);
  c.restore();
  return w;
}

// ---------------------------------------------------------------- avatars
let avatarMeta = null;
export async function loadAvatars() {
  if (avatarMeta) return avatarMeta;
  try { avatarMeta = await (await fetch(new URL('../data/avatars.json', import.meta.url))).json(); } catch { avatarMeta = []; }
  return avatarMeta;
}
export const avatars = () => avatarMeta || [];
export function avatarName(id) {
  const a = avatars().find((x) => x.id === id);
  return a ? (getLang() === 'zh-TW' ? a.nameZh : a.nameEn) : '';
}
const base = new URL('../avatars/', import.meta.url);
export const avatarUrl = (id, full) => new URL((full ? 'full/' : '') + encodeURIComponent(id) + '.webp', base).href;
/** Rounded avatar tile. Bots ("bot:N") get a drawn robot tile. */
export function avatarTile(id, size = 48, extra = '') {
  const el = h('span.av' + (extra ? '.' + extra : ''), size ? { style: { width: size + 'px', height: size + 'px' } } : {});
  if (!id) {
    el.classList.add('empty');
    el.innerHTML = '<svg viewBox="0 0 64 64"><text x="32" y="45" text-anchor="middle" font-family="Fredoka" font-weight="700" font-size="38" fill="#3A2348" opacity=".4">?</text></svg>';
  } else if (id.startsWith('bot:')) {
    const n = parseInt(id.slice(4), 10) || 1;
    el.classList.add('bot');
    el.style.background = HUES[(n * 5) % 12][1];
    el.innerHTML = ICONS.bot;
  } else el.append(h('img', { src: avatarUrl(id), alt: '', loading: 'lazy', decoding: 'async', draggable: false }));
  return el;
}
/** Full-body sticker of an avatar (transparent). Bots get the robot icon. */
export function avatarFull(id, cls = '') {
  if (!id || id.startsWith('bot:')) { const e = h('span.avfull.botfull' + (cls ? '.' + cls : '')); e.innerHTML = ICONS.bot; return e; }
  return h('img.avfull' + (cls ? '.' + cls : ''), { src: avatarUrl(id, true), alt: '', decoding: 'async', draggable: false });
}

// ---------------------------------------------------------------- buttons
let tapHook = null; // set by fx.js: (sound) => sound + Android buzz
export function onTap(fn) { tapHook = fn; }
/**
 * Candy button. opts: {label, sub, icon, kind: 'red'|'green'|'cream'|'grape'|'gold'|'berry'|'ice', small, block, cls,
 * onclick, quiet, sound}.
 * iOS: a transparent <input type="checkbox" switch> covers the button so the real finger tap toggles it and the
 * system plays its light tick (script cannot trigger it since iOS 26.5).
 */
export function btn(opts) {
  const o = typeof opts === 'string' ? { label: opts } : opts;
  const cls = 'btn.' + (o.kind || 'red') + (o.small ? '.small' : '') + (o.block === false ? '' : '.block') + (o.cls ? '.' + o.cls : '');
  const inner = [o.icon && icon(o.icon), (o.label != null || o.sub) && h('span.lbl-wrap', o.label != null && h('span.lbl', o.label), o.sub && h('span.sub', o.sub))];
  const fire = (ev) => {
    if (el.classList.contains('disabled')) return;
    if (!o.quiet && tapHook) tapHook(o.sound || 'tap');
    o.onclick && o.onclick(ev);
  };
  let el;
  if (env.isIOS) {
    const sw = h('input.hx', { type: 'checkbox', 'aria-label': o.aria || o.label || '', onchange: fire });
    if (prefs.vibration) sw.setAttribute('switch', '');
    el = h('label.' + cls, { role: 'button' }, sw, inner);
  } else {
    el = h('button.' + cls, { type: 'button', 'aria-label': o.aria || null, onclick: fire }, inner);
  }
  el.setDisabled = (d) => { el.classList.toggle('disabled', !!d); const i = el.querySelector('input.hx'); if (i) i.disabled = !!d; else el.disabled = !!d; return el; };
  el.setLabel = (s) => { const l = el.querySelector('.lbl'); if (l && l.textContent !== s) l.textContent = s; return el; };
  if (o.disabled) el.setDisabled(true);
  return el;
}
/** Small round icon button (header gear, close…). */
export function iconBtn(name, onclick, aria, cls = '') {
  return btn({ icon: name, onclick, aria, kind: 'cream', block: false, cls: 'round' + (cls ? '.' + cls : '') });
}

// ---------------------------------------------------------------- sheets (bottom modal), confirm, toast
// #sheets never catches taps itself, only its open sheets do (on the turned drive screens it is a fixed full-screen box): set inline as well
// as in app.css, so a stale or partly applied stylesheet cannot leave an invisible layer over the page
const root = () => { const r = document.getElementById('sheets'); if (r && r.style.pointerEvents !== 'none') r.style.pointerEvents = 'none'; navGuard(); return r; };

// Android's 3-button navigation bar over the page: with viewport-fit=cover Chrome and Brave may draw the page under it edge to edge and
// still report env(safe-area-inset-*) as 0 there. When an Android page spans the whole screen across the bar's edge (the phone's bottom:
// the right side in landscape-primary, the left in landscape-secondary, the bottom in portrait) and that edge has no inset, the sheets
// keep a bar's width clear there anyway (--navl / --navr / --navb on <html>, read by app.css #sheets). Costs a margin with gesture navigation.
const NAV_BAR = 48;
let insetProbe = null, navKey = '', navHooked = false;
function safeInsets() {
  if (!insetProbe) {
    insetProbe = h('div', { 'aria-hidden': 'true', style: { position: 'fixed', left: '0', top: '0', width: '0', height: '0', visibility: 'hidden', pointerEvents: 'none',
      paddingLeft: 'env(safe-area-inset-left, 0px)', paddingRight: 'env(safe-area-inset-right, 0px)', paddingTop: 'env(safe-area-inset-top, 0px)', paddingBottom: 'env(safe-area-inset-bottom, 0px)' } });
    document.body.append(insetProbe);
  }
  const cs = getComputedStyle(insetProbe);
  return { l: parseFloat(cs.paddingLeft) || 0, r: parseFloat(cs.paddingRight) || 0, t: parseFloat(cs.paddingTop) || 0, b: parseFloat(cs.paddingBottom) || 0 };
}
/** Sets the navigation-bar guard (--navl / --navr / --navb on <html>) for the current screen; called when a sheet opens and on resize. */
export function navGuard() {
  if (typeof document === 'undefined' || !document.body) return;
  if (!navHooked) { navHooked = true; addEventListener('resize', navGuard); addEventListener('orientationchange', () => setTimeout(navGuard, 300)); }
  let l = 0, r = 0, b = 0;
  const sc = globalThis.screen;
  if (env.isAndroid && sc && sc.width > 0 && sc.height > 0) {
    const w = innerWidth, hh = innerHeight, land = w > hh;
    const SW = land ? Math.max(sc.width, sc.height) : Math.min(sc.width, sc.height), SH = land ? Math.min(sc.width, sc.height) : Math.max(sc.width, sc.height);
    const ins = safeInsets();
    const angle = sc.orientation && typeof sc.orientation.angle === 'number' ? sc.orientation.angle : (typeof globalThis.orientation === 'number' ? (globalThis.orientation + 360) % 360 : -1);
    if (land && w >= SW - 2 && !ins.l && !ins.r) {
      if (angle === 270) l = NAV_BAR; else if (angle === 90) r = NAV_BAR; else { l = NAV_BAR; r = NAV_BAR; }
    } else if (!land && hh >= SH - 2 && !ins.b) b = NAV_BAR;
  }
  const k = l + '|' + r + '|' + b;
  if (k === navKey) return;
  navKey = k;
  const s = document.documentElement.style;
  s.setProperty('--navl', l + 'px'); s.setProperty('--navr', r + 'px'); s.setProperty('--navb', b + 'px');
}
// On the turned screens (html.rot90 / rot270 / rot180: a phone held sideways with the browser upright) the sheets turn with the UI by a CSS
// transform, and a finger cannot pan a turned scroller (Chrome takes the drag in the screen's axes: nothing scrolls, or a sideways drag
// goes back in the history). There the sheet's body scrolls itself (app.css: touch-action none): the finger's travel along the sheet's own
// vertical axis, with a little glide after a flick. Taps still click; a drag that starts on a slider is left to the slider. The pause and
// link veils (#pause, #link) turn the same way and scroll the same way.
function uiTurn() {
  const c = document.documentElement.classList;
  if (c.contains('turn-up')) return 0;      // the turn prompt is up: the sheets stand upright (turnprompt.js, app.css html.turn-up)
  return c.contains('rot90') ? 90 : c.contains('rot270') ? -90 : c.contains('rot180') ? 180 : 0;
}
export function turnedScroll(body) {
  let id = null, turn = 0, pos = 0, moved = false, v = 0, at = 0, raf = 0;
  // the finger's position along the sheet's own y axis (rot90: the sheet's down is the screen's left)
  const along = (p) => (turn === 90 ? -p.clientX : turn === -90 ? p.clientX : turn === 180 ? -p.clientY : p.clientY);
  const find = (list) => { for (const p of list) if (p.identifier === id) return p; return null; };
  body.addEventListener('touchstart', (e) => {
    turn = uiTurn();
    if (!turn || id !== null || e.target.closest('input[type=range]')) return;
    cancelAnimationFrame(raf);
    const p = e.changedTouches[0];
    id = p.identifier; pos = along(p); moved = false; v = 0; at = performance.now();
  }, { passive: true });
  body.addEventListener('touchmove', (e) => {
    const p = id !== null && find(e.changedTouches);
    if (!p) return;
    const now = performance.now(), d = along(p) - pos;
    if (!moved && Math.abs(d) < 6) return;
    moved = true;
    e.preventDefault();
    body.scrollTop -= d;
    v = 0.8 * (-d / Math.max(1, now - at)) + 0.2 * v;
    pos += d; at = now;
  }, { passive: false });
  const end = (e) => {
    if (id === null || !find(e.changedTouches)) return;
    id = null;
    if (!moved || performance.now() - at > 80) return;
    // the glide after a flick (px per ms, slowing down)
    let last = performance.now();
    const glide = (now) => {
      const dt = now - last; last = now;
      v *= Math.pow(0.995, dt);
      if (Math.abs(v) < 0.02) return;
      const before = body.scrollTop;
      body.scrollTop += v * dt;
      if (body.scrollTop !== before) raf = requestAnimationFrame(glide);
    };
    raf = requestAnimationFrame(glide);
  };
  body.addEventListener('touchend', end);
  body.addEventListener('touchcancel', end);
}
// The taps on the same turned sheets and veils: after a few drags on a turned sheet Chrome can stop turning a tap into a click (the touch
// and pointer events still come, the click never does: web/test/settings-sheet-test.mjs saw a third of the close taps lost on a
// rotation-locked phone held sideways). There a tap (a short touch that hardly moved) is clicked here on its touchend, and the browser's own
// click is cancelled with it (preventDefault on the touchend), so every tap clicks exactly once. Upright pages keep the browser's taps.
const TAP_SLOP = 10, TAP_MS = 600;
export function turnedTaps(el) {
  let id = null, x0 = 0, y0 = 0, t0 = 0, target = null;
  el.addEventListener('touchstart', (e) => {
    id = null;
    if (!uiTurn() || e.touches.length > 1) return;
    const p = e.changedTouches[0];
    id = p.identifier; x0 = p.clientX; y0 = p.clientY; t0 = performance.now(); target = e.target;
  }, { passive: true });
  el.addEventListener('touchmove', (e) => {
    if (id === null) return;
    for (const p of e.changedTouches) if (p.identifier === id && Math.hypot(p.clientX - x0, p.clientY - y0) > TAP_SLOP) id = null;
  }, { passive: true });
  el.addEventListener('touchcancel', () => { id = null; });
  el.addEventListener('touchend', (e) => {
    if (id === null) return;
    let p = null; for (const q of e.changedTouches) if (q.identifier === id) p = q;
    id = null;
    if (!p || !e.cancelable || performance.now() - t0 > TAP_MS || Math.hypot(p.clientX - x0, p.clientY - y0) > TAP_SLOP) return;
    // the nearest HTML element (an icon's <svg> / <path> has no click()); text fields and sliders keep the browser's own handling
    let t = target;
    while (t && !(t instanceof HTMLElement)) t = t.parentElement;
    if (!t || !t.isConnected || !el.contains(t) || t.closest('input[type=range], input[type=text], input[type=number], input[type=search], textarea, select, [contenteditable]')) return;
    e.preventDefault();
    t.click();
  });
}
/** Opens a bottom sheet. Returns {el, body, close()}. opts: {title, tab: ribbon colour, onClose, locked, cls} */
export function sheet(content, opts = {}) {
  let closed = false;
  const close = () => {
    if (closed) return;
    closed = true;
    wrap.classList.add('out');
    setTimeout(() => wrap.remove(), 170);
    opts.onClose && opts.onClose();
  };
  const body = h('div.sheet-body', content);
  turnedScroll(body);
  const card = h('div.sheet.giftbox' + (opts.cls ? '.' + opts.cls : ''), { role: 'dialog', 'aria-modal': 'true' },
    opts.title && h('div.tab.' + (opts.tab || 'red'), opts.title),
    !opts.locked && h('div.sheet-x', iconBtn('close', close, t('common.close'))),
    body);
  const wrap = h('div.sheet-wrap', { style: { pointerEvents: 'auto' }, onclick: (e) => { if (e.target === wrap && !opts.locked) close(); } }, card);
  turnedTaps(wrap);         // its taps on a turned screen (the backdrop, the close button, the controls)
  root().append(wrap);
  return { el: wrap, body, close, get closed() { return closed; } };
}
export function confirmSheet({ title, text, yes, no, kind = 'red', icon: ic, tab }) {
  return new Promise((resolve) => {
    let done = false;
    const finish = (v) => { if (done) return; done = true; resolve(v); s.close(); };
    const s = sheet([
      ic && h('div.sheet-icon', icon(ic)),
      h('p.sheet-text', text),
      h('div.row2', btn({ label: no || t('common.cancel'), kind: 'cream', onclick: () => finish(false) }),
        btn({ label: yes || t('common.ok'), kind, onclick: () => finish(true) })),
    ], { title, tab, onClose: () => finish(false) });
  });
}
let toastTimer = null;
export function toast(text, kind = '') {
  const el = document.getElementById('toast');
  el.className = 'toast show ' + kind;
  el.textContent = text;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { el.className = 'toast'; }, 3000);
}

// ---------------------------------------------------------------- decorations
/** "Toy letters" title: each character tilts and takes the next palette colour. */
export function toyTitle(text, cls = '') {
  const colors = ['#F2364B', '#FFC93C', '#27B36A', '#38B6FF', '#FF6FA3', '#8A5CF6'];
  const tilt = [-5, 4, -3, 5, -4, 3];
  let i = 0;
  return h('span.toy' + (cls ? '.' + cls : ''), { 'aria-label': text }, [...text].map((ch) => {
    if (ch === ' ') return h('span.sp', ' ');
    const k = i++;
    return h('span', { 'aria-hidden': 'true', style: { color: colors[k % colors.length], transform: `rotate(${tilt[k % tilt.length]}deg)` } }, ch);
  }));
}
/** Garland of pine + twinkling lights along the top edge. */
export function garland() {
  const cols = ['#F2364B', '#FFC93C', '#38B6FF', '#FF6FA3', '#27B36A', '#FFC93C', '#F2364B', '#38B6FF', '#FF6FA3'];
  let bulbs = '';
  for (let i = 0; i < 9; i++) {
    const x = 22 + i * 44.5;
    const y = 19 + Math.sin((i + 0.5) / 9 * Math.PI * 3) * 5 + (i % 2 ? 6 : 0);
    bulbs += `<g class="bulb b${i % 3}"><rect x="${x - 3}" y="${y - 9}" width="6" height="6" rx="1.5" fill="${INK}"/><ellipse cx="${x}" cy="${y + 3}" rx="6.5" ry="8.5" fill="${cols[i]}" stroke="${INK}" stroke-width="2.5"/><ellipse cx="${x - 2}" cy="${y}" rx="1.8" ry="2.8" fill="#fff" opacity=".7"/></g>`;
  }
  const el = h('div.garland', { 'aria-hidden': 'true' });
  const path = 'M-10 2C40 22 80 0 130 13s80 4 130-2 90 16 150-6';
  el.innerHTML = `<svg viewBox="0 0 400 44" preserveAspectRatio="xMidYMin slice"><path d="${path}" fill="none" stroke="${INK}" stroke-width="16" stroke-linecap="round"/><path d="${path}" fill="none" stroke="#147A47" stroke-width="11" stroke-linecap="round"/><path d="${path}" fill="none" stroke="#27B36A" stroke-width="6" stroke-linecap="round" stroke-dasharray="3 9"/>${bulbs}</svg>`;
  return el;
}
/** Luggage/gift tag with a hole. */
export function tag(content, cls = '') { return h('span.tag' + (cls ? '.' + cls : ''), h('i.hole'), content); }
export const pao = (cls = '') => h('img.pao' + (cls ? '.' + cls : ''), { src: new URL('../img/pao.webp', import.meta.url).href, alt: '', draggable: false });

// ---------------------------------------------------------------- shrink-to-fit names (PLAN §3 "Name length")
// Every player name (`.name`) whose real rendered text is wider than its box gets a smaller font, step by step down
// to 60 % of its normal size; only below that the CSS ellipsis cuts it. Re-runs when names are added or changed, on
// resize and once the web fonts have loaded.
const NAME_MIN = 0.6;
function overflows(el) { return el.scrollWidth > el.clientWidth + 0.5; }
export function fitText(el, minFrac = NAME_MIN) {
  if (!el.isConnected) return;
  const key = el.textContent + '|' + (el.parentElement ? el.parentElement.clientWidth : 0) + '|' + innerWidth;
  if (el._fitKey === key) return;
  el._fitKey = key;
  if (el.style.fontSize) el.style.fontSize = '';
  if (!el.clientWidth || !overflows(el)) return;
  const base = parseFloat(getComputedStyle(el).fontSize) || 16;
  const min = base * minFrac;
  let fs = base;
  while (fs > min && overflows(el)) { fs = Math.max(min, fs * 0.94); el.style.fontSize = fs.toFixed(2) + 'px'; }
}
export function fitNames(root = document, force = false) { root.querySelectorAll('.name').forEach((el) => { if (force) el._fitKey = null; fitText(el); }); }
let fitQueued = false, fitForce = false;
function queueFit(force) {
  if (force === true) fitForce = true;
  if (fitQueued) return;
  fitQueued = true;
  requestAnimationFrame(() => { const f = fitForce; fitQueued = fitForce = false; fitNames(document, f); });
}
/** Keeps every `.name` under root fitted from now on. */
export function watchNames(root = document.body) {
  new MutationObserver((list) => {
    // our own font-size changes are attribute changes and are not observed, so this does not loop
    if (list.some((m) => m.type === 'characterData' || m.addedNodes.length)) queueFit();
  }).observe(root, { childList: true, subtree: true, characterData: true });
  addEventListener('resize', () => queueFit(true));
  if (document.fonts) { document.fonts.ready.then(() => queueFit(true)); document.fonts.addEventListener('loadingdone', () => queueFit(true)); }
  queueFit();
}
if (globalThis.__peBoot && globalThis.__peBoot.mod) globalThis.__peBoot.mod('widgets.js'); // boot status line (index.html)
