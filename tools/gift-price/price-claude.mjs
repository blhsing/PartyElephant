// Gift price lookup through the Claude Agent SDK (@anthropic-ai/claude-agent-sdk, Claude Code as a library), the same
// interface as price.mjs so the two are interchangeable. Default model claude-haiku-5-5 at effort "low".
//
// CLI (portable Node: .local/tools/node-v26.15.0-win-x64/node.exe; `npm install` in tools/gift-price first):
//   node tools/gift-price/price-claude.mjs <image.jpg> [--model claude-haiku-5-5] [--effort low] [--timeout 90]
//   Prints ONE line of JSON on stdout. Exit code 0 = ok, 2 = failure.
// Module:
//   import { priceGift } from "./price-claude.mjs";
//   const r = await priceGift({ image, model: "claude-haiku-5-5", effort: "low", timeoutMs: 90_000, signal });
//
// Result: the same shape as price.mjs (ok, model, effort, items, dropped, unpriced, totalLow, totalHigh, empty, ms,
// startMs, turnMs, usage, warnings, raw / kind, error) plus costUsd (the SDK's estimate) and apiMs.
//   startMs = query() start -> the SDK's system "init" message (Claude Code start-up); turnMs = init -> result.
//   usage = { input_tokens, cached_input_tokens, cache_write_input_tokens, output_tokens, reasoning_output_tokens: null }
// Same prompt (prompt.md), schema (schema.json, through the SDK's outputFormat json_schema) and post-check (price.mjs).
//
// Isolation: the image goes inline as a base64 image block in the user message (no file tools); no built-in tools
// (tools: []), Bash/Write/Edit/Read/WebSearch/WebFetch also disallowed; settingSources: [] (no user/project/local
// settings, no CLAUDE.md, no plugins); strictMcpConfig with no MCP servers; no skills; auto memory off; no session
// files (persistSession: false); cwd = the empty folder .local/gift-price/work. Auth: the Claude Code login on this
// machine or ANTHROPIC_API_KEY (never printed).
import { query } from "@anthropic-ai/claude-agent-sdk";
import fs from "node:fs";
import path from "node:path";
import { pathToFileURL } from "node:url";
import { PROMPT, validate, postCheck } from "./price.mjs";

const here = import.meta.dirname;
const repo = path.resolve(here, "..", "..");
const SCHEMA = JSON.parse(fs.readFileSync(path.join(here, "schema.json"), "utf8"));

function classify(msg) {
  const s = String(msg ?? "");
  if (/overloaded|capacity|529/i.test(s)) return "capacity";
  if (/auth|401|403|log ?in|credential|api key/i.test(s)) return "auth";
  return "exec";
}

