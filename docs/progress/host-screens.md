# Progress — host screens (TV UI)

Owner files: `game/src/Screens/**`, `game/src/Ui/**`, `game/assets/ui/**`, `game/i18n/**`, `assets-src/ui/**`,
this file. Everything registers through the spine (`[Screen(ScreenKeys.X)]`, priority 100) and replaces the debug
screens; `--screens=debug` brings those back for comparison.

## Done

UI kit (`game/src/Ui`, namespace `PartyElephant.Game.Ui`), all resolution-independent (SDF shader + vector drawing),
so it stays crisp at 4K:

- `Pal` (palette + 36 player slots: colour, tone pattern, marker shape, text colour), `Players` (slot = join order),
  `Fonts` (Fredoka + jf open 粉圓 fallback: Body / Bold / Black / Spaced), `Kit` (labels, boxes, pop / punch tweens,
  texture + shader cache, avatar-id fallback for bots), `PeTheme` (Godot `Theme`: fonts, LineEdit, scroll bars, tooltips).
- `PanelBox` — the gift-box panel (shader `assets/ui/shaders/panel.gdshader`: rounded box, ink border, inner ring,
  wrapping-paper patterns dots / stripes / diamonds / sparkles / snow, soft shadow, candy underside + gloss, sticker
  edge, dim) with ribbon title tab, corner ornaments, ribbon band; presets Cream / Night / Chip / Ticket.
- `CandyButton` (hover / press / focus / disabled, 8 kinds), `CandyToggle`, `CandySlider`, `Stepper`, segmented choice,
  `Modal` (confirm dialogs), `Icon` (40 vector glyphs), `Bubble` (bauble badge), `SlotMarker` (6 shapes + number),
  `MinigameBadge` (4 drawn badges), `ControlsArt` (animated phone pictograms for the 4 control schemes).
- `PlayerCard` + `RosterGrid` (best-fit grid 1–36, join pop), `ReadyList`, `RankRow` + `RankBoard`, `GiftFrame`
  (polaroid: photo / wrapped / awaiting photo / robbed), `Avatar3D` (glb + toon + outline shaders, animations).
- `Backdrop` (shader `backdrop.gdshader`: gradient, bokeh, sparkle pattern, vignette, stage glow + 3 snow layers),
  `Garland` (pine, bows, baubles, twinkling lights), `Snowdrift`, `ToyTitle` (toy letters), `Fx` (confetti burst /
  rain, sparkles, puffs, shake).
- Blender sprites `game/assets/ui/props/*.png` (512 px, toon + ink + white sticker edge; script
  `assets-src/ui/build_props.py`): 8 gift boxes, 4 bows, 6 baubles, candy cane, holly, star, bell, tree, snowman.

Screens (`game/src/Screens`, namespace `PartyElephant.Game.Screens`):

| Key | Class | What |
|---|---|---|
| `lobby` | `LobbyScreen` | logo, join tickets (Wi-Fi name, password, address, room code), roster 1–36, internet chip, set-up summary, Start, Settings / Network / Host menu, dev bot buttons (`--dev`) |
| `practice` | `PracticeScreen` | title card, goal + rules + animated controls art (other language below), live ready list, "start now" |
| `countdown` | `CountdownScreen` | 3-2-1 toy numerals with shockwave |
| `playing` | `PlayingScreen` | GO! + confetti, round card (fades in split-screen games), time-limit clock, elimination feed |
| `pause` | `PauseScreen` | reasons, waiting players with Kick, Resume / Host menu, 3-2-1 resume countdown |
| `hostMenu` | `HostMenuScreen` | tabs Game (actions, players + kick) / Settings / Save-load / History (list → detail with per-round points and gift photos) / Network; quit |
| — | `SettingsPanel`, `NetworkPanel` | every GameSettings field; internet status, hotspot controls, adapters, provider phone |
| `roundResults` | `RoundResultsScreen` | placements → +points → totals count up → re-sort into the ranking with rank arrows |
| `podium` | `PodiumScreen` | 3D floating snowy island, gift-box steps, staged reveal 3-2-1, win / wave / lose animations, confetti, fanfare, camera push |
| `whiteElephant` | `WhiteElephantScreen` | gallery grid, turn banner, jump-in ring, queue, steal ribbon + flying gift, unwrap reveal card, pips / padlock, Retake, hover preview left / right |
| `finished` | `FinishedScreen` | final ranking, who got what, play again / history / quit |
| `announcer` | `AnnouncerScreen` | toasts (joins, leaves, settings changes, errors) + ribbon flourish on phase change |
| `connecting`, `serverError` | `ConnectingScreen` | logo + status; error panel with Retry / Quit |

