// Drives one Codex SDK thread (model gpt-6.3-astra by default, through the user's existing ~/.codex profile) so it can be
// steered while it works. State lives in .local/astra/<name>/:
//   prompt.md         the task (written by the caller; or pass --prompt "text")
//   events.jsonl      every SDK event, one JSON per line, as it happens
//   status.json       { state: running|steering|done|failed|stopped, turns, threadId, lastItem, updatedAt }
//   inbox/NNN.md      steering messages: drop a file here (see steer.mjs); the running turn is interrupted and the
//                     message is sent as the next turn on the same thread (files it already wrote stay)
//   STOP              create this file to stop after interrupting the current turn
//   final.md          the last assistant message of the last completed turn
// Usage: node driver.mjs --name trial1 [--prompt "text"] [--image a.png --image b.png] [--model gpt-6.3-astra]
//        [--effort high] [--sandbox read-only|workspace-write] [--cwd C:\repo] [--resume THREAD_ID] [--max-minutes 30]
import { Codex } from "@openai/codex-sdk";
import fs from "node:fs";
import path from "node:path";

const args = process.argv.slice(2);
const opt = (k, d) => { const i = args.indexOf("--" + k); return i >= 0 ? args[i + 1] : d; };
const all = (k) => args.flatMap((a, i) => (a === "--" + k ? [args[i + 1]] : []));
const name = opt("name", "task");
const repo = path.resolve(import.meta.dirname, "..", "..");
const dir = path.join(repo, ".local", "astra", name);
const inbox = path.join(dir, "inbox");
fs.mkdirSync(inbox, { recursive: true });

const model = opt("model", "gpt-6.3-astra");
const effort = opt("effort", "high");
const sandbox = opt("sandbox", "read-only");
const cwd = path.resolve(opt("cwd", repo));
const maxMs = Number(opt("max-minutes", "30")) * 60_000;
const images = all("image").map((p) => path.resolve(p));
const prompt = opt("prompt") ?? fs.readFileSync(path.join(dir, "prompt.md"), "utf8");

const events = fs.createWriteStream(path.join(dir, "events.jsonl"), { flags: "a" });
let status = { state: "running", turns: 0, threadId: null, lastItem: null, updatedAt: null };
const save = () => { status.updatedAt = new Date().toISOString(); fs.writeFileSync(path.join(dir, "status.json"), JSON.stringify(status, null, 1)); };
const log = (e) => events.write(JSON.stringify({ t: Date.now(), ...e }) + "\n");

const codex = new Codex();
const topts = { model, modelReasoningEffort: effort, sandboxMode: sandbox, approvalPolicy: "never", workingDirectory: cwd, skipGitRepoCheck: true };
const thread = opt("resume") ? codex.resumeThread(opt("resume"), topts) : codex.startThread(topts);

const taken = new Set(fs.readdirSync(inbox));
const nextSteer = () => {
  const f = fs.readdirSync(inbox).filter((x) => !taken.has(x)).sort()[0];
  if (!f) return null;
  taken.add(f);
  return fs.readFileSync(path.join(inbox, f), "utf8").trim();
};
const stopRequested = () => fs.existsSync(path.join(dir, "STOP"));

const started = Date.now();
let input = images.length ? [{ type: "text", text: prompt }, ...images.map((p) => ({ type: "local_image", path: p }))] : prompt;
let final = "";

while (true) {
  status.turns++; status.state = "running"; save();
  const ac = new AbortController();
  let steer = null;
  const watcher = setInterval(() => {
    if (stopRequested()) { steer = "__STOP__"; ac.abort(); return; }
    if (Date.now() - started > maxMs) { steer = "__STOP__"; ac.abort(); return; }
    const s = nextSteer();
    if (s) { steer = s; status.state = "steering"; save(); ac.abort(); }
  }, 750);
  try {
    const { events: stream } = await thread.runStreamed(input, { signal: ac.signal });
    for await (const ev of stream) {
      log(ev);
      if (ev.type === "thread.started") { status.threadId = ev.thread_id; save(); }
      if (ev.type === "item.completed" || ev.type === "item.started") {
        const it = ev.item;
        status.lastItem = it.type === "agent_message" ? "message" : it.type === "command_execution" ? `cmd: ${it.command}`.slice(0, 160) : it.type;
        if (it.type === "agent_message" && ev.type === "item.completed") { final = it.text; fs.writeFileSync(path.join(dir, "final.md"), final); }
        save();
      }
      if (ev.type === "turn.failed" || ev.type === "error") { status.state = "failed"; status.error = ev.error?.message ?? ev.message; save(); }
    }
  } catch (e) {
    if (!ac.signal.aborted) { status.state = "failed"; status.error = String(e?.message ?? e); save(); log({ type: "driver.error", message: status.error }); clearInterval(watcher); process.exit(1); }
  }
  clearInterval(watcher);
  if (steer === "__STOP__") { status.state = "stopped"; save(); break; }
  if (steer) { log({ type: "driver.steer", text: steer }); input = "Steering from the lead (follow this from now on; keep what you already did unless it says otherwise):\n" + steer; continue; }
  // the turn ended on its own: pick up a late steer message, else finish
  const late = nextSteer();
  if (late) { log({ type: "driver.steer", text: late }); input = "Follow-up from the lead:\n" + late; continue; }
  status.state = status.state === "failed" ? "failed" : "done"; save(); break;
}
console.log(final);
