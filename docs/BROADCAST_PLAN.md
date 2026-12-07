# Live Broadcast 現場轉播: plan (nothing built yet)

Status: **plan only**. It grows the racing plan's commentator ([RACING_PLAN.md](RACING_PLAN.md) §15) into a broadcast
layer for the **whole game**: two hosts who talk from the moment the TV screen opens until the last podium, plus a
reacting crowd. Numbers quoted here come from the voice and language-model tests of December 2026 (clips and reports
under `.local/voice_test/`, not in the repository). Nobody has listened to the live-chain audio yet.

## 1. The idea in one paragraph

The party should feel like a live sports show on TV. Two hosts greet the room before anyone joins, welcome each
player by name, call the action in every minigame, fill quiet stretches with strategy talk, running jokes and
callbacks, and carry the winner and podium moments. A crowd cheers, gasps and boos with the action. The hosts' lines
are **written live** by a language model from facts the game supplies, and **spoken live** by a streaming speech
model, both on a GPU server on the local network. When that server is not reachable the game falls back to
pre-rendered lines and keeps the crowd, so the party never depends on it.

## 2. What was measured

| Piece | Result | Where |
|---|---|---|
| Speech: VoxCPM2, streaming | first audio 130 ms after text, RTF 0.77, about 3 streams per GPU, 6.6 GB | aiml03 (RTX 6000 Ada) |
| Text: Qwen3-4B | first clause 0.31 s, full line 0.75 s; facts correct on 70% of lines, 49% pass every check | aiml03 |
| Event to first audio (Qwen3-4B, then VoxCPM2) | median 0.45 s, p95 0.55 s | aiml03, beside its other services |
| Text: diffusiongemma | 1.15 s per line, no streaming, facts 95%, often garbled | dgx02 |
| Text: gemma4:31b | 2.2 s per line, fluent, facts 83% (12 lines) | aiml03, another team's service |
| Either model on the game laptop | 2.8 to 4.1 s per line, speech RTF 2.1 to 2.3 | Radeon 8060S; **not usable live** |

Not yet tested: a streaming text server (vLLM or llama.cpp), a larger writer model for banter, long banter lines in
VoxCPM2, two alternating voices in one stream, ASR on live-chain audio, any listening. VoxCPM2 rushed and
mispronounced short shouted name lines (18% toneless error) in the earlier test.

## 3. The hosts

- **Play-by-play host** (lead voice): calls what is happening now. Fast, short lines, rising intensity.
- **Colour host** (second voice): reacts, explains, jokes, remembers. Longer, calmer lines.
- Fixed personas with names, a catchphrase or two each, and a relationship (friendly teasing). Written once in the
  system prompt, in both languages. **One language per game**, decided by the lobby language, as in the racing plan.
- Voices: two synthetic reference voices (no real person is cloned). Subtitles on the TV for every spoken line, with
  the speaker's name, so a mispronounced name is still readable.
- Family-friendly at all times; the tone is warm. The hosts tease, they never mock.

## 4. Three layers of talk

| Layer | Examples | Deadline | Model |
|---|---|---|---|
| **A. Play-by-play** | overtake, crash, balloon pop, trapdoor drop, last-second save | first audio within about 0.5 s of the event | Qwen3-4B (tested) |
| **B. Banter** | greetings, welcome a player, strategy tips, misfortune recaps, jokes, hand-offs between hosts | written 3 to 10 s ahead and queued | a larger writer model (to be tested) |
| **C. Research** | local Christmas news, weather, the date, this group's history | minutes, before and during the lobby | web search plus a summariser |

Layer B is the bulk of the airtime and is not latency-critical: the director asks for the next exchange while the
current one is still being spoken. Layer A interrupts it.

## 5. The director (in the game, on the laptop)

A small state machine in the TV game decides what is said and when. No model decides timing.

- **Priority**: A over B. A significant event cuts banter at the next clause boundary, with a short interruption
  phrase from a pre-rendered set ("等等！", "Hold on!") so the cut sounds intended.