i18n: `game/i18n/zh-TW.json` and `en.json` (281 keys each, nested), including `mg.{id}.name|goal|rules|controls` for
the four minigames, `net.problem.*`, `net.err.*`. `assets-src/ui/check_i18n.ps1` verifies that every key used in the
code exists in both files.

## Verification

See the bottom of this file (updated after each run).

## Test hooks (harness only)

- `--menu-tab=game|settings|saves|history|network` with the spine's `--hostmenu-at=S`: opens the host menu on that tab.
- `--history-open`: the history tab opens the newest record.
- `--we-hover=N`: pretends the mouse hovers the N-th gift photo (preview + Retake button).

## How to resume

- Compile: `tools\godot\check.ps1`; after adding textures / shaders: `tools\godot\import.ps1`.
- Whole game: `tools\godot\run.ps1 -GameArgs "--win --mute --dev --bots 12 --no-network --autoplay --rounds 2 --shot-dir=C:\tmp\pe_hs\a12" -Timeout 420`.
- Sprites: `tools\run_blender.ps1 -b --factory-startup --python assets-src\ui\build_props.py [-- name …]`, then import.

## More test hooks

- `--ui-click=T:X:Y;T:X:Y`: scripted mouse clicks at T seconds, in 1920×1080 design coordinates.
- With `--shot-dir`, the podium (after the 1st-place reveal) and the unwrap reveal card save `hs_podium.png` /
  `hs_we_reveal.png` themselves (the autoplay leaves those moments before its own shots).

## Verification (2026-11-29, windowed 1600×900, `--mute --dev --no-network`, bots)

- `tools\godot\check.ps1`: BUILD OK. `assets-src\ui\check_i18n.ps1`: 281 keys in each language, none missing.
- Whole games through `--autoplay`, 0 errors / 0 warnings in the game log each time: 4 bots (zh-TW, trapdoor),
  7 bots (en, glide + trapdoor), 12 bots (en sizzle; zh-TW sizzle + bumper; zh-TW trapdoor + glide), 36 bots (zh-TW,
  bumper, 36-gift white elephant). Every phase screenshot was looked at and the layouts corrected.
- Host menu tabs (settings, network, saves, history detail), pause by focus loss (`--blur-at`) and the 3-2-1 resume
  countdown (`--focus-at`), empty lobby, hover preview (`--we-hover`), scripted clicks (lobby Settings button, rounds
  +, time-limit toggle, minigame toggle, reset-to-defaults confirmation dialog).
