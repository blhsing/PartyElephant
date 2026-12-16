# TV broadcast streaming: plan (not built)

## Context
The online service's TV broadcast view is rendered in the viewer's browser with WebGL (`web/play/js/tv/`). Devices with weak GPUs (old laptops, office PCs
with basic graphics, low-end phones) can't render it smoothly even at the Basic level. For them, stream the real Godot TV broadcast as video: rendered once
on a company GPU and watched by any number of viewers. The browser-rendered view stays the default, and the stream is a fallback or an opt-in.

## Findings
- **GPU:** one shared broadcast is rendered once, whatever the viewer count. Godot TV in spectator mode at 1080p30 takes about 3–5 GB of VRAM and about 25–35 %
  of one RTX 6000 Ada. NVENC encoding (1080p, 720p and 480p renditions) runs on the dedicated encoder. **Host: aiml03 GPU1**, or dgx01 or dgx02 (GB10 has
  NVENC); about a third of one GPU.
- **No internet from the GPU tiers:** aiml03, dgx01 and dgx02 all get 403 from squid `192.9.200.25:3128` and 407 (proxy auth) from Skyhigh
  `192.9.200.22:9090`; HTTPS fails through both (tested 2026-12-16). **aiservices** reaches the internet through Skyhigh with no auth, and room b has
  internet.
- **OCI** (`217.142.228.117`, our VM, the DeskFerry Go relay as `deskferry-relay.service`, HTTP on TCP 80, no TLS) can serve UDP once OCI's security list and
  the VM firewall allow it. Free egress is about 10 TB a month.
- **Mixed content:** browsers load the game over HTTPS (Azure), so signalling to OCI's plain-HTTP port is blocked. WebRTC media itself is DTLS-SRTP over UDP
  and needs no certificate, so **signalling goes through the HTTPS service (Azure / tunnel), and only media flows to OCI**.

## Architecture
```
GPU tier (aiml03 GPU1)                         aiservices                         OCI VM (217.142.228.117)              viewers
Godot TV --spectate (Xvfb, Vulkan) ──► ffmpeg NVENC H.264 ──HTTP (LAN)──► PartyElephantOnline ──WS or POST/GET via Skyhigh──► pe-sfu (Go, pion)  ──WebRTC UDP──► browsers
   connects to the online service as a TV client       (stream ingest relay)        (dual channel, DeskFerry style)   + TURN (coturn)       (signalling via HTTPS
   (/online/ws?role=tv, the same feed)                                                                                                       /PartyElephant/api/online/stream/*)
```
1. **Render:** the Godot TV app gets a `--spectate=<online url>` mode. It joins the online service as a TV client and renders the broadcast exactly like the
   party TV: cameras, highlights, replays, HUD, commentary audio. It runs on aiml03 GPU1 under the existing Xvfb setup (`.local/aiml` server: per-job display,
   port mapping), as a long-lived job.
2. **Capture and encode:** ffmpeg (static Linux build, staged like the other tools) grabs the Xvfb display (`x11grab`) plus a PulseAudio null sink for
   commentary and crowd. It encodes H.264 with NVENC (low-latency preset; 1080p 4.5 Mbps, 720p 2.5, 480p 1.2; 2 s GOP) and Opus audio. The output is RTP or
   fragmented MP4 over plain HTTP to aiservices (LAN).
3. **Relay out:** the online service on aiservices gains a stream relay. It forwards the media bytes to OCI through Skyhigh using DeskFerry's two transports
   (`C:\source\DeskFerry`):
   - **WebSocket**, the primary: one upstream socket;
   - **POST and GET dual channel**, the fallback when the proxy blocks WebSocket upgrades: chunked POST uploads plus a long-poll GET for control. This reuses
     DeskFerry's Go relay framing if it fits.
   Bandwidth: 8 Mbps total out of the company.
