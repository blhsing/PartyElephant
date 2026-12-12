// node steer.mjs <name> "message"   → interrupts the running turn of that driver and sends the message as the next turn
// node steer.mjs <name> --stop      → stops it
import fs from "node:fs"; import path from "node:path";
const [name, ...rest] = process.argv.slice(2);
const dir = path.join(import.meta.dirname, "..", "..", ".local", "astra", name);
if (rest[0] === "--stop") { fs.writeFileSync(path.join(dir, "STOP"), ""); process.exit(0); }
const n = String(fs.readdirSync(path.join(dir, "inbox")).length + 1).padStart(3, "0");
fs.writeFileSync(path.join(dir, "inbox", `${n}.md`), rest.join(" "));