- **Staleness**: every requested line carries the game tick it was written for. A layer-A line that would start more
  than about 1.5 s after its event is dropped. Lines are never queued behind each other in layer A.
- **Excitement level** (0 to 1): computed from the sims (gaps closing, lead changes, time left, eliminations). It
  picks the tone tag sent to the speech model, the layer mix (high excitement means only A) and the crowd level.
- **Dead air**: after about 4 s of silence with nothing significant, the director requests banter. A short silence
  is fine; constant talk is tiring, so a talk budget caps speech at roughly 60 to 70% of the time.
- **Memory**: a rolling list of topics, jokes and facts already used in this party, sent with every banter request
  and enforced by the validator (no repeated joke, no repeated fact within a set time).
- **Turn-taking**: banter is requested as a 2 to 4 line exchange with speaker labels; each line is spoken by its
  host's voice. A layer-A line is always the play-by-play host, optionally followed by a one-clause reaction from the
  colour host.
- **Never blocks the game**: speech is decoration. Round timers, countdowns and results never wait for a line.

## 6. Moments

| Moment | What the hosts do | Facts they get |
|---|---|---|
| TV screen open, nobody joined | greet the room, the date and place, a piece of Christmas news, what tonight's games are, how to join | research sheet, lobby settings, join instructions |
| A player joins | welcome by name; a line on their record if they have one; a gentle remark on the name or avatar | name, avatar style (cute/cool/evil), player history |
| Lobby fills up | rivalries from history, predictions, a countdown to the first game | roster, history, round list |
| Before a minigame | what the game is, who is good at it, one thing to watch | rules summary, history, standings |
| During, significant action | play-by-play (layer A) | event feed |
| During, quiet | a strategy one player could use now, a recap of someone's recent bad luck, a running joke | "story so far" per player, standings |
| Round result | winner call, a surprise or comeback, the standings change | results, deltas |
| Gift mode (white elephant) | announce the picker, react to steals, tease the stolen-from player gently | gift-mode state |
| Final podium | third, second, first with a build-up; a closing thank-you and sign-off | final standings, the night's highlights list |

## 7. What the game must supply

1. **Event feed** from every sim (the four current minigames, then Jingle Rally and Jingle Pop): typed events with
   tick, actors, before/after positions, items and place, plus a significance score so the director can filter.
   **Values in the lobby language** (Chinese item and place names for zh-TW): English values leaked into 4B lines.
2. **Story so far** per player: a few maintained facts ("was first, hit twice in the last lap, now fifth"), updated
   by the game, not by a model.
3. **Highlights list** for the night: the director records the biggest moments for the podium talk.
4. **Player history store** on the laptop (new): per player name, games played, wins, podiums, best results,
   favourite avatar, last seen. Local file only. Names match exactly; a host-menu button clears the history.
5. **Research sheet** (layer C): built on the laptop, which has the internet link (the GPU server has none).
   - Location: a city set once by the host in the menu (default from the OS region; no GPS, no IP lookup needed).
   - Web search for a handful of light seasonal topics for that place and date; a summariser turns the results into
     6 to 10 short, sourced facts. **Player names are never sent to a search engine or any outside service.**
   - A tone filter drops anything about deaths, disasters, crime, politics or illness. With no internet the sheet
     holds only the date, the season and evergreen trivia shipped with the game.

## 8. Writing and checking lines

- **Prompts**: one system prompt per host persona and language, a compact JSON of facts, the memory list, the line
  budget (layer A: 8 to 15 words; layer B: up to about 25 words per line).
- **Validator** (code, on the laptop, before anything is spoken):
  - names only from the roster, written exactly;
  - no Latin letters or digits in zh-TW lines (and the reverse rule in English);
  - length in budget; no pronoun where the actor is unclear;
  - claim words (crash, win, steal, drift, finish, ...) must be backed by an event; items and places only from the
    facts; actor and target not swapped;
  - a blocklist for unkind words; no joke repeated from memory.
