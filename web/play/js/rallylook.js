// Rally phone palette. Interpolate the dome in linear light. Surface tints are sRGB.
export const SKY = [
  { d: 0,    top: [0.175, 0.380, 0.730], mid: [0.475, 0.675, 0.910], bottom: [0.845, 0.900, 0.980], sunGlow: 0.30, sunGlowCol: [1, 0.917, 0.752], stars: 0 },
  { d: 0.5,  top: [0.125, 0.230, 0.510], mid: [0.622, 0.414, 0.455], bottom: [1, 0.595, 0.295],       sunGlow: 0.88, sunGlowCol: [1, 0.525, 0.155], stars: 0 },
  { d: 0.78, top: [0.028, 0.050, 0.166], mid: [0.112, 0.165, 0.357], bottom: [0.494, 0.355, 0.465], sunGlow: 0.26, sunGlowCol: [1, 0.374, 0.195], stars: 0.32 },
  { d: 1,    top: [0.005, 0.009, 0.037], mid: [0.018, 0.036, 0.104], bottom: [0.077, 0.126, 0.235], sunGlow: 0,    sunGlowCol: [0.5, 0.65, 1],   stars: 1 },
];

// Fixed texture-array order. Keep the fine grain quiet on snow and road paint.
export const LAYERS = [
  { name: 'snow',        tile: 4,   detail: 0.48, normal: 0.32 },
  { name: 'packed snow', tile: 4,   detail: 0.56, normal: 0.38 },
  { name: 'ice',         tile: 5,   detail: 0.48, normal: 0.23 },
  { name: 'planks',      tile: 3,   detail: 0.78, normal: 0.54 },
  { name: 'cobbles',     tile: 3,   detail: 0.74, normal: 0.65 },
  { name: 'steel plate', tile: 2,   detail: 0.61, normal: 0.58 },
  { name: 'gingerbread', tile: 2.5, detail: 0.61, normal: 0.42 },
  { name: 'asphalt',     tile: 5,   detail: 0.66, normal: 0.36 },
  { name: 'rock',        tile: 6,   detail: 0.76, normal: 0.66 },
  { name: 'dirt',        tile: 4,   detail: 0.68, normal: 0.52 },
  { name: 'gravel',      tile: 3,   detail: 0.71, normal: 0.59 },
];

export const SURFACES = {
  road:            { layer: 7,  col: '#565668' },
  snow:            { layer: 1,  col: '#d7e3ef' },
  deepSnow:        { layer: 0,  col: '#f2f6ff' },
  ice:             { layer: 2,  col: '#89c7de' },
  icing:           { layer: 0,  col: '#ffe3ec' },
  boost:           { layer: 5,  col: '#ffc449' },
  mud:             { layer: 9,  col: '#865742' },
  slush:           { layer: 1,  col: '#9caaba' },
  oil:             { layer: 2,  col: '#302b47' },
  jelly:           { layer: 2,  col: '#e768a6' },
  trailDirt:       { layer: 9,  col: '#9e795b' },
  trailSnowmobile: { layer: 1,  col: '#c6d6e4' },
  trailCreek:      { layer: 2,  col: '#80b4c2' },
  trailGravel:     { layer: 10, col: '#989393' },
  vergeSnow:       { layer: 0,  col: '#e9eff9' },
  vergeGrass:      { layer: 9,  col: '#75946c' },
  vergeFrozen:     { layer: 2,  col: '#abcdd9' },
  vergeRock:       { layer: 8,  col: '#808292' },
  shoulder:        { layer: 10, col: '#aaa5a3' },
  cliff:           { layer: 8,  col: '#696977' },
  wallStripeRed:   { layer: 5,  col: '#cf3444' },
  wallStripeWhite: { layer: 5,  col: '#eeeef2' },
  wallTop:         { layer: 0,  col: '#eef3fb' },
  kerbRed:         { layer: 7,  col: '#dc3444' },
  kerbWhite:       { layer: 7,  col: '#fff4de' },
  centreLine:      { layer: 7,  col: '#f5f3f5' },
  terrainSnow:     { layer: 0,  col: '#e6edf8' },
  terrainGrass:    { layer: 9,  col: '#718962' },
  terrainRock:     { layer: 8,  col: '#777885' },
  terrainFrozen:   { layer: 2,  col: '#b2d1df' },
  mountainRock:    { layer: 8,  col: '#797e94' },
  farSnow:         { layer: 0,  col: '#dbe6f6' },
};

// Weights sum to 100. Crossed cards keep the background canopy dense.
export const SCATTER = {
  standard: {
    spacing: 5.4, band: [2, 22], scale: [0.82, 1.22],
    mix: {
      fir_large_far: 27, fir_medium_far: 23, fir_small_far: 12,
      fir_large: 3, fir_large_b: 3, fir_medium: 5, fir_medium_b: 5,
      fir_small: 4, fir_small_b: 4, snow_rock: 5, trail_stones: 2, snowbank: 4, snowman: 2, cottage: 1,
    },
  },
  high: {
    spacing: 3.8, band: [1.6, 29], scale: [0.78, 1.25],
    mix: {
      fir_large_far: 17, fir_medium_far: 14, fir_small_far: 7,
      fir_large: 8, fir_large_b: 8, fir_medium: 9, fir_medium_b: 9,
      fir_small: 7, fir_small_b: 6, snow_rock: 4, trail_stones: 2, snowbank: 4, snowman: 2,
      present_pile: 1, candy_cane_tree: 1, cottage: 1,
    },
  },
};

export const OBSTACLES = {
  fir:        { keys: ['fir_large', 'fir_large_b', 'fir_medium', 'fir_medium_b'], by: 'height', k: 1 },
  smallFir:   { keys: ['fir_small', 'fir_small_b'], by: 'height', k: 1 },
  candyCane:  { keys: ['candy_cane_tree'], by: 'height', k: 1 },
  lampPost:   { keys: ['lamp_post'], by: 'height', k: 1 },
  lantern:    { keys: ['lantern'], by: 'height', k: 1 },
  bannerPole: { keys: ['banner_pole'], by: 'height', k: 1 },
  snowman:    { keys: ['snowman'], by: 'height', k: 1 },
  giftPile:   { keys: ['present_pile'], by: 'radius', k: 1 },
  present:    { keys: ['present'], by: 'radius', k: 1 },
  trailFence: { keys: ['trail_fence'], by: 'radius', k: 1 },
  trailMarker: { keys: ['trail_marker'], by: 'height', k: 1 },
};

export const MOUNDS = {
  keys: [
    'fir_large', 'fir_large_b', 'fir_medium', 'fir_medium_b', 'fir_small', 'fir_small_b',
    'lamp_post', 'lantern', 'banner_pole', 'snowman', 'candy_cane_tree', 'trail_marker',
  ],
  radius: 0.4,
};
