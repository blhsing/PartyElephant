# Broadcast highlight layer

Live TV-style highlights for Jingle Rally; written so Jingle Pop (balloon battle) can reuse it.

## What it does

- **Director** (`HighlightDirector`): events come in as `HlEvent` (kind, actor, other, place, value, time). Each kind has a priority, a cooldown, a shot length and a list of camera rigs (`HlTable`). A shot is at least 1.5 s (0.8 s for urgent ones); a higher-priority event preempts only after the minimum, or earlier when it outranks by 12. The bar rises with busy stretches (`min(36 + 7 * shots in 15 s, 68)`), priority 80 or more always passes. Events that cannot take the main picture but are strong enough go to the corner inset (3.6 s).
- **Camera rigs** (`CamRigs.Compute`, pure functions): chase, battle (two karts), orbit, helicopter, trackside rails (`RailSet`, built from track data, outside bends), onboard, crane/flyby, long lens (big air), low tight, item launch, finish (photo finish). Fixed rigs are keep-off/leash limited so a fast kart never leaves the frame or sits inside the camera.
- **Replay** (`ReplayBuffer`, `ReplayDirector`): 20 s ring buffer (30 fps max, interpolated). A clip is cut after the event tail has been recorded; the best 8 clips by priority are kept. A replay plays at 1x from a different camera than the live shot (close calls only: 0.35x around the peak); priority 80 or more gets a second angle. Entry and exit use a snowflake plus ribbon wipe. Only strong moments are replayed (per-kind thresholds about 72-76) so the broadcast stays mostly live. Queue max 3, gap 22 s (8 s for priority 85 or more, 1 s for 95 or more), skipped when outranked by 20 after 35 % of the clip, or by a priority 95 event. The sim never waits.
- **Rendering**: world on 3D layer 1, live karts, shadows and effects on layer 2, replay kart copies and particles on layer 4. The main camera culls 1+2 live or 1+4 replay; the corner inset (SubViewport 448x252, always 1+2) shows the live race while a replay runs.
- **Graphics** (`HighlightOverlay`): REPLAY stamp with kind, name and speed, event bug, lower thirds (leader change, last lap lead change, finish), PiP frame with LIVE tag, speed lines, lens flare, standings tower highlight for the karts in a replay. Text in zh-TW and en (`mgScenes.hl`).
- **Reel**: before the results, the three best moments (3 s apart at least, one per kart and kind, best last) play again with a card (slow motion only for close calls, as in live replays). It starts 1.4 s after the finish; `IMinigame.ExtraFinaleSeconds` (11 s for Rally) lengthens the finale accordingly.
- **Commentary** (Core `Director`): `ReplayStarted(kind, player)` makes the play-by-play host call the replay, then the colour host reviews it (`*.review.<kind>`; waits up to 6 s for a free slot, dropped when stale). Live calls that are not big are dropped while a replay runs; no banter during replay. Crowd: rows `replay` and `replaypeak`.


## Good plays (hosts react to good use of items and talents)

- **Judge** (Core `PlayJudge`, fed by the TV's `FrameFeed` each frame with the new events and every kart's position, heading, place and balloons from the frame's `k` array): keys on event kinds and fields, never on a fixed item list. Plays: `far` (an item pop from 25 m or more, shot within 3 s of the use), `leader` (an item pop on the kart in first place), `finish` (an item takes the last balloon), `multi` (one item pops two or more at once), `save` (a guard item used within 3 s blocks a hit: `block`/`shield`), `reflect` (a Mirror Star bounce, more if it pops the thrower), `talent` (a talent followed within 4 s by a pop, a steal or an overtake), `ram` (a boost item followed within 2.5 s by a steal), `escape` (a chaser within 12 m behind at the use is 22 m or more away 3 s later, the user unhurt), and `waste` (a thrown item, matched by name: snowball, robin, cannon, fruitcake, firecracker, that involved nobody within 6 s). A plain close hit is not a play: only scores of 0.5 or more are called. The item behind an item pop is the attacker's latest use whose id fits the cause (so a Triple Snowball counts as a snowball), else the cause's own item. Item and talent ids come from `PlayJudge.ItemIds/TalentIds` (Pop: `PopItems.Names`, `PopTalents.Ids`); **Rally talents** only need to emit `talent` (p, v = index) and be listed in `TalentIds("rally")`, their payoff being an `overtake` or a `steal`. Names: the TV's `mgScenes.<game>.item|talent.<id>` strings, else `PlayNames`.
- **Hosts** (Core `Director`): a play is the event `play.<kind>` (significance = score, `Item` = the spoken name). The play-by-play host calls it at once (`*.play.<kind>`, `{name}` and `{item}`; lines that name the item are preferred, the others are for an unknown item), and it replaces the plain calls of the same moment for the players involved (the pop, steal, block). At most one play call per 8 s (3 s for a big one); a skipped play leaves the plain calls alone. Half the time the colour host follows with a short review (`*.review.play.<kind>`, 1.4 s later, dropped after 1.5 s more, never during a replay, within the talk budget). A waste is never called: the colour host may tease it lightly (40 %, once per 45 s, only in a calm moment, the crowd laughs). The no-repeat rule (`PickFresh`) covers all of them.
- **Writer**: `StoryTracker` keeps the plays; a player's story says the best play of the round, the facts carry `clever_plays_this_round` while a round is played and the night's highlights include the best plays. Plays back the `hit` (and `fall`, `steal`) evidence for claims.
- The log has one `play <kind> <name> item=… other=… score=…` line per judged play.

## Decisions

- Split screen has no replays, inset or reel (policy: players need their own view).
- Slow motion exists only in replays; the live picture gets FOV and shake kicks, not time scaling.
- Highlights are off in practice and with `--hl-off`.

## Frame time

Measured with `--hl-stats`, 60 Hz vsync, window 1600x900, `--autoplay-humans=0`: 12 and 36 karts with the layer on: avg 16.7 ms, worst 16.7 to 18 ms, 290 to 365 draws, 145 k to 295 k primitives (the higher end during a replay: world plus the corner inset). The layer off at 36 karts: 291 to 337 draws, about 148 k primitives. So a replay roughly doubles primitives (the inset), still inside the vsync budget on this machine.

## Plugging in Jingle Pop

1. Map sim events to `HlEvent` (kinds `Pop`, `Elim`, `Steal`, `ItemUse`, `ItemHit`, `BigHit`, `Fall` already exist with priorities and templates).
2. Each frame call `ReplayDirector.Record` with an `HlKartState` per participant (pos, heading, speed, state flags).
3. Provide a `RailSet` (arena rails or fixed rigs) and `RigIn` data (track tangent, arena centre) to `CamRigs`.
4. Create replay kart copies on layer 4 plus the cull masks as in `RallyView.Highlights.cs` (`HlBuildReplayKarts`, `HlReplayCamera`), and the inset SubViewport.
5. Add `HighlightOverlay` to the view (ZIndex above name tags) and feed it each frame.
6. Call `BroadcastController.ReplayStarted/ReplayPeak/ReplayEnded` (see `BroadcastController.Highlights.cs`). Review templates for pop and steal exist (zh-TW and en).
7. Override `ExtraFinaleSeconds` if the reel should play before the results.
8. Decide the split-screen policy for Pop (the arena is one shared camera, so the layer can run there).

## Not verified

Audio, speech and the crowd were not heard; hosts are tested through unit tests only. The sim has no items, shortcuts or balloons yet, so those shots were only exercised through `--hl-force`.
