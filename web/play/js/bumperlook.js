// Party Elephant phone page: the look of the Bumper Bash landscape view (bumper3d.js), as numbers. From astra's phone look spec
// (assets-src/bumper_phone/LOOK.md) over the TV's own palette (BumperView.cs, bumper_ice / bumper_water / mg_sky). This file never draws.
export const LOOK = {
  // the TV's ice bands (bumper_ice: ice_a / ice_b), and the CC0 ice photo from the TV's library over them (Standard / High)
  ice: { a: '9EDBFF', b: 'CCEFFF', file: 'ice_d_5186e147.jpg', tile: 3.2, strength: 0.35 },
  // the shore bank's snow photo (Standard / High)
  snow: { file: 'snow_d_5a9f7522.jpg', tile: 2.6, strength: 0.55 },
  water: { near: '2C7FB8', far: '5AA9DC' },
  sky: { top: '7FB4F0', horizon: 'DCEBFA' },
  sun: { dir: [-0.42, 0.66, 0.62], color: 'FFF1DC' },
  fog: { color: 'D7E6F6' },
  ambient: 0.62,
  // the capsule shell's clear-plastic reflection on Standard / High (0 on Low and Basic)
  ball: { reflect: 0.6 },
};
