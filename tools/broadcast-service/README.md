# Party Elephant broadcast speech service

Server side of the live commentary voices (plan [§4.9 and §4.11](../../docs/KART_BROADCAST_PLAN.md)). One small HTTP
service in front of **one** vLLM-Omni server that runs Qwen3-TTS 1.7B Base (voice clone). The game asks it to speak a line
in a catalogue voice at an excitement level and plays the PCM stream as it arrives.

Version 0.2.0 (Base only at runtime). The 16 reference clips (2 approved voices x zh/en x 4 levels) are shipped in
`refs/` and loaded at start, so there is no VoiceDesign server, no reference render and no 4 s cold start. Nobody has
listened to any output of this service.

Running now on **aiml03**: `http://172.16.6.62:8190` (LAN, checked from room b), header `X-PE-Key: <secret>`. The secret is
in `/homeTMC/m902216/pe_broadcast/service.env` (mode 0600, line `PE_KEY=...`, owner m902216); it is not in this repo.

## Measured on aiml03 (final persistent deployment, 2026-12-13, service on 127.0.0.1:8190, `test_service.py --streams 1,2,4,8 --time-warm`, 0 failures)

| streams | first byte median / max | RTF median / max | audio s per wall s |
|---|---|---|---|
| 1 | 48 / 48 ms | 0.12 / 0.12 | 8.0 |
| 2 | 58 / 64 ms | 0.20 / 0.21 | 9.8 |
| 4 | 79 / 795 ms | 0.28 / 0.44 | 10.2 |
| 8 | 772 / 1719 ms | 0.55 / 0.80 | 10.7 |

