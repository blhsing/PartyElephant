# Minigame scene sources

Owner: minigame scenes (`game/src/Minigames/**`, `game/assets/minigames/**`).

There are no authored model or texture files for the four minigame scenes. Everything is generated at run time:

- **Meshes**: built in code from primitives with vertex colours (`game/src/Minigames/Common/MgMesh.cs`: lathes,
  wedges, stars, pines, candy canes, gifts; per-game builders in each `*View.cs`: paper glider, pan, rounded steak
  cube, stove, music-box stage, Christmas-tree pillar, snow shore).
- **Surfaces**: procedural shaders in `game/assets/minigames/shaders/*.gdshader` (toon two-tone + ink hull, slot
  colour + pattern, sky with aurora, cloud sea, ice rink, lake water, bumper ball, wooden ring floor with the danger
  wedge, tunnel, wrapping-paper walls, baubles, steak-cube cook levels, stove ring gauge, particles, speed lines).
- **Characters / fonts / audio** come from the art, host-screens and audio modules.

No Blender files, no downloaded third-party assets and no AI-generated images are used by this module, so there is
nothing to add to `assets-src/LICENSES.md`.