export async function priceGift({ image, model = "claude-haiku-5-5", effort = "low", timeoutMs = 90_000, signal } = {}) {
  const t0 = Date.now();
  const base = { model, effort };
  let startMs = null, turnMs = null, usage = null, raw = null, costUsd = null, apiMs = null;
  const warnings = [];
  const fail = (kind, error) => ({ ok: false, kind, error: String(error).slice(0, 2000), ...base, ms: Date.now() - t0, startMs, turnMs, usage, costUsd, apiMs, warnings, raw });
  if (!image || !fs.existsSync(image)) return fail("exec", `image not found: ${image}`);
  const ext = path.extname(image).toLowerCase();
  const mediaType = ext === ".png" ? "image/png" : ext === ".webp" ? "image/webp" : "image/jpeg";
  const data = fs.readFileSync(image).toString("base64");

  const work = path.join(repo, ".local", "gift-price", "work");
  fs.mkdirSync(work, { recursive: true });
  const ac = new AbortController();
  let timedOut = false;
  const timer = setTimeout(() => { timedOut = true; ac.abort(); }, timeoutMs);
  const onAbort = () => ac.abort();
  signal?.addEventListener("abort", onAbort, { once: true });

  async function* prompt() {
    yield {
      type: "user",
      parent_tool_use_id: null,
      message: { role: "user", content: [
        { type: "image", source: { type: "base64", media_type: mediaType, data } },
        { type: "text", text: PROMPT },
      ] },
    };
  }

  let result = null, initAt = null;
  try {
    for await (const m of query({
      prompt: prompt(),
      options: {
        model, effort,
        systemPrompt: "You estimate Taiwan retail prices of products in photos. Answer through the structured output only.",
        tools: [],
        disallowedTools: ["Bash", "Write", "Edit", "Read", "Glob", "Grep", "WebSearch", "WebFetch", "Task", "NotebookEdit"],
        settingSources: [],
        strictMcpConfig: true,
        mcpServers: {},
        skills: [],
        persistSession: false,
        outputFormat: { type: "json_schema", schema: SCHEMA },
        maxTurns: 3, // one answer; the StructuredOutput tool call and at most one schema re-prompt
        cwd: work,
        abortController: ac,
        env: { ...process.env, CLAUDE_CODE_DISABLE_AUTO_MEMORY: "1" },
      },
    })) {
      if (m.type === "system" && m.subtype === "init") {
        initAt = Date.now(); startMs = initAt - t0;
        if (process.env.GIFT_DEBUG) process.stderr.write(JSON.stringify({ init: { model: m.model, effort: m.effort, tools: m.tools, mcp_servers: m.mcp_servers, plugins: m.plugins, skills: m.skills, apiKeySource: m.apiKeySource, version: m.claude_code_version } }) + "\n");
      }
      else if (m.type === "assistant" && m.error) warnings.push(String(m.error));
      else if (m.type === "result") result = m;
    }
  } catch (e) {
    if (!result) {
      clearTimeout(timer); signal?.removeEventListener("abort", onAbort);
      if (timedOut) return fail("timeout", `no answer within ${timeoutMs} ms`);
      return fail(classify(e?.message), e?.message ?? e);
    }
  }
  clearTimeout(timer); signal?.removeEventListener("abort", onAbort);
  if (timedOut && !result) return fail("timeout", `no answer within ${timeoutMs} ms`);
  if (!result) return fail("exec", "no result message");

  turnMs = initAt ? Date.now() - initAt : null;
  costUsd = result.total_cost_usd ?? null;
  apiMs = result.duration_api_ms ?? null;
  const u = result.usage;
  if (u) usage = { input_tokens: (u.input_tokens ?? 0) + (u.cache_read_input_tokens ?? 0) + (u.cache_creation_input_tokens ?? 0), cached_input_tokens: u.cache_read_input_tokens ?? 0, cache_write_input_tokens: u.cache_creation_input_tokens ?? 0, output_tokens: u.output_tokens ?? 0, reasoning_output_tokens: null };
  if (result.subtype !== "success" || result.is_error) {
    const msg = [result.subtype, ...(result.errors ?? []), result.result].filter(Boolean).join(": ");
    return fail(result.subtype === "error_max_structured_output_retries" ? "schema" : classify(msg), msg);
  }
  if (!result.structured_output) return fail("schema", "no structured_output on the result");
  raw = JSON.stringify(result.structured_output);
  const bad = validate(result.structured_output);
  if (bad) return fail("schema", `answer fails the schema: ${bad}`);
  return { ok: true, ...base, ...postCheck(result.structured_output.items), ms: Date.now() - t0, startMs, turnMs, usage, costUsd, apiMs, warnings, raw };
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) {
  const a = process.argv.slice(2);
  const opt = (k, d) => { const i = a.indexOf("--" + k); return i >= 0 ? a[i + 1] : d; };
  const image = a.find((x, i) => !x.startsWith("--") && !(i > 0 && a[i - 1].startsWith("--")));
  const r = await priceGift({ image, model: opt("model", "claude-haiku-5-5"), effort: opt("effort", "low"), timeoutMs: Number(opt("timeout", "90")) * 1000 });
  process.stdout.write(JSON.stringify(r) + "\n");
  process.exitCode = r.ok ? 0 : 2;
}
