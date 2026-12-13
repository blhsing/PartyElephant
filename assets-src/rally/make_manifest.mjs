// node make_manifest.mjs  -> assets-src/rally/props_manifest.json from _build/*.manifest.json (written by rally_pipeline.py next to each .glb)
import fs from "node:fs"; import path from "node:path";
const here = import.meta.dirname, dir = path.join(here, "_build");
const out = { generated: new Date().toISOString().slice(0, 10), units: "metres, Z up in Blender (glTF +Y up), -Y(Blender)/+Z(glTF) = direction of travel", props: {} };
for (const f of fs.readdirSync(dir).filter((x) => x.endsWith(".manifest.json")).sort()) {
  const m = JSON.parse(fs.readFileSync(path.join(dir, f), "utf8"));
  const glb = path.join(dir, m.glb);
  out.props[m.asset] = { glb: m.glb, bytes: fs.existsSync(glb) ? fs.statSync(glb).size : null, vertices: m.vertices, budget: m.budget,
    size: m.measured_size, bbox_min: m.measured_min, bbox_max: m.measured_max, design_size: m.size ?? null, attach: m.attach ?? "", animated: m.animated ?? {},
    animated_objects: m.animated_objects, nodes: m.nodes ?? {}, notes: m.notes ?? "", textures: m.texture_classes };
}
fs.writeFileSync(path.join(here, "props_manifest.json"), JSON.stringify(out, null, 1));
console.log(Object.keys(out.props).length, "props");