4. **Fan out:** `pe-sfu` on OCI is a small Go service using **pion**: it ingests the stream, keeps the renditions, and sends WebRTC to viewers (simulcast;
   each viewer gets the rendition that suits their bandwidth), with **coturn** on OCI (UDP/TCP 3478, TCP 443 relay) for viewers behind strict networks. Opened
   ports: UDP 3478, a UDP range such as 50000–50999 for media, and TCP 3478. It runs as a systemd service beside `deskferry-relay`.
5. **Signalling:** the browser asks `POST /PartyElephant/api/online/stream/offer` (HTTPS; the online service through the tunnel). The online service relays the
   SDP to `pe-sfu` over the same outbound channel and returns the answer. ICE candidates point at OCI's public IP and TURN.
6. **Watch:** in the TV view, `<video>` plays the WebRTC stream with a "Live video" badge.
   - **Automatic:** when WebGL stays under about 20 fps at Basic for 10 s, or WebGL is missing, the view offers the stream (automatic if the admin
     enables "auto stream fallback").
   - **Manual:** a toggle in the TV view's graphics settings.
   - Phones playing the games never use the stream.
7. **Intranet viewers:** the same signalling via aiservices. Media still from OCI (simplest), or a LAN SFU on aiservices later if internal traffic matters.
8. **Admin:**
   - **Controls:** the admin UI gets a Stream panel with on or off, rendition caps, auto-fallback, viewer count, encoder and relay health, and GPU usage.
   - **Defaults:** the stream is off by default, and it starts and stops the Godot job on aiml03 on demand. It's off when nobody watches the stream for 5
     minutes, so the GPU is only used while needed.

## Latency and quality
- **Glass-to-glass:** about 0.4–0.8 s (render, encode, LAN, Skyhigh to OCI, then WebRTC). Fine for watching; not used for playing.
- **Fallback chain:** WebRTC over UDP, then TURN over TCP, then low-latency HLS segments served by `pe-sfu` over HTTPS through the Azure front (about 3 s).

## Work items
1. **Godot spectator mode:** `--spectate=<url>` connecting as `role=tv` and driving the existing broadcast views from the online feed. Needs a TV-side client
   for the online protocol: `game/src/Net/`, `MinigameHost`.
2. **Encoder job on the `.local/aiml` render server:** a long-running job type `stream` with Xvfb, Godot, ffmpeg (NVENC), a PulseAudio sink and a health
   endpoint.
3. **Stream relay** in `PartyElephant.Online` (`Stream/`): LAN ingest, the WebSocket or POST/GET dual-channel uplink to OCI via Skyhigh, plus the signalling
   relay and API.
4. **`pe-sfu`** (Go, pion) plus coturn on OCI: deploy over SSH through the proxy (DeskFerry README "Deploy Go Relay On OCI"), add systemd units and open the
   OCI security-list and firewalld ports.
5. **TV view:** the WebRTC player, the fallback logic and the graphics-settings toggle.
6. **Admin Stream panel**, plus on-demand start and stop of the encoder job.

## Dependencies and risks
- The OCI VM's shape and RAM are unknown; check before building. A pion SFU for about 50 viewers needs under 1 vCPU and 512 MB.
- Skyhigh's policy on long uploads (about 8 Mbps sustained) and on WebSocket; the dual channel covers WebSocket blocking.
- Opening UDP ports on OCI (the user's tenancy).
- Godot on aiml03 runs on GPU0 only under Xvfb (GPU1 can't display through Xvfb today). Re-check, or use a dgx box (both GPUs headless-render fine there).
- Effort: about 1.5–2 days after the online service is live.

## Verification
- Local: the encoder job, the relay, a `pe-sfu` test instance and a browser on the intranet.
- Through Skyhigh to OCI from aiservices: measure throughput and stability over 1 h.
- Viewers on home Wi-Fi, 4G and the office network; glass-to-glass latency; rendition switching; TURN fallback; HLS fallback.
- The auto-fallback kicks in on a throttled-GPU browser; the admin panel starts and stops the job, and the GPU is freed afterwards.
