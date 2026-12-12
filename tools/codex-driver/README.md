# Codex driver (steerable gpt-6.3-astra)

Drives OpenAI's Codex SDK (`@openai/codex-sdk`) with the user's existing `~/.codex` profile (gateway, model access), so
art, design and review work can be handed to **gpt-6.3-astra at high effort** while Claude stays the orchestrator and
can **steer it mid-flight**. Node is portable in `.local/tools/node-v26.15.0-win-x64` (git-ignored; no system Node).

```powershell
tools\codex-driver\run.ps1 driver.mjs --name trial1 --prompt "task text" [--image shot.png] [--sandbox read-only]
tools\codex-driver\run.ps1 steer.mjs trial1 "change of plan: ..."     # interrupts and redirects the running thread
tools\codex-driver\run.ps1 steer.mjs trial1 --stop
```

State is under `.local/astra/<name>/`: `events.jsonl` (live stream), `status.json` (state, turn count, last item),
`final.md` (last answer), `inbox/` (steering messages), `STOP`. Steering aborts the running turn and sends the message
as the next turn **on the same thread**, so what the model already read or wrote stays in its context.
Default sandbox is read-only; use `workspace-write` only for a task that may write files, and never commit its output unreviewed.
No AI image generation: art direction, critique, Blender scripts and briefs only (all art is modelled in Blender).
Install: `npm install` in this folder with the portable Node on PATH.
