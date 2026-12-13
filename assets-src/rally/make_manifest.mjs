// node make_manifest.mjs  -> assets-src/rally/props_manifest.json from _build/*.manifest.json (written by rally_pipeline.py next to each .glb)
import fs from "node:fs"; import path from "node:path";
const here = import.meta.dirname, dir = path.join(here, "_build");
const out = { generated: new Date().toISOString().slice(0, 10), units: "metres, Z up in Blender (glTF +Y up), -Y(Blender)/+Z(glTF) = direction of travel", props: {} };
// merge: entries of assets not rebuilt in this _build keep their previous record
const prevPath = path.join(here, "props_manifest.json");
if (fs.existsSync(prevPath)) Object.assign(out.props, JSON.parse(fs.readFileSync(prevPath, "utf8")).props ?? {});
for (const f of fs.readdirSync(dir).filter((x) => x.endsWith(".manifest.json")).sort()) {
  const m = JSON.parse(fs.readFileSync(path.join(dir, f), "utf8"));
  const glb = path.join(dir, m.glb);
  out.props[m.asset] = { glb: m.glb, bytes: fs.existsSync(glb) ? fs.statSync(glb).size : null, vertices: m.vertices, budget: m.budget,
    size: m.measured_size, bbox_min: m.measured_min, bbox_max: m.measured_max, design_size: m.size ?? null, attach: m.attach ?? "", animated: m.animated ?? {},
    animated_objects: m.animated_objects, nodes: m.nodes ?? {}, notes: m.notes ?? "", textures: m.texture_classes,
    ...(m.wheels ? { wheel_radius: m.wheel_radius, wheels: m.wheels, wheel_note: m.wheel_note, seat_height: m.seat_height, avatar_scale: m.avatar_scale, sockets: m.sockets } : {}) };
  if (m.asset.startsWith("car_comet_sled")) out.props[m.asset].comet_note = "Our Comet Sled rolls on four wheels, not runners (Wheel_FL/FR/RL/RR, Steer_FL/FR). The rear jet is the rocket bell at the Exhaust socket (+Y); it is not a separate spinning object, emit boost particles there. There are no other spinning parts.";
  if (m.asset.startsWith("car_")) out.props[m.asset].driver = "No baked driver. Place the player avatar (about 1 unit tall) with its hip at DriverSeat, facing the car forward (-Y Blender, +Z glTF), hands at SteeringGrip. Seat height and cockpit rim above the road are in seat_height and cockpit_rim_height.";
}
out.props = Object.fromEntries(Object.entries(out.props).sort(([a], [b]) => a.localeCompare(b)));
fs.writeFileSync(path.join(here, "props_manifest.json"), JSON.stringify(out, null, 1));
console.log(Object.keys(out.props).length, "props");
