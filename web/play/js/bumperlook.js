// Party Elephant phone page: the look of the Bumper Bash landscape view (bumper3d.js), as numbers: astra's phone look spec
// (assets-src/bumper_phone/LOOK.md) over the TV's own palette (BumperView.cs, bumper_ice / bumper_water / mg_sky). This file never draws.
export const LOOK = {
  // soft concentric bands under the CC0 ice photo (set A) at 42 % on Standard / High, tiled every 2.2 m
  ice: { a: 'BFE6FF', b: 'DDF3FF', file: 'ice_d_5186e147.jpg', tile: 2.2, strength: 0.42 },
  // the shore bank: the CC0 snow photo (set A) at 75 %, tiled every 3 m
  snow: { file: 'snow_d_5a9f7522.jpg', tile: 3.0, strength: 0.75 },
  // the lake: lighter by the rink, deep blue toward the shore (55 % under the ice edge: in the shader)
  water: { near: '5D9CC6', far: '214C73' },
  sky: { top: '19365B', horizon: 'B7D9EE' },
  // the sun above camera-left (toward the light)
  sun: { dir: [-0.55, 0.5, 0.76], color: 'FFF1CF' },
  // blue-grey haze, only at the far shore with the phone's camera (the rink itself stays clear)
  fog: { color: 'B4CDE0' },
  ambient: 0.55,
  // the capsule shell's clear-plastic reflection on Standard / High: 35 % at the centre to 70 % at grazing angles (0 on Low and Basic)
  ball: { reflect: 1, rimLight: 0.35 },
  // the contact shadow under a ball (plum, darker than the TV's at phone size)
  shadow: 0.3,
};
