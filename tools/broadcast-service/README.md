# Party Elephant broadcast speech service

Server side of the live commentary voices (plan [§4.9 and §4.11](../../docs/KART_BROADCAST_PLAN.md)). One small HTTP
service in front of two vLLM-Omni servers that run Qwen3-TTS 1.7B (VoiceDesign and Base/clone). The game asks it to
speak a line in a catalogue voice at an excitement level and plays the PCM stream as it arrives.

Status: written and tested against a **fake model server** (`python test_service.py --selftest`, all checks pass).
**Not yet run against real models on aiml03**: GPU0 had 4.9 GB free (see "Memory"), so the live test was not possible
within the rules for that machine. Nobody has listened to any output of this service.

## Files

| File | What |
|---|---|
| `service.py` | the service. Needs **aiohttp** (already in a vLLM venv); `opencc` (e.g. `opencc-python-reimplemented`) is optional but wanted: spoken Chinese lines are converted traditional to simplified, as in the earlier tests. Everything else is the standard library. |
| `test_service.py` | live test (health, voices, errors, clone mode for every approved voice and level, sample flag, optional design mode, optional `/warm` timing, 8 simultaneous calls), ASR read-back, and `--selftest` against a fake model server. Client side is standard library only. |

## API

| Call | Result |
|---|---|
| `GET /health` | JSON: `models` (design/base ready), `models_ready`, `voices` (approved ids), `voices_version`, `version`, `t2s`, `refs_cached`, `active_streams`, `warm` progress, `auth`. Needs no key. |
| `GET /voices` | JSON: the approved entries of `voices.json` (`approved=true` only). The file is re-read when its mtime changes, so approving a voice needs no restart. |
| `POST /speak` | body `{voice, lang: "zh"\|"en", level: "calm"\|"lively"\|"shouting"\|"dramatic", text, seed?, sample?, mode?}`. Streams raw PCM s16le mono 24 kHz, chunked; the first audio is written as soon as the model gives it. Headers: `X-Sample-Rate`, `X-Voice`, plus `X-Audio-Format`, `X-Mode`, `X-Seed`, `X-Ref-Source` (`memory`, `disk`, `rendered`, `shared`) and `X-Ref-Ms` (time this request spent on the reference clip, 0 when cached). Errors are JSON with 400 (bad input), 401 (key), 404 (unknown or unapproved voice), 502 (model server problem). |
| `POST /warm` | pre-render every reference clip of every approved voice (zh and en, 4 levels each). Body optional: `{voices, langs, levels, force, wait}`. Returns 202 with progress, or 200 with the final report when `wait` is true (also `?wait=1`). `GET /warm` shows progress. |

`mode=clone` (default, also `?mode=clone`): the first line for a (voice, language, level) renders a short reference clip
with VoiceDesign (voice description + delivery phrase of that level, taken from `voices.json`; Chinese in Simplified as
stored; fixed seed 7), stores it as `cache/<voice>__<lang>__<level>__<hash>.wav` and keeps it in memory. Every line after
that is a Base-model clone of that clip, so the voice stays the same (speaker similarity 0.79 to 0.86 in the earlier test,
against 0.55 when the voice was redesigned for every line). The hash covers description, delivery phrase, reference
sentence and language: edit a description in `voices.json` and the reference is re-rendered on next use (old file
removed). Several simultaneous first requests share one render. A reference outside 0.8 to 15 s is rejected and retried
once with another seed.
`mode=design` (`?mode=design`): description + delivery go to VoiceDesign for every line (the voice can drift).
Seed: explicit `seed` wins; `sample:true` draws a fresh random seed (a different take each time, for the voice picker
sample button); otherwise the seed is derived from voice, level and text (the same line renders the same way).
Limits: text 1 to 400 characters (`PE_MAX_TEXT`).

### First-use latency and warm-up

The first line per (voice, language, level) pays for the reference render before any audio: one VoiceDesign call for a
4 to 5 s clip. That is roughly one second at the RTF measured earlier (about 0.2 to 0.3 for one to a few streams), but
**this was not measured on real models yet**; `X-Ref-Ms` and the "cold" rows of `test_service.py` give the real number.
With the 2 approved voices there are 16 references (2 voices x 2 languages x 4 levels), so `/warm` is a few seconds
(references render 4 at a time, `PE_VD_CONC`). Use either:
- `PE_WARM=1` (or `--warm`): at start the service waits for the VoiceDesign server and renders all missing references in
  the background. With the disk cache this is instant on later starts (the files are only read).
- `POST /warm` from the game when the lobby opens (idempotent; `wait:true` to block).
A line requested while the warm-up is still running just joins the render in flight.

## Install on the GPU server (reconstructed, not re-run)

The recipe of the earlier test (`~/pe_voices` on aiml03) is not recorded in the repo beyond `freeze.txt` (in
`.local/voice_test/voices/renders/`), so this is a reconstruction. Pinned versions that were used:
`vllm==0.34.0`, `vllm-omni==0.34.0`, `torch==2.14.0`, `torchaudio==2.11.0`, `torchvision==0.29.0`, `transformers==5.22.2`,
`flashinfer-python==0.7.3`, `triton==3.8.0`, `aiohttp==3.14.5`, `numpy==2.3.5`, `soundfile==0.14.0`.

1. A fresh Python 3.12 venv (aiml03 has 3.12.3): `python3 -m venv ~/pe_voices/venv`, then `pip install vllm==0.34.0 vllm-omni==0.34.0`
   (the exact pins above come with them; `opencc-python-reimplemented` for the service).