- Screenshots: `C:\tmp\pe_hs\` (`a4`, `b12` = 7 bots en, `c12`, `final12`, `a36`, `menu_*.png`, `click_*.png`,
  `blur_*.png`, `attract.png`).

## Not done / not verified

- No real phones: the pause rows for a disconnected / hidden phone with their Kick buttons, the late / left / away
  badges, the provider-phone list and real jump-ins were never seen with live data (the code paths are the same
  lists the bots exercise, but unobserved).
- Network panel only against the `--no-network` null status (`net.disabled`): real adapters, hotspot restart with the
  "phones must rejoin" confirmation and the one-time setup were not exercised.
- Mouse hover and keyboard navigation with real input: hover was tested through `--we-hover`, clicks through
  `--ui-click`; Tab / arrow focus order and the sliders were not driven.
- Not run at 4K or fullscreen (test runs are windowed). Everything is vector / SDF and the podium viewport renders at
  window pixels, so it should hold, but it is unseen.
- Save, load, delete and the hotspot fields were not clicked (the save list was only seen empty).
- Audio was always muted in tests: sound ids are checked against the manifest by name only.
- DESIGN §8 "gift-wrap wipe" is a ribbon flourish over the new screen, not a covering wipe (the router swaps screens
  at once). No 3D avatars in the lobby (portraits only); 3D avatars are on the podium.

## Added later the same day

- **Internet source (PLAN §6)** in `NetworkPanel`: card A "This laptop connection" (network name, kind, band chip,
  internet state, the upstream notices from `notices`, buttons *Choose Wi-Fi network…*, *Other adapters…*, *Use the
  laptop connection* → `useLaptop`) and card B "A player phone" (provider list → `requestUplink`). The card in use
  (`source` = laptop | phone) gets a green border and an "In use" chip. The Wi-Fi chooser sends `wifiScan`, shows the
  `wifiNetworks` event (signal bars from `signalPercent`, lock, band chip, saved / connected, radar channel 52–144,
  `needsSignIn`, enterprise = not joinable), asks for the password when the network is secured and not saved, then
  `wifiJoin{ssid,password?}`; success = `net` update with that `upstreamName`, failure = error reply, `networkError`
  event or `problem` wifiJoinFailed / dfsChannel. All keys of NETWORK.md §6 are in both i18n files (327 keys each).
  Seen only with made-up data (`--net-wifi --net-wifi-demo`) and the `--no-network` status: never against a real scan.
- **Avatar reactions (PLAN §4)**: `Ui/AvatarAdapter.cs` (+ `Situation` names) is the single place the screens ask an
  avatar to react: `React(Avatar3D, situation)` (podium: first / second / third / crowd / last), `Portrait(avatarId,
  situation)` and `PopEmote(layer, position, situation)` — an emote sticker that stands in for gestures on 2D screens
  (lobby join, ready, rank up / down, white elephant turn / steal / robbed / unwrap / jump-in nerves). The shared
  `AvatarActor` (game/src/Characters, ARCHITECTURE §6) was not published when this was written; switching to it means
  editing only that file (and `Avatar3D` if the actor replaces the node).
- More test hooks: `--net-wifi` (open the Wi-Fi chooser with the network tab), `--net-wifi-demo` (made-up scan list).

## After the lead's review (ec2f17f)

- Podium: the top three stand on their boxes from the first frame (the reveal makes each jump and cheer in turn);
  everyone else is on taller risers behind / beside the boxes; only the top three get name + score labels, all others
  a slot marker, and a marker that a big label would cover is hidden. Checked at 4, 12 and 36
  (`C:\tmp\pe_hs\pod4|pod12|pod36\hs_podium*.png`).
- Slots come from the server's `PlayerView.Slot` (fallback: join order when it is negative) — `Ui/Pal.cs` `Players`.
- Spine edits (allowed by the lead): `I18n.In(key, lang)` in `game/src/Spine/I18n.cs`, used by `PracticeScreen`;
  autoplay podium dwell 5 → 8 s in `game/src/Spine/Autoplay.cs`.
- Still open: ARCHITECTURE §6 (AvatarActor) was not published at this point, so `AvatarAdapter` / `PodiumScreen`
  still use `Ui.Avatar3D`. (Done since: see the next section.)

## Avatar component, bots, demo, auto-crop (after checkpoint df8e558)

- **AvatarActor switch finished** (`Ui/Avatar3D.cs` is gone). `Ui/AvatarAdapter.cs` is the one place the screens
  create avatars and ask them to react: `Actor(id)` (3D `AvatarActor`), `Live(id, px, live)` (`AvatarPortrait`),
  `React(actor|portrait, situation)` (situation names = `Characters.Situation` members; `Idle` = back to idle),
  `PopFace` (a small live head that plays the gesture and floats away; falls back to the emote sticker when 6 are
  already up, so 36 bots readying at once stay cheap) and `PopEmote` (sticker). `Kit.AvatarId` = `AvatarFaces.Resolve`.
  `Widgets.LiveFace(id, size, out portrait, situation)`: a live head on a tile in the avatar's colour.
- Reactions per PLAN §4: lobby roster cards are live portraits (`RosterGrid.LiveAvatars`, animated every frame up
  to 12 players, re-rendered on change above that) and wave on join; the practice ready list pops a live head doing
  a fist pump; round results: the round winner cheers, then the ranking rows react by rank change (up = cheer /
  fist pump, same = clap, down = slump; rows are live portraits via `RankBoard.LiveAvatars`, `Live=false` above 12
  rows); podium on `AvatarActor`: top three on their boxes, 1st victory dance, 2nd/3rd bow or clap, the crowd claps,
  the last one cries (comic); white elephant: the turn banner shows the player in focus live (excited on their own
  turn, pouty when the turn came from being robbed, nervous in the jump-in countdown), the steal flash shows the
  thief (sneaky) and the victim (pouty), the jump-in flash the jumper (taunt), the unwrap card the owner
  (love-struck). Gallery frames keep still pictures + emote stickers.
- **Bots** (PLAN §3): settings section "Bots" (total players on/off + stepper ≤36, global skill Easy/Normal/Hard/
  Expert); the lobby's bot chip (− total +) sits at the bottom right inside the roster panel (the old dev +1/+4/−
  buttons are folded into it); robot badge in the skill's colour on bots in the lobby roster, host-menu player list,
  results / ranking rows, podium labels and crowd markers, finished ranking, pause list chips
  (`Widgets.BotBadge`, `PlayerCard`, `RankRow`); per-bot skill picker (`BotUi.PickSkill`: "follow the setting" +
  the four levels → `botSkill{playerId, skill|null}`) from a click on a bot card in the lobby and the skill button in
  the host menu. Bot joins / leaves in the lobby make no toasts (the roster shows them).
- **Demo** (PROTOCOL §3 `demo`): with no phones the lobby's Start becomes "Start demo" (and the host menu's), with a
  hint chip under the mascot; with bots off a table of eight is set first (`LobbyScreen.StartOrDemo`). During a demo
  the announcer shows a DEMO corner ribbon and a "Join now! Wi-Fi … password …" card bottom left (hidden while the
  host menu is open); the host menu has "Stop the demo" (`stopDemo`). White elephant gallery: humans only.
- **Auto-crop** (PLAN §5, asked by the lead): `Ui/GiftCrop.cs` reads the crop state of a gift and sends
  `giftCrop{giftId, use}`. The server fields were not published yet, so it reads them by name (`Cropped`;
  `HasCrop`/`CropAvailable`/`Crop`/`CropRect`) and shows nothing until they exist. Host-only UI: on hover in the
  white elephant gallery a "Show original / Use auto-crop" button under Retake, "Auto-cropped" in the preview
  caption, a small crop badge on cropped photos (`GiftFrame.Cropped`, also on the finished screen and history), and
  the same switch under each gift in the history detail. Not seen with real data.
- Spine edit (allowed): `game/src/Spine/Autoplay.cs` — three scripted humans join through the dev phone transport
  (`--autoplay-humans=N`, 0..3, default 3; hello with name + avatar), ready up in practice, make their white
  elephant choices and send the gift photos from their own phones (`we`, `photo`), one jumps in once per game;
  `--autoplay-demo` starts a bot-only demo and only watches (opens the host menu once), quitting when the demo has
  looped into its second game.

### Verification (2026-11-29, windowed 1600×900, `--mute --dev --no-network`)

- `tools\godot\check.ps1`: BUILD OK; `assets-src\ui\check_i18n.ps1`: 380 keys in each language, none missing.
- Whole games through `--autoplay --rounds 2` with 3 scripted humans + bots, 0 errors / 0 warnings each:
  4 total (en, `C:\tmp\pe_hs2\a4`), 12 (zh-TW, `b12`), 36 (en, `c36`). Each covered practice (humans ready),
  pause + kick of a bot, host menu, results/ranking reactions, podium, a white elephant with 3 human gifts
  (unwrap + photo from the phone, a jump-in, a steal), finished. Lobby at 36 live (on-change) portraits: 60 fps.
- Demo: `--bots 8 --autoplay --autoplay-demo` (zh-TW, `C:\tmp\pe_hs2\demo`): started with no phones, no practice,
  results/podium advance by themselves, looped into a second demo game; DEMO ribbon + join card; host menu with
  "Stop the demo". English: empty lobby → scripted click on "Start demo" with bots off → eight bots, demo running
  (`C:\tmp\pe_hs2\empty`, `demo_en`).
- Auto-crop with the real server model (`C:\tmp\pe_hs2\crop`, `crop2`): crop badges on gallery / finished / history,
  hover "Show original" + "Auto-cropped" caption; history detail with the switch.
- Clicked by script: the history "Show original" switch (giftCrop ok, picture + badge + label flip; `crop2`), a bot
  card → per-bot skill dialog (`C:\tmp\pe_hs2\skill`), "Stop the demo" in the host menu → lobby (`stop`).
- Not verified: the white elephant "Show original / Use auto-crop" button clicked (only shown); `photoProblem`
  toast (the model was present); a real phone joining during a demo; choosing a level in the skill
  dialog; 4K / fullscreen. One quick run that quit mid-demo printed the engine line "1 resources still in use at
  exit" (not in the game log, not seen in the other runs).

## Name length: shrink-to-fit (PLAN §3 "Name length")

- `Ui/FitLabel.cs`: a `Label` that measures its text with its own font and shrinks the font until it fits (down to
  60 % of `BaseSize`, ellipsis only below that); re-fits on resize, theme and text changes; fill mode or
  `MaxWidth` mode (sized to its text up to a width, for chips). `Kit.Name(...)` creates one; `Kit.FitSize(...)` is the
  same rule for custom-drawn names; `Kit.WidestNames` / `Kit.NameWidth` = widest names the budget allows.
- Used for every player name: lobby / roster cards (`PlayerCard`, wider name area on small cards), `PlayerChip`
  (host menu players, history, pause, WE queue, playing feed, network provider list), podium crowd labels, gift-frame
  owners (WE gallery, finished, history), WE turn banner; drawn names in `RankRow`, `ReadyList`, Sizzle cell HUD; the
  minigame `MgNameTag` no longer cuts names to 6 / 10 characters (compact tags shrink the widest names to fit).
- Test hook `--dev-names` (`Ui/DevNames.cs`, one line in `Net/GameClient.cs` + `HostMenuScreen.BuildRecord`): every
  player is *shown* with a worst-case name ("WWWWWW", "微笑熊", "Samantha", "MMMWWW", "Elizabeth", "Ann 安", "WOMBAT",
  "Wolfgang", "WWWWWo", "MMMMMa"); "WWWWWW"/"MMMWWW" are slightly over the server budget on purpose.
- Checked at 12 and 36 players in en and zh-TW (`C:\tmp\pe_names\r12en`, `r12zh`, `r36en`, `r36zh`): every allowed
  name fits every slot; only the over-budget "WWWWWW" is clipped on the 36-player lobby cards.

### Podium feet (lead: "feet half cut off by the podium")

- Measured with the new hook `--podium-feet` (logs, per avatar, how far the soles go below the box / riser top over
  the whole podium: sole = foot bone − its rest height above the bind-pose mesh bottom): the placement math was
  right (origin = sole in the bind pose, exactly on the lid / riser top), but the shared clips dip the feet up to
  ~1.3 cm (bow, head-in-hands, cheer) and the ink outline hull reaches below the sole, so the surface cut the shoes.
- Fix in `PodiumScreen`: `LidTop` (0.06, the lid above the box body) and `FootLift` (0.02) on every position —
  boxes, the small party on the snow and all three risers.
- Test hooks: `--podium-close=DIR` (the camera cycles close-ups of the feet of 1st, 2nd, 3rd, the first and the last
  of the crowd every 0.45 s through the reveal and saves `feet_<t>s_rank<r>_<clip>.png`), `--podium-feet`;
  spine `--podium-dwell=S` (autoplay podium time, default 8).
- Checked at 4, 12 and 36 (all soles stay 1.1–2.1 cm above the surface through jump, cheer, victory dance, bow, wave,
  clap, cry, head-in-hands; 0 below): close-ups `C:\tmp\pe_hs2\feet4|feet12|feet36\feet_*.png`, normal view
  `C:\tmp\pe_hs2\feet36n\hs_podium.png`. Back-row close-ups are partly hidden by the row in front (as in the normal
  view); their numbers are in the `--podium-feet` log.
- Also: the podium's button says "Finish" instead of "Start the gift exchange" when the white elephant will be
  skipped (fewer than two humans, e.g. demos).

### Host menu fit + clean screen copies (lead, user report at 3840×2160 / 125 %)

- Game tab: the player grid takes its columns from the width the panel has (3 when ≥ 1650 design px, else 2;
  the canvas is never narrower than 1920 design px with `aspect = expand`), every cell stretches and the name
  shrinks then ellipsizes (`Widgets.PlayerChip(…, stretch: true)`), the skill pill is compact, rows scroll; it
  rebuilds when the window is resized. Seen windowed at 1920×1080, 1600×900, 1280×720, 2400×1080, 1440×1080 with
  8 and 36 players (`C:\tmp\pe_hs2\menu\m{8,36}_<size>.png`), in a paused demo with "Stop the demo"
  (`C:\tmp\pe_hs2\copy2\menu_17.5s.png`).
- Screen copy (spine edits, allowed): `ScreenRouter.SetCaptureMode(bool)` hides the host menu (and the pause screen
  it holds) and the system layer (toasts) for the captured frame; `Screenshot.CopyToClipboard` waits two drawn
  frames, grabs, restores, then flash + sound + one "copied" toast (the announcer's duplicate toast is gone).
  Test hook `--copy-save=DIR`. Verified: menu button (`C:\tmp\pe_hs2\copy\copy_1_button.png`), PrtSc with the menu
  open and a toast showing (`copy_2_prtsc.png`, and the clipboard read back after exit =
  `clipboard_readback.png`, identical), PrtSc in a paused game with the menu open (`copy2\copy_1_prtsc.png`).
  The DEMO ribbon (system layer) is also left out of copies.