(lines of 2 to 3 s of audio, mixed voices and levels, 3 waves each). Cold vs warm: the first request of each voice/level
after the start takes 82 ms median (the 8 cold requests, max 347 ms for the very first request after a restart, which
also wakes the replicas); warm requests 77 ms median (47 to 88 ms), RTF 0.13. `/warm` of all 16 references plus 4 dummy
Base requests: 0.59 s wall. Earlier, before the redesign (MeetingPal's `enforce_eager` servers): first byte 94 ms warm,
4.1 s cold, 2 streams 0.97 s, 8 streams RTF 2.5.

Targets: first audio under 150 ms with 2 streams (58 ms, met), RTF under 1 with 8 streams (0.55 median, 0.80 worst, met,
but 8 streams still queue: the first byte of the slowest is 1.7 s), no cold start (met).

What decides the numbers (found by trying):
- CUDA graphs on (not `enforce_eager`) is the main gain: single stream RTF 0.63 to 0.13.
- Throughput does not scale with streams in one engine: the talker engine core serialises concurrent requests (about 8
  audio seconds per wall second per engine process). The deploy config `pe_hc.yaml` therefore runs **3 talker replicas and
  2 code2wav replicas on the same GPU** with `--api-server-count 2`, and **MPS** (`cuda_mps: true`, vLLM-Omni starts a
  private MPS daemon for its own processes only). Without MPS the replicas time-slice the GPU and give no gain (8 streams
  RTF max 1.05); with MPS the aggregate goes from 8 to 10.7 audio s per wall s.
- Plain `qwen3_tts.yaml` (defaults of the package, `max_num_seqs` 16, 0.2 + 0.12): first byte 52 ms, 2 streams 225 ms,
  8 streams RTF max 1.0, about 11 GB. Use it if memory is tighter than speed (see Memory).
- Startup of the replicated server takes about 12 to 15 minutes (it loads and captures graphs replica by replica), plus a few
  minutes if the compile cache is cold. Plan restarts accordingly; the service answers `/health` with `degraded` meanwhile.

## Files

| File | What |
|---|---|
| `service.py` | the service. Needs **aiohttp** (in the vLLM venv); Spoken Chinese is converted from Taiwan Traditional to Simplified with OpenCC (`tw2s`), because Qwen3-TTS pronounces Simplified more accurately: the `opencc` package if installed, else `opencc_tw2s.py` with OpenCC's dictionaries. Everything else is the standard library. Also a CLI: `python service.py render-refs ...`. |
| `refs/` | `manifest.json` and 16 reference clips `<voice>__<lang>__<level>.wav`. The manifest records per clip: voice, language, level, `ref_text`, `description_sha256` (hash of the instruction text used), seconds, seed, how it was rendered. |
| `opencc_tw2s.py`, `opencc_dicts/` | OpenCC's `tw2s` conversion in pure Python with OpenCC's own dictionaries (release ver.1.4.2, Apache-2.0, see `opencc_dicts/README.md`); same output as the OpenCC library on all 2,425 Chinese strings of the game, except that a few rare characters OpenCC maps to Extension-B glyphs are left as written. `test_opencc_tw2s.py` checks it. |
| `test_service.py` | live test (health, errors, clone mode for every voice and level, sample/seed, `/warm`, 1/2/4/8 simultaneous streams), ASR read-back, and `--selftest` against a fake model server (needs aiohttp). Client side is standard library only. |

## API

| Call | Result |
|---|---|
| `GET /health` | JSON: `status` (`ok`/`degraded`), `models{base, design}` (`design` is null without a VoiceDesign upstream), `models_ready`, `voices`, `voices_version`, `version`, `t2s`, `references{shipped, stale, missing, in_memory}`, `active_streams`, `warm`, `auth`. Needs no key. |
| `GET /voices` | JSON: the approved entries of `voices.json` (re-read when its mtime changes). |
| `POST /speak` | body `{voice, lang: "zh"\|"en", level: "calm"\|"lively"\|"shouting"\|"dramatic", text, seed?, sample?, mode?}`. Streams raw PCM s16le mono 24 kHz, chunked. Headers: `X-Sample-Rate`, `X-Voice`, `X-Audio-Format`, `X-Mode`, `X-Seed`, `X-Ref-Source` (`memory`, `shipped`, `shipped-stale`, `cache`, `rendered`, `shared`), `X-Ref-Ms`. Errors are JSON: 400 bad input, 401 key, 404 unknown or unapproved voice, 501 `mode=design` without VoiceDesign, 502 model server problem, 503 reference missing (the body says how to fix it). |
| `POST /warm` | loads every reference into memory and sends dummy requests to the Base model (so graphs, caches and replicas are hot). Body optional `{wait, render}`; 202 with progress, or 200 with the report when `wait` is true. `GET /warm` shows progress. |

References: `mode=clone` (default) clones the shipped clip with the Base model (`ref_audio` + `ref_text`). A reference
whose description in `voices.json` changed after it was rendered is still used and reported as `shipped-stale`
(`/health` `references.stale`). Render or refresh clips with a VoiceDesign server (not needed at runtime):

```bash
python service.py render-refs --vd-url http://<voicedesign>:<port> [--vd-key K] [--only pbp_hotblood] [--all-voices] [--force]
```

It writes `refs/*.wav` and updates `manifest.json`. If a clip is missing and `PE_VD_URL` points to a VoiceDesign server,
the service renders it on demand (cache dir `PE_CACHE`); otherwise the request fails with 503 and names the fix. Seed:
explicit `seed` wins; `sample:true` draws a random one; otherwise it is derived from voice, level and text.
Limits: text 1 to 400 characters (`PE_MAX_TEXT`).

Environment of the service: `PE_VOICES, PE_REFS, PE_CACHE, PE_BASE_URL` (default `http://127.0.0.1:8192`), `PE_VD_URL`
(default none), `PE_UPSTREAM_KEY`, `PE_KEY`, `PE_HOST`/`PE_PORT` (8190), `PE_WARM` (1 = warm at start, waiting for the Base
server), `PE_MAX_TEXT`, `PE_VD_CONC`, `PE_OPENCC_DIR` (default `opencc_dicts/` beside the service), `PE_ACCESS_LOG`.

## Deployment on aiml03 (as built, 2026-12-13)

Everything lives in `/homeTMC/m902216/pe_broadcast/` (user m902216, no root needed apart from stopping zonos2) and runs as two
**systemd user services**; lingering is on for the account, so they start at boot and survive logout.

| What | Where |
|---|---|
| venv | `venv/` = copy of MeetingPal's `/opt/meetingpal-tts/venv` (vLLM 0.34.0, vLLM-Omni 0.34.0, torch 2.14.0+cu130; 9.9 GB; the original was only read) |
| weights | `models/Qwen3-TTS-12Hz-1.7B-Base` (4.3 GB, copied from `/opt/meetingpal-tts/models/`) |
| service files | `service.py`, `opencc_tw2s.py`, `opencc_dicts/`, `voices.json`, `refs/`, `test_service.py` |
| key | `service.env` (0600), `PE_KEY=...`, generated on the box, never printed |
| deploy overlay | `pe_hc.yaml` (also in `venv/lib/python3.12/site-packages/vllm_omni/deploy/pe_hc.yaml`, which is the copy the unit reads because `base_config` resolves beside the overlay) |
| units | `~/.config/systemd/user/pe-broadcast-base.service` (Base server, 127.0.0.1:8192, GPU0) and `pe-broadcast.service` (the service, 0.0.0.0:8190, `EnvironmentFile=service.env`, `PE_WARM=1`) |
| logs | `base.log`, `service.log` |

`pe_hc.yaml`:

```yaml
base_config: qwen3_tts_high_concurrency_mrv2_single_gpu.yaml
cuda_mps: true
stages:
  - {stage_id: 0, num_replicas: 3, devices: "0,0,0", max_num_seqs: 8,  gpu_memory_utilization: 0.12}
  - {stage_id: 1, num_replicas: 2, devices: "0,0",   max_num_seqs: 16, gpu_memory_utilization: 0.06}
```

(`devices: "0,0,0"` is needed to put replicas on one GPU; without it replica 1 is given GPU 1 and fails with an NVML
"Invalid Argument".) The Base unit runs `python -m vllm.entrypoints.cli.main serve .../Qwen3-TTS-12Hz-1.7B-Base
--served-model-name Qwen/Qwen3-TTS-12Hz-1.7B-Base --deploy-config .../deploy/pe_hc.yaml --omni --trust-remote-code
--host 127.0.0.1 --port 8192 --api-server-count 2 --stage-init-timeout 1800 --init-timeout 2400` with
`HF_HUB_OFFLINE=1 CUDA_VISIBLE_DEVICES=0 VLLM_USE_FLASHINFER_SAMPLER=0`, `Restart=always`.

Ports: **8190** service (LAN; reachable from room b without any firewall change), **8192** Base (loopback). 8091/8092 belong to
MeetingPal. No iptables rule was added.

Operate (as m902216 on aiml03):

```bash
systemctl --user status pe-broadcast-base pe-broadcast
systemctl --user restart pe-broadcast          # service only, seconds
systemctl --user restart pe-broadcast-base     # model server: 12 to 15 min until ready; also restart the service afterwards (it re-warms)
journalctl --user -u pe-broadcast -n 50 ; tail -f ~/pe_broadcast/base.log
curl -s http://127.0.0.1:8190/health
cd ~/pe_broadcast && set -a && . ./service.env && set +a && venv/bin/python test_service.py --url http://127.0.0.1:8190 --streams 1,2,4,8 --time-warm --out out
```

Updating the service: copy the new `service.py` (and `refs/`, `voices.json`) into `~/pe_broadcast/`, then
`systemctl --user restart pe-broadcast`. Rotating the key: write a new `PE_KEY=` line in `service.env` (keep mode 0600), restart the
service, give the game the new value.

Undo (everything):

```bash
systemctl --user disable --now pe-broadcast pe-broadcast-base
rm ~/.config/systemd/user/pe-broadcast.service ~/.config/systemd/user/pe-broadcast-base.service
systemctl --user daemon-reload
rm -rf ~/pe_broadcast                      # 14 GB: venv, weights, refs, key
# zonos2 was stopped for this (it needs about 23 GB on GPU0, so stop the units first):
sudo systemctl start training-zonos2-active.service
```

## Memory and neighbours

GPU0 (RTX 6000 Ada, 49 140 MiB): 47 868 MiB used with everything running. My server is about 27 GB of that (three talker
replicas about 6.3 GB each, two code2wav replicas 4 GB each; each replica is a separate process with its own CUDA context),
MeetingPal's Base and VoiceDesign pair about 15 GB, two nemotron workers 2.8 GB each. About 1.3 GB is free, so **nothing else
fits on GPU0 now, and zonos2 (about 23 GB) cannot run beside this**. The smaller `qwen3_tts.yaml` setup (about 11 GB) would
leave room for neither zonos2 either. GPU1 holds gemma4:31b (41.8 GB) and nemotron, untouched. MeetingPal's units and gemma
were not changed (units active, process ids and memory as before); GPU utilisation stayed 0 % outside the tests. zonos2 was
stopped on purpose (see the changes log); `training-zonos2-active.service` is enabled with `Restart=always`, so a **reboot
would start it again and it would race this service for GPU0**; disable it if the user wants to keep the speech service up
across reboots.

## Install from scratch (what was done)

1. On the box: `mkdir ~/pe_broadcast; cp -a /opt/meetingpal-tts/venv ~/pe_broadcast/venv` (the venv's shebangs are
   rewritten only if you call `venv/bin/python`, which is what the units do), copy the Base model folder to `models/`.
   aiml03 has no internet, so nothing was installed with pip.
2. Upload `service.py`, `opencc_tw2s.py`, `opencc_dicts/`, `voices.json`, `refs/`, `test_service.py`; write `pe_hc.yaml` into the venv's
   `vllm_omni/deploy/` and copy it to `~/pe_broadcast/pe_hc.yaml`.
3. Generate `service.env` (`umask 077; echo PE_KEY=$(python -c 'import secrets;print(secrets.token_urlsafe(32))') > service.env`).
4. Write the two unit files, `systemctl --user daemon-reload; systemctl --user enable --now pe-broadcast-base pe-broadcast`;
   `loginctl enable-linger $USER` (already on).
5. Wait for `/health` to say `models_ready: true`, then run the test.

## Security

- The service binds 0.0.0.0; `X-PE-Key` is required for everything except `/health` (constant-time compare). The key sits
  only in `service.env` (0600). Plain HTTP: trusted LAN only. Spoken text is not logged.
- Pass secrets through the environment or a file, never on a command line. If a model server uses `--api-key`, give it to the
  service as `PE_UPSTREAM_KEY`.
- A standing deployment on a shared GPU server needs the server owner's agreement (plan §4.11); the user owns aiml03 and
  approved it.