- **On failure**: layer A falls back to a pre-rendered or template line for that event type. Layer B drops the line
  and asks again; banter is never time-critical.
- **Name and avatar jokes** (the riskiest part): gentle only. Allowed: rhymes, puns on the sound, compliments,
  playful predictions. Not allowed: appearance, age, body, family, ethnicity, anything about the meaning of a real
  name that could sting. A host-menu switch "Hosts joke about names" (default on, recommended to decide) and a
  per-player mute for teasing.
- **Simple events keep templates**: start, finish, countdowns and the winner call are too important to risk; they
  use checked template lines with the name filled in. The model handles the nuanced and the conversational.

## 9. Speech

- VoxCPM2 streaming on the GPU server: each host is one voice; lines are sent clause by clause so audio starts while
  the rest is still being written. Budget: at most 2 streams in normal use, 3 at a peak.
- The laptop plays the stream, shows the subtitle and mixes it over game audio (music and crowd duck under speech).
- **Pre-rendered set** (ships with the game, both languages): interruption phrases, laughs and reactions for each
  host, the template lines, and the full fallback bank from the racing plan. These also cover the first seconds
  after a server hiccup.
- Name pronunciation: a name's first spoken use is checked by an ASR round trip in the lobby; a host can correct a
  name's reading (zhuyin or a spelled-out hint) in the host menu.

## 10. The crowd

Runs on the laptop in Godot. No model, no server; it works even in fallback mode.

- **Bed**: two or three looping crowd layers (murmur, lively, roaring) cross-faded by the excitement level.
- **One-shots**: cheer, big roar, gasp, "ooh", laugh, groan, playful boo, applause, countdown chant. Several takes
  of each, chosen at random, never the same take twice in a row.
- **Triggers** come from the event feed (overtake, crash, pop, steal, elimination, photo finish, podium steps) and
  from the hosts (a laugh after a joke line, on a tag the writer adds).
- **Boos** are for villain moments (a sneaky item, a gift steal), not for a player who is losing.
- **Mix**: the crowd ducks under speech and swells in the gaps; a limiter keeps the TV comfortable. A volume slider
  and an off switch in the host menu.
- **Samples**: recorded crowd sounds under a licence that allows redistribution, listed in [AUDIO.md](AUDIO.md).

## 11. Where it runs

| Part | Host |
|---|---|
| Director, validator, event feeds, history, research, crowd, mixing, subtitles | the game laptop |
| Layer-A text model (Qwen3-4B) and VoxCPM2 | a GPU server on the LAN (tested: aiml03) |
| Banter writer | the same server if it fits; to be decided by the test in §13 |

- A small **broadcast service** on the server exposes two calls: write lines (streams text) and speak (streams
  audio). The game finds it through a configured address; nothing else on the server is touched.
- The laptop needs a LAN link to the server **and** runs the phones' hotspot. Research also needs an internet
  uplink. Which adapter does which must be worked out ([NETWORK.md](NETWORK.md)).
- **Modes**, chosen automatically at start and re-checked during play:
  1. **Full**: server reachable. Live hosts and crowd.
  2. **Fallback**: no server. Pre-rendered lines (racing plan §15 behaviour) and the crowd.
  3. **Crowd only** or **off**: host-menu choices.
- The server's GPU is shared with other teams' services. A party would hold roughly 7 to 14 GB for speech plus the
  text models for hours; that needs their owners' agreement before it is relied on.

### Model endpoints (own settings, independent of Rushiamy)

Banter and research may use hosted models (Claude Haiku 5.5 and gpt-6-luna are being evaluated) as well as the local
GPU server. Party Elephant keeps **its own** configuration for each, in its own settings file; it never reads
another program's settings while running.

- **Three endpoint slots**, each with its own address (HTTPS, or local HTTP), model name, reasoning setting and API key:
  an Anthropic Messages endpoint, an OpenAI Responses endpoint, and the GPU server (text and speech). Each slot has
  a Test button and its own on/off switch, and the host menu chooses which slot writes banter and which does research.