2. aiml03 has no direct internet. The earlier method: on the work PC (room b) run `.local/voice_test/voices/_work/fwdproxy.py <port> <log>`
   (a CONNECT-only relay for port 443 chaining to the corporate proxy) plus a firewall rule for aiml03's address, and give
   **only the pip/huggingface command** the proxy through its own environment: `https_proxy=http://<room b>:<port> pip install ...`.
   `share_srv.py` (static GET/PUT) was used to stage files. Remove relay, rule and staging folder afterwards.
3. Weights: `Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign` and `Qwen/Qwen3-TTS-12Hz-1.7B-Base` from Hugging Face into
   `~/pe_voices/models/<name>` (about 4.5 GB each).
4. Copy `service.py` and `game/data/voices.json` next to each other (the service finds `./voices.json`, else `../../game/data/voices.json`).

## Start (two model servers, then the service)

Flags that mattered: `VLLM_USE_FLASHINFER_SAMPLER=0`, `CUDA_VISIBLE_DEVICES=0` (GPU0 only), `setsid nohup` so the server
survives the SSH session (and can be found and stopped by its process group), `--omni`, `--trust-remote-code`, the
`qwen3_tts.yaml` deploy config shipped in `vllm_omni/deploy/`, `enforce_eager` and per-stage `gpu_memory_utilization`
(fractions of the 48 GB card). The values below are the ones the MeetingPal deployment on aiml03 uses; the earlier
test's own values (first audio 26 ms, 8 streams at RTF 0.19) were not recorded, so tune these and measure.

```bash
cd ~/pe_voices; V=venv/lib/python3.12/site-packages/vllm_omni/deploy/qwen3_tts.yaml
export VLLM_USE_FLASHINFER_SAMPLER=0 CUDA_VISIBLE_DEVICES=0
setsid nohup venv/bin/vllm serve models/Qwen3-TTS-12Hz-1.7B-VoiceDesign --served-model-name Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign \
  --deploy-config $V --omni --trust-remote-code --host 127.0.0.1 --port 8191 \
  --stage-overrides '{"0":{"enforce_eager":true,"gpu_memory_utilization":0.115,"max_num_seqs":4},"1":{"enforce_eager":true,"gpu_memory_utilization":0.06,"max_num_seqs":4}}' > vd.log 2>&1 &
setsid nohup venv/bin/vllm serve models/Qwen3-TTS-12Hz-1.7B-Base --served-model-name Qwen/Qwen3-TTS-12Hz-1.7B-Base \
  --deploy-config $V --omni --trust-remote-code --host 127.0.0.1 --port 8192 \
  --stage-overrides '{"0":{"enforce_eager":true,"gpu_memory_utilization":0.12,"max_num_seqs":16},"1":{"enforce_eager":true,"gpu_memory_utilization":0.08,"max_num_seqs":16}}' > base.log 2>&1 &
# the service (reads the environment; PE_KEY from a file, not the command line)
PE_WARM=1 PE_HOST=0.0.0.0 PE_PORT=8190 PE_KEY="$(cat ~/pe_voices/key)" setsid nohup venv/bin/python service.py > svc.log 2>&1 &
```

Ports used by this service: **8190** service, **8191** VoiceDesign, **8192** Base. 8091 and 8092 are taken on aiml03 by
the MeetingPal voice servers, so the old test ports cannot be used. The model servers listen on 127.0.0.1 only; only the
service is reachable from the LAN. Environment variables of the service are listed at the top of `service.py`.

Test (on the server, against the running instance, then ASR read-back on the laptop from the saved clips):

```bash
venv/bin/python test_service.py --url http://127.0.0.1:8190 --key "$PE_KEY" --design --time-warm --out out
# laptop: ...\voice_pe\venv_an\Scripts\python.exe -I test_service.py --asr-dir <copy of out>   (Paraformer-zh, CER and toneless CER)
```
Delete `cache/` first if you want the cold (reference render) path measured; otherwise the "cold" rows say `disk`.

## Memory (what was seen)

One model server is about 7 to 8 GB of GPU memory (aiml03 today: MeetingPal Base 8.1 GB, VoiceDesign 7.1 GB as listed by
`nvidia-smi`, i.e. about 15 GB for the pair, the plan's "about 8 GB" per server). The pair plus zonos2 (22.7 GB) and the two
nemotron workers (5.5 GB) fit on GPU0 only with nothing else; at the time of writing GPU0 shows 43.5 of 49.1 GB used and GPU1
44.4 GB (gemma), leaving 4.9 GB and 4.1 GB. **A second pair does not fit on either GPU beside zonos2, gemma and the existing
MeetingPal pair**, which is why this was not run live. Options: share the MeetingPal pair (same models; needs their owners'
agreement and their API key, `PE_UPSTREAM_KEY`), or stop something, or use another machine (a 48 GB card holds the pair with
room for zonos2).

## Security

- Bind to `127.0.0.1` unless the game must reach it from the LAN; if you bind `0.0.0.0`, set `PE_KEY` (the service warns when
  you do not). Clients send `X-PE-Key: <secret>`; compared in constant time. `/health` stays open (liveness; it lists voice ids only).
- Pass secrets through the environment or a file, never on a command line (`ps` shows command lines; a vLLM `--api-key` on the
  command line is visible to every user on the box). If the model servers use `--api-key`, give it to the service as `PE_UPSTREAM_KEY`.
- Plain HTTP: put it on a trusted LAN only. The service logs voice, level, timing and no key; the spoken text is not logged
  (only lengths of audio and timings).
- A standing deployment on a shared GPU server needs the server owners' agreement (plan §4.11). The test run must not leave
  processes, caches, relays or firewall rules behind.
