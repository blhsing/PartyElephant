// Gift price lookup: one photo -> the items in it with NT$ price ranges, through Codex (`codex exec`, the binary that
// @openai/codex-sdk bundles in tools/codex-driver/node_modules) and the user's ChatGPT login. Plan:
// docs/GIFT_PRICE_PLAN.md §2. No web search, no MCP servers or plugins, no session files.
//
// CLI (portable Node: .local/tools/node-v26.15.0-win-x64/node.exe):
//   node tools/gift-price/price.mjs <image.jpg> [--model gpt-6-luna] [--effort low] [--timeout 90]
//   The image must already be cropped and scaled down by the caller (auto-crop or centre 80 % crop, <= 1024 px long
//   side). It is sent as is; this script never reads player data and never deletes the image.
//   Prints ONE line of JSON on stdout (logs and Codex stderr are not printed). Exit code 0 = ok, 2 = failure.
//
// Module:
//   import { priceGift } from "./price.mjs";
//   const r = await priceGift({ image, model: "gpt-6-luna", effort: "low", timeoutMs: 90_000, signal });
//
// Result (ok):
//   { ok: true, model, effort,
//     items:   [{ nameZh, nameEn, quantity, lowTwd, highTwd, confidence }],   // kept items, prices exactly as returned
//     dropped: [ ...same shape ],                                             // removed by the post-check
//     unpriced: <dropped.length>,
//     totalLow, totalHigh,          // exact: sum of quantity*lowTwd / quantity*highTwd over kept items (0 if none)
//     empty: <true when no item was kept: show no tag>,
//     ms, startMs, turnMs,          // whole call; spawn -> thread.started (harness overhead); turn.started -> done
//     usage: { input_tokens, cached_input_tokens, output_tokens, reasoning_output_tokens } | null,
//     warnings: [ "Reconnecting... 2/5 (...)" ],   // transient Codex stream errors that did not stop the turn
//     raw }                         // the model's final message (JSON text)
// Result (failure): { ok: false, kind, error, model, effort, ms, startMs, turnMs, usage, warnings, raw }
//   kind: "timeout" | "capacity" | "auth" | "schema" (unparseable / schema-invalid answer) | "exec" (anything else)
//   The service retries once on "capacity" (and 5xx, reported as "exec"); this script does not retry.
//
// Post-check (the model never computes the total): an item is dropped if confidence < 0.5, lowTwd < 10,
// highTwd > 30000 or highTwd < lowTwd. No rounding, widening or capping of the kept prices. Names are cleaned
// (cleanName: entities decoded, stray non-Latin/non-CJK tokens and a dangling "（…" from maxLength cuts removed).
//
// Environment overrides: CODEX_EXE (path to codex.exe), CODEX_HOME (login; default ~/.codex), GIFT_PRICE_WORK (the
// empty working folder; default .local/gift-price/work beside the repo).
import { spawn, spawnSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { pathToFileURL } from "node:url";

const here = import.meta.dirname;
const repo = path.resolve(here, "..", "..");
export const PROMPT = fs.readFileSync(path.join(here, "prompt.md"), "utf8").trim();
export const SCHEMA_PATH = path.join(here, "schema.json");
const SCHEMA = JSON.parse(fs.readFileSync(SCHEMA_PATH, "utf8"));

const CODEX_REL = "tools/codex-driver/node_modules/@openai/codex-win32-x64/vendor/x86_64-pc-windows-msvc/bin/codex.exe";

export function findCodex() {
  const c = [process.env.CODEX_EXE, path.join(repo, CODEX_REL)];
  // a git worktree under <main>/.claude/worktrees/<name> has no node_modules: use the main checkout's
  const m = repo.match(/^(.*)[\\/]\.claude[\\/]worktrees[\\/][^\\/]+$/);
  if (m) c.push(path.join(m[1], CODEX_REL));
  const hit = c.find((p) => p && fs.existsSync(p));
  if (!hit) throw new Error("codex.exe not found (npm install in tools/codex-driver, or set CODEX_EXE)");
  return hit;
}

// The user config is ignored (it loads plugins, MCP servers, a notify hook and verbosity "high"); only the keys that
// say where and how to log in are copied from it.
function loginOverrides() {
  const home = process.env.CODEX_HOME ?? path.join(os.homedir(), ".codex");
  let toml = "";
  try { toml = fs.readFileSync(path.join(home, "config.toml"), "utf8"); } catch { return []; }
  const out = [];
  for (const key of ["openai_base_url", "chatgpt_base_url", "forced_login_method"]) {
    const m = toml.match(new RegExp(`^${key}\\s*=\\s*(.+)$`, "m"));
    if (m) out.push("-c", `${key}=${m[1].trim()}`);
  }
  return out;
}

const DISABLED_FEATURES = ["apps", "browser_use", "browser_use_external", "computer_use"];

export function validate(obj) {
  if (!obj || typeof obj !== "object" || !Array.isArray(obj.items)) return "no items array";
  if (obj.items.length > SCHEMA.properties.items.maxItems) return "too many items";
  for (const it of obj.items) {
    if (!it || typeof it !== "object") return "item not an object";
    if (typeof it.nameZh !== "string" || typeof it.nameEn !== "string") return "names";
    if (!Number.isInteger(it.quantity) || it.quantity < 1 || it.quantity > 20) return "quantity";
    if (!Number.isInteger(it.lowTwd) || !Number.isInteger(it.highTwd)) return "prices not integers";
    if (typeof it.confidence !== "number" || it.confidence < 0 || it.confidence > 1) return "confidence";
  }
  return null;
}

// Names hit the schema's maxLength mid-word and then sometimes end in stray tokens (Thai, Arabic, zero-width
// characters, "&amp;", an unclosed "（"); keep Latin, CJK and common punctuation, decode entities, trim dangling marks.
export function cleanName(s) {
  let t = String(s).replace(/&amp;/g, "&").replace(/&quot;/g, '"').replace(/&#39;|&apos;/g, "'").replace(/&lt;/g, "<").replace(/&gt;/g, ">");
  t = t.replace(/[^\p{Script=Latin}\p{Script=Han}\p{Script=Bopomofo}\p{N}\s'’&+\-.,:\/!()（）·×x「」]/gu, "");
  t = t.replace(/\s+/g, " ").trim();
  if ((t.match(/[（(]/g) ?? []).length > (t.match(/[）)]/g) ?? []).length) t = t.replace(/\s*[（(][^（()）]*$/, "");
  return t.replace(/[\s&+\-.,:\/·]+$/, "").trim();
}

export function postCheck(items) {
  const kept = [], dropped = [];
  for (const it of items) {
    const bad = it.confidence < 0.5 || it.lowTwd < 10 || it.highTwd > 30000 || it.highTwd < it.lowTwd;
    (bad ? dropped : kept).push({ nameZh: cleanName(it.nameZh), nameEn: cleanName(it.nameEn), quantity: it.quantity, lowTwd: it.lowTwd, highTwd: it.highTwd, confidence: it.confidence });
  }
  let totalLow = 0, totalHigh = 0;
  for (const it of kept) { totalLow += it.quantity * it.lowTwd; totalHigh += it.quantity * it.highTwd; }
  return { items: kept, dropped, unpriced: dropped.length, totalLow, totalHigh, empty: kept.length === 0 };
}

function classify(msg) {
  const s = String(msg ?? "");
  if (/at capacity/i.test(s)) return "capacity";
  if (/\b401\b|unauthori[sz]ed|log ?in|refresh token/i.test(s) && !/\b5\d\d\b/.test(s)) return "auth";
  return "exec";
}

function killTree(child) {
  if (!child.pid || child.exitCode !== null) return;
  if (process.platform === "win32") spawnSync("taskkill", ["/PID", String(child.pid), "/T", "/F"], { stdio: "ignore" });
  else child.kill("SIGKILL");
}

export async function priceGift({ image, model = "gpt-6-luna", effort = "low", timeoutMs = 90_000, signal } = {}) {
  const t0 = Date.now();
  const base = { model, effort };
  let startMs = null, turnStart = null, turnMs = null, usage = null, raw = null, failMsg = null;
  const warnings = [];
  const fail = (kind, error) => ({ ok: false, kind, error: String(error).slice(0, 2000), ...base, ms: Date.now() - t0, startMs, turnMs, usage, warnings, raw });
  if (!image || !fs.existsSync(image)) return fail("exec", `image not found: ${image}`);

  // GIFT_PRICE_WORK: a writable folder (the installed app passes one under %LOCALAPPDATA%\PartyElephant)
  const work = process.env.GIFT_PRICE_WORK || path.join(repo, ".local", "gift-price", "work");
  fs.mkdirSync(work, { recursive: true });
  const args = [
    "exec", "--json", "--ignore-user-config", "--ignore-rules", "--ephemeral", "--skip-git-repo-check",
    "--sandbox", "read-only", "--cd", work, "--model", model, "--output-schema", SCHEMA_PATH,
    ...DISABLED_FEATURES.flatMap((f) => ["--disable", f]),
    "-c", `model_reasoning_effort="${effort}"`, "-c", `web_search="disabled"`, "-c", `approval_policy="never"`,
    "-c", `model_verbosity="low"`, "-c", "notify=[]",
    ...loginOverrides(),
    "--image", path.resolve(image), "-",
  ];
  let child;
  try { child = spawn(findCodex(), args, { cwd: work, env: { ...process.env, CODEX_INTERNAL_ORIGINATOR_OVERRIDE: "codex_sdk_ts" }, windowsHide: true }); }
  catch (e) { return fail("exec", e.message); }

  let timedOut = false;
  const timer = setTimeout(() => { timedOut = true; killTree(child); }, timeoutMs);
  const onAbort = () => { failMsg ??= "aborted"; killTree(child); };
  signal?.addEventListener("abort", onAbort, { once: true });

  let stderr = "";
  child.stderr.on("data", (d) => { if (stderr.length < 20000) stderr += d; });
  child.stdin.on("error", () => {});
  child.stdin.end(PROMPT);

  let buf = "";
  child.stdout.on("data", (d) => {
    buf += d;
    let i;
    while ((i = buf.indexOf("\n")) >= 0) {
      const line = buf.slice(0, i).trim(); buf = buf.slice(i + 1);
      if (!line.startsWith("{")) continue;
      let ev; try { ev = JSON.parse(line); } catch { continue; }
      if (ev.type === "thread.started") startMs = Date.now() - t0;
      else if (ev.type === "turn.started") turnStart = Date.now();
      else if (ev.type === "item.completed" && ev.item?.type === "agent_message") raw = ev.item.text;
      else if (ev.type === "turn.completed") { usage = ev.usage ?? null; if (turnStart) turnMs = Date.now() - turnStart; }
      else if (ev.type === "turn.failed") failMsg = ev.error?.message ?? "turn failed";
      // "error" events are often transient ("Reconnecting... 2/5 (stream disconnected ...)") and the turn still
      // completes: keep them as warnings; the call fails only on turn.failed or when no answer arrives
      else if (ev.type === "error") warnings.push(String(ev.message).slice(0, 300));
    }
  });
  const code = await new Promise((res) => { child.on("close", (c) => res(c)); child.on("error", (e) => { failMsg ??= e.message; res(-1); }); });
  clearTimeout(timer);
  signal?.removeEventListener("abort", onAbort);

  if (timedOut) return fail("timeout", `no answer within ${timeoutMs} ms`);
  if (failMsg || raw === null) {
    const msg = failMsg ?? (warnings.length ? warnings.at(-1) : `codex exited ${code} without an answer: ${stderr.split("\n").filter((l) => /error|fail/i.test(l)).slice(-3).join(" | ")}`);
    return fail(classify(msg + " " + (failMsg ? "" : stderr.slice(-500))), msg);
  }
  let obj;
  try { obj = JSON.parse(raw); } catch { return fail("schema", "answer is not JSON"); }
  const bad = validate(obj);
  if (bad) return fail("schema", `answer fails the schema: ${bad}`);
  return { ok: true, ...base, ...postCheck(obj.items), ms: Date.now() - t0, startMs, turnMs, usage, warnings, raw };
}

// CLI
if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) {
  const a = process.argv.slice(2);
  const opt = (k, d) => { const i = a.indexOf("--" + k); return i >= 0 ? a[i + 1] : d; };
  const image = a.find((x, i) => !x.startsWith("--") && !(i > 0 && a[i - 1].startsWith("--")));
  const r = await priceGift({ image, model: opt("model", "gpt-6-luna"), effort: opt("effort", "low"), timeoutMs: Number(opt("timeout", "90")) * 1000 });
  process.stdout.write(JSON.stringify(r) + "\n");
  process.exitCode = r.ok ? 0 : 2;
}