- **Keys** are stored encrypted for the current Windows user (DPAPI), shown only as set/not set, never logged,
  never written into the installer, the repository or any report.
- **Seeding only**: a one-time **Import from Rushiamy** button in the host menu copies the endpoints, model names and
  keys that Rushiamy has configured (`%APPDATA%\Rushiamy\openai-model.json`) into Party Elephant's own settings,
  re-encrypting the keys. After the import the two programs are independent: editing either one changes nothing in
  the other, and Party Elephant works the same if Rushiamy is not installed. Nothing is imported unless the host
  presses the button.
- **What is sent**: banter requests carry the facts sheet (player names are needed there, so a hosted slot sends
  names to that provider; the host is fine with this, so a hosted slot is used if the evaluation shows it is the best choice);
  research requests carry only the place, the date and the topic, never a name.

## 12. Changes to existing plans and code

- [RACING_PLAN.md](RACING_PLAN.md) §15: in Full mode there are no lobby-rendered name lines, so the "postpone racing
  until its lines are ready" rule applies only in Fallback mode.
- `PartyElephant.Core`: an event feed interface for sims; the four current sims emit events.
- `game/`: director, broadcast client, subtitle strip, crowd mixer, host-menu settings.
- `PartyElephant.Server`: player history store, research job, settings.
- New: the broadcast service for the GPU server (outside the game installer).

## 13. Build order

1. **Listening test** of what exists: the phase-2 VoxCPM2 clips and a few live-chain lines, by a person. Stop here
   if the voice is not good enough.
2. **Banter test**: candidate writer models on 20 banter situations (greeting, join, quiet stretch, podium); judge
   humour, kindness, grounding and repetition; pick the writer. Also test a streaming text server.
3. **Crowd** in one minigame (Bumper Bash): bed, one-shots, ducking. Useful on its own.
4. **Event feed and director** in the same minigame, speaking template lines only (Fallback mode end to end).
5. **Broadcast service** on the server; layer A live in that minigame, with the validator and fallback.
6. **Banter, lobby and podium moments**; the history store; memory.
7. **Research sheet** with web search and the tone filter.
8. Remaining minigames, gift mode, English, tuning of the talk budget with real players.

## 14. Risks

| Risk | Handling |
|---|---|
| A wrong or unkind line is spoken to a room of guests | validator, gentle-only rules, templates for key moments, switches in the host menu |
| The voice sounds rushed or wrong, especially on names | listening test first; subtitles; name check in the lobby; host can correct a reading |
| Server or LAN link fails mid-party | automatic drop to Fallback mode; the game never waits for speech |
| Talk becomes tiring or repetitive over a long party | talk budget, memory list, silence allowed, volume and off switches |
| Shared GPU is busy with other teams' work | agreement beforehand; mode check at start; Fallback |
| Hosts say something false about a player's record | facts come only from the history store and are checked |
| Search results bring in grim or false news | tone filter, sourced facts only, evergreen trivia when in doubt |
| Privacy | history is local; names never leave the LAN; clear-history button |

## 15. Decisions to make (recommendations first)

1. **Layer-A model**: Qwen3-4B on the GPU server (recommended; tested).
2. **Banter writer**: decide after the banter test; a larger Qwen-class model on the same server is the expected
   pick, with Qwen3-4B as the floor.
3. **Name and avatar jokes**: on by default with gentle-only rules and a host switch (recommended), or off by
   default.
4. **Player history**: kept on the laptop by exact name with a clear button (recommended), or no history.
5. **Boos**: villain moments only (recommended).
6. **Location for research**: set by the host in the menu (recommended), not detected.
7. **Without the server**: Fallback mode with pre-rendered lines and the crowd (recommended), so the installer still
   ships a complete game.
8. **Hosted model endpoints**: configured separately in Party Elephant's own settings (address, model, key per slot),
   with a one-time import from Rushiamy for seeding only (recommended). Sending player names to a hosted model is
   accepted (decided), so the banter and research writers are chosen on quality, latency and cost from the
   evaluation, local or hosted.
