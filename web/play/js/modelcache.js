// Party Elephant phone page: the kart games' loaded models kept through one kart game (Jingle Rally or Jingle Pop: the practice, the
// countdown, the race, and the next rounds of the same game). A drive screen builds a new 3D view (a new WebGL context) when the race's road
// or arena differs from the practice's, or the graphics level changes; every glb its old view had loaded is then re-uploaded from here
// (glb.js prepareGlb records: the merged vertex batches and the decoded textures) before the new view's first frame, instead of being fetched,
// parsed and uploaded again one by one while the light karts stand in (models3d.js).
// The records hold CPU memory (vertices, decoded images), so they go when this phone leaves the kart game: another minigame, the lobby,
// the podium (app.js calls keepModelsFor on every screen change), or a graphics level that cannot use them (models3d.js prunes).
// No dependencies: app.js imports it without the 3D modules.
const cache = { game: null, records: new Map(), images: new Map() };

/** The cache of a kart game ('rally' | 'pop'): { records: key -> { p, cpu }, images: the decoded textures shared by the records }.
 *  Another game's records are dropped first. */
export function modelCache(game) {
  if (cache.game !== game) { releaseModels(); cache.game = game; }
  return cache;
}

/** The phone is in this kart game now (null: in none): the records of any other game go. */
export function keepModelsFor(game) {
  if (cache.game && cache.game !== game) releaseModels();
}

/** Drops every record (the decoded images are freed with them; a view already built keeps its own GPU copies). */
export function releaseModels() {
  cache.game = null;
  cache.records.clear();
  cache.images.clear();
}

/** For tests and the debug panel: the game and the number of records and images kept. */
export const modelCacheStats = () => ({ game: cache.game, records: cache.records.size, ready: [...cache.records.values()].filter((r) => r.cpu).length, images: cache.images.size });
