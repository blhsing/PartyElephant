# Party Elephant 派對大象 — visual direction

Owner: art direction. This is the reference for the host-screens, minigame-scene and phone-UI designers.
Everything here is original; nothing may borrow names, characters, art or the look of existing party games.
All art is made procedurally in Blender / by script (plus CC0 or OFL assets listed in `assets-src/LICENSES.md`);
no AI image generators.

## 1. Mood

**A toy box under the Christmas tree.** Bright winter party: glossy plastic toys, wrapping paper, ribbons, candy,
snow. Saturated and warm, never dark or realistic. Characters are cel-shaded anime chibis with ink outlines, so the
world around them is built from the same language: chunky rounded shapes, flat two-tone shading, thick plum ink
lines, white "sticker" edges, soft coloured shadows.

Three rules decide most questions:

1. **Chunky and round.** Corner radius is never 0. Panels look like gift boxes or stickers, buttons like sweets.
2. **Ink + sticker.** Important things get a plum ink outline (`#3A2348`) and, on busy backgrounds, a white die-cut
   edge with a soft drop shadow. Never pure black.
3. **Decorated, but readable from the sofa.** Ornament lives on frames, corners and backgrounds; text areas stay
   calm and high-contrast. 36 names must be legible on a TV from 4 m.

## 2. Palette

| Role | Name | Hex | Use |
|---|---|---|---|
| Ink | Plum ink | `#3A2348` | outlines, body text on light, never pure black |
| Night | Midnight | `#2E2656` | TV background base, deep panels |
| Night 2 | Twilight | `#4B3F8F` | background gradient top, secondary panels |
| Snow | Snow | `#FFFFFF` | sticker edges, text on dark |
| Paper | Cream | `#FFF6E5` | light panels, cards, phone background |
| Paper 2 | Frost | `#EAF4FF` | alternate light panel, snow drifts |
| Primary | Holly red | `#F2364B` | primary buttons, title accents, ribbons |
| Primary dark | Berry | `#B81F3A` | button underside / pressed |
| Secondary | Pine | `#27B36A` | confirm / ready, garlands |
| Secondary dark | Deep pine | `#147A47` | underside |
| Highlight | Star gold | `#FFC93C` | 1st place, stars, coins, focus ring |
| Gold dark | Caramel | `#E08A1E` | gold underside, warm shadows |
| Cool | Ice blue | `#38B6FF` | info, links, mascot family (`#8FD0FF` body) |
| Fun | Candy pink | `#FF6FA3` | hearts, cute accents |
| Fun 2 | Grape | `#8A5CF6` | "evil"/mischief accents, steal action |
| Warning | Tangerine | `#FF8A1F` | timers under 10 s, offline warning |
| Shadow tint | Plum 35 % | `#3A2348` @ 35 % | all drop shadows (offset down 6-10 px, blur 12-16 px) |

Podium metals: gold `#FFC93C`, silver `#C9D3E6`, bronze `#E0935A`.
Gradients are short and vertical (lighter top → base colour); no rainbow gradients, no grey.
Shading colours are hue-shifted (shadow = base × `#E6CCF2`, slightly more saturated), as on the characters.

## 3. Typography

Fonts are in `game/assets/fonts/` (both SIL OFL 1.1, licence files beside them). From now on the host-screens
designer owns that folder.

| Use | Font | Notes |
|---|---|---|
| All Chinese text, body text in both languages | **jf open 粉圓 2.1** (`jf-openhuninn-2.1.ttf`) | round, friendly, Traditional Chinese (Taiwan forms) + Latin + kana. One weight: get "bold" with a 2-4 px same-colour outline or Godot `FontVariation` embolden 0.6-1.0. |
| Latin display, numbers, scores, timers, room code | **Fredoka** variable (`Fredoka-Variable.ttf`, wght 300-700) | use 600-700. Set as the first font with 粉圓 as fallback so digits and Latin take Fredoka and Chinese falls through. |

- Titles: 粉圓 embolden + plum ink outline 8-12 px at 1080p + white sticker edge, each character can tilt ±5° and
  take the next colour of red / gold / pine / ice (see the logo). Use this "toy letters" treatment only for the
  game title, minigame names and "WINNER"-class moments.
- TV minimum sizes at 1920×1080: body 32 px, roster names 28 px (36 players), captions 24 px, never smaller.
  Room code and hotspot password: Fredoka 700, 96 px+, letter-spaced, on a cream ticket.
- One language at a time: every player-visible string shows only the selected language (TV: the game setting;
  phone: the phone's language; installer: the setup language), never both side by side. The only exception is the
  logo artwork (image with 派對大象 + PARTY ELEPHANT).
- Phone: system UI fonts for Chinese (`"PingFang TC", "Noto Sans TC", "Microsoft JhengHei", sans-serif`) to avoid
  shipping a 5 MB font to 36 phones; Fredoka (subset to Latin + digits, woff2, about 20 KB) for numbers, buttons'
  Latin text and the logo line.

## 4. UI framing language ("highly decorated")

Building blocks (host-screens owns the implementation in `game/assets/ui/`):

- **Gift-box panel**: rounded rectangle (radius 28-40 px), 6 px plum ink border, inner 3 px white ring at 80 %,
  fill cream or a night colour, and a **ribbon**: a red or gold band across a corner or down the left third with a
  bow at the crossing. Panel title sits on a ribbon tab that sticks out of the top edge.
- **Wrapping-paper patterns** (subtle, 6-12 % white over the fill): polka dots, diagonal candy stripes, harlequin
  diamonds, small stars, snowflakes. The three avatar styles own one each: **cute = dots, cool = stripes,
  evil = diamonds** (already used on the portrait tiles).
- **Candy button**: pill or rounded rect, top highlight band (white 35 %), 6-8 px darker "underside" below it
  (pressed = moves down 6 px and loses the underside), ink outline, label with 2 px ink outline when on colour.
  Primary = holly red, confirm = pine, neutral = cream, danger = berry, steal = grape.
- **Tags and tickets**: name tags are luggage/gift tags (rounded, hole + string on the left); codes and prices are
  perforated tickets; rank badges are rosettes/ornament balls with the number in Fredoka.
- **Garland header**: top edge of big screens carries a pine garland with baubles and string lights that twinkle
  (two-frame brightness swap, staggered); bottom edge carries a snow drift (Frost) with a soft scalloped edge.
- **Corners**: holly sprigs, candy canes, stars or bells as corner ornaments on major panels; at most two different
  ornaments per screen.
- **Background (TV)**: Midnight → Twilight vertical gradient, large soft bokeh lights, slow falling snow in three
  parallax layers (GPU particles, 40-80 flakes), a faint wrapping-paper pattern. In minigames the background is the
  3D scene; overlays use the same panels at 85-92 % opacity.
- **Avatar tile** (`web/play/avatars/<id>.webp`, `game/assets/characters/portraits/<id>.webp`, 384 px): rounded
  square in the avatar's signature colour with the style pattern, ink border + white inner ring, character as a
  sticker. Show tiles as they are; when a player colour is needed add a 6-8 px ring in the slot colour outside it.
- Mascot **Pao 派派** (the elephant, `game/assets/branding/logo_mark.png`) may peek over panel edges on idle
  screens (lobby, pause, waiting); never on top of gameplay.

Spacing unit 8 px; panel padding 32 px; gaps 16/24 px. Icons and text never touch an ink border (≥ 16 px).

## 5. Iconography

- Style: filled, rounded, two-tone (base + one lighter highlight shape), 6 % of icon size ink outline, round caps.
  Draw on a 64-unit grid, export 128 px PNG/SVG; no thin-line icon fonts.
- One idea per icon: ready = pine check on a bauble; not ready = hourglass; host = Santa hat; offline = Wi-Fi with
  a snowflake cross; kick = boot; steal = grape hand grabbing a gift; unwrap = open gift with sparkle; camera,
  volume, music note, language (文/A), settings (bauble gear), pause, save (gift tag), history (scroll).
- Minigame badges (round, 256 px): **Sizzle Cube** — a die-like steak cube on a pan, red/orange; **Glide Academy**
  — paper-glider wings on sky blue; **Trapdoor Twirl** — ring floor with a missing wedge, grape; **Bumper Bash** —
  two bumper balls colliding with a star, gold.
- Free CC0 icon sets (e.g. Kenney Game Icons) may be used as a base if redrawn to this style; record them in
  `assets-src/LICENSES.md`.

## 6. Player colours (36 slots)

Avatars have their own signature colour (`data/avatars.json` → `color`) used for their tile. **Player slots** are
separate: slot = join order (reused when a lobby slot frees up). A slot is always shown as **colour + marker shape
+ the player's tag**, never colour alone, so it survives colour-blindness and TV colour shifts.

Twelve hues × three tones. Tone also changes the pattern, hue-neighbours never share a marker shape:

| # | Hue | Vivid (slots 1-12, solid) | Light (13-24, dotted) | Deep (25-36, striped) |
|---|---|---|---|---|
| 1 | Red | `#F2364B` | `#FF9AA5` | `#A3182B` |
| 2 | Sky | `#38B6FF` | `#A5DDFF` | `#1378B8` |
| 3 | Amber | `#FFC93C` | `#FFE59A` | `#B38600` |
| 4 | Green | `#27B36A` | `#8FE0B4` | `#12754A` |
| 5 | Violet | `#8A5CF6` | `#C6B0FB` | `#5330B0` |
| 6 | Orange | `#FF8A1F` | `#FFC48A` | `#B85A00` |
| 7 | Pink | `#FF6FA3` | `#FFB9D2` | `#C2356E` |
| 8 | Teal | `#14C8B8` | `#8BE6DC` | `#0B7F78` |
| 9 | Blue | `#3D6BFF` | `#A3B8FF` | `#1F3BB3` |
| 10 | Lime | `#9BD53A` | `#CDEB98` | `#5E8F12` |
| 11 | Magenta | `#E24BD6` | `#F2A8EC` | `#9A2191` |
| 12 | Brown | `#B5733C` | `#DDB892` | `#6E4322` |

Slot `n` (1-36): hue row `((n-1) mod 12) + 1`, tone `(n-1) div 12` (0 vivid, 1 light, 2 deep).
Marker shape: `[circle, triangle, square, diamond, star, heart][((n-1) + 2·tone) mod 6]`; the marker carries the
player's **tag** in Fredoka 700 (ink on vivid/light, white on deep, with an outline), unique in the game. In order of
preference: one glyph, last in the name first (a Chinese character, kana, Hangul or other wide character, or a whole emoji with its
skin tone, ZWJ parts or flag; 小明🐘 → 🐘, then 明; emoji are drawn in their own colours without an outline, and 👍🏻 and 👍🏿 count
as the same tag); else two characters from the words (runs of letters or digits, split on anything else, camelCase and letter/digit
changes; accents dropped, any script upper-cased: José → JO, MotorMo → MM, Bot 12 → B1, R2D2 → R2, 007 → 00, Иван → ИВ);
else two punctuation marks or symbols the TV fonts carry (`MapTags.SymbolTable`; "!?" → !?); and only a name with nothing
printable (or whose every candidate is taken) keeps its slot number. `MapTags.ForPlayers`
(src/PartyElephant.Core/Players/MapTags.cs) builds them over every registered player in seat order, the TV reads them through
`Ui.PlayerTags`, the phones through `store.js tagOfSlot` (`maptags.js`, the same golden cases in `web/test/maptags-vectors.json`),
so one badge means one player on every screen and device. The text is sized per shape (`BadgeText`, `widgets.js TAG_LAYOUT`): two
characters fit the triangle and the star, and a badge too small for its tag grows a little rather than shrinking the text. The seat
number is not shown anywhere else.
The row order above is chosen so the first six players are maximally distinct (red, sky, amber, green, violet,
orange) and confusable pairs (red/green, blue/violet, pink/orange) differ in marker shape.
Pattern: vivid = solid fill; light = solid with a ring of white dots; deep = diagonal lighter stripes. Use the
pattern on larger surfaces (bumper ball shell, glider wings, pan handle, floor ring under the feet, roster chip).

In 3D every player gets: a name tag (opaque cream gift tag, name in plum ink, a 40 px slot badge with the player's tag pinned on the left, 3 px plum outline + 4 px slot-colour border; names 32 px in shared-camera games, 28 px with more than 12 players; Fredoka 600, 粉圓 emboldened 0.8; when tags overlap the tag collapses to its badge, the badge is never hidden),
a ground ring or shell in slot colour + pattern, and the same marker on the phone header so players find
themselves. Text on a slot colour: ink on vivid and light tones except Blue/Violet/Red vivid (white); white on deep.

## 7. Characters

72 chibi avatars (`f|m` × `cute|cool|evil` × 12), about 2.3 heads tall, built by `assets-src/characters/`.

- Files: `game/assets/characters/<id>.glb` (one skinned mesh `Chibi/Skeleton3D/body`, one surface, one 512×512
  atlas, 17 bones, 3.5-4.5 k vertices, 370-505 KB each, 31 MB total), portraits in `portraits/`, metadata in
  `data/avatars.json`.
- Orientation: model **faces +Z** in Godot (glTF front), height ≈ 1.0 unit, origin between the feet. Scale as
  needed; rotate 180° about Y if your code treats −Z as forward.
- Shading: replace the imported material with `chibi_toon.gdshader` (`atlas` = the imported albedo texture) and set
  `chibi_outline.gdshader` as its `next_pass`. The shader is unlit by design (fixed key direction, two tones, the
  painted face never shaded), so characters look the same in every scene; light the environment freely. Uniforms:
  `player_tint` (rgb + amount, hit flash), `rim_amount` (invulnerability blink), `outline_color`, `width`,
  `min_pixels` (keeps outlines visible when 36 characters are tiny).
- Animations (in every glb, 30 fps; Godot strips the `_loop` suffix on import and sets the loop flag):
  `idle`, `run`, `fall`, `win`, `lose`, `glide`, `hold`, `wave` loop; `jump`, `hit` play once.
  `glide` = prone, arms spread (Glide Academy); `hold` = both hands forward (pan handle in Sizzle Cube);
  `wave` for lobby/podium. Bones for attachments: `hand_L`, `hand_R`, `head`, `chest`.
  Root has squash-and-stretch scale keys in `jump`, `win`, `hit`.
- Expressions and gestures: use `AvatarActor` (`docs/ARCHITECTURE.md` §6), not the raw glb. Faces are layered
  sheets (the avatar's own eyes in 9 states; shared brows, mouths, overlays), bodies use the shared 32-clip library.
  Anime shorthand is welcome: emote stickers pop above the head (sparkles, sweat drop, anger mark, hearts, zzz, !).
  Expression changes are instant (no cross-fade), like a manga panel change; pair them with a gesture.

- Personality per style (`AvatarPersonality.cs`; the style comes from the id, `f-cool-01` → cool, read once per
  actor). Each avatar picks among its style's variants (own random stream, small random start delay), so 36 avatars
  of one style still do not move in sync. Gameplay signals stay the same for every style so a crowded scene reads at a
  glance: Waiting (neutral idle), Playing (focused), PlayingHard (effort + effort lean), Hit / Fall (surprised, hit /
  fall), Stunned (dizzy wobble). An emote in brackets replaces the expression's own sticker.
  - **cute**: sweet and bouncy: cheers, claps, bows, hands on cheeks; cries and pouts. Faces happy, cheering,
    love-struck, crying, pouty; stickers sparkle, heart, star, tear. Idle extras: look around, stretch.
  - **cool**: composed and confident: fist pumps, points, thinks, looks away; smug or focused rather than big cheers;
    slumps and holds its head instead of crying. Stickers fire (focused), star. Idle extras: look around, think.
  - **evil**: mischievous and theatrical: rubs hands, sneaks, taunts, villain laughs; gloats when winning, seethes
    (anger, steam) or pouts when losing. Idle extras: look around, rub hands, stretch.

  | Situation (`React`) | cute | cool | evil |
  |---|---|---|---|
  | LobbyJoin | happy / cheering wave, love-struck hands on cheeks | smug wave, happy point | smug rub hands, laughing wave |
  | Ready | cheering cheer, happy clap | focused fist pump, smug point | smug rub hands, laughing fist pump |
  | Paused | sleepy nod, look around | look around, sleepy, think | sleepy nod, look around, smug rub hands |
  | Countdown | happy cheer / clap, nervous fidget | focused idle, smug look around, focused point | smug rub hands, focused idle |
  | Eliminated | crying cry, slump → lose, pouty pout (tear) | slump → lose, look away → lose, head in hands | pouty pout (steam), stomp → pout, slump |
  | RoundWin | cheering cheer / victory dance, laughing clap (heart) | smug fist pump / point → win (star), cheering win | laughing taunt / victory dance, smug rub hands |
  | RoundGood | happy clap, cheer | smug fist pump, happy point | smug rub hands, laughing taunt |
  | RoundBad | crying cry, pouty pout (tear) | slump → lose, look away → lose | pouty pout (steam), stomp → pout |
  | RankUp | cheering cheer, happy clap (star), love-struck | smug fist pump (star), smug point | laughing rub hands, smug taunt |
  | RankSame | happy clap, look around | look around, focused think | smug rub hands, look around |
  | RankDown | crying cry → lose, shock jump → lose (tear) | slump → lose, look away → lose | stomp → pout, pouty pout (steam) |
  | PodiumFirst | cheering victory dance / cheer, love-struck | smug win (star), fist pump / point → win | laughing taunt / victory dance, smug rub hands |
  | PodiumRunnerUp | happy bow → wave, clap (heart) | neutral bow → wave, smug slow clap | pouty pout, smug rub hands |
  | PodiumOther | happy / cheering clap, cheer | neutral / happy clap, look around → clap | pouty pout, smug clap, rub hands |
  | PodiumLast | crying cry, crying head in hands | head in hands, slump → lose | stomp → pout (steam), head in hands |
  | WeMyTurn | cheering cheer, happy clap | focused fist pump, smug point | smug rub hands, laughing taunt |
  | WeStealing | nervous / happy tiptoe sneak (note) | smug point, smug sneak | smug rub hands, laughing sneak / taunt |
  | WeRobbed | crying cry, pouty pout (tear) | slump → lose, shock jump (dots) | stomp → pout, pouty pout (steam) |
  | WeUnwrap | love-struck hands on cheeks, cheering cheer | smug fist pump (star), happy think | laughing rub hands, smug taunt |
  | WeJumpInCountdown | nervous fidget / think | focused think, smug idle | smug rub hands, focused sneak |
  | WeWatching | neutral idle, happy look around | neutral idle, look around | neutral idle, smug rub hands |
  | Taunt | laughing point → clap, happy taunt | smug point, smug taunt | smug taunt, laughing point → taunt |
  | Thinking / Applaud / Bow | think / clap / happy bow | focused think / neutral clap / neutral bow | smug think, rub hands / smug clap / smug bow |

  Minigames (`MgChibi`): Effort, Nervous, Shock and Dizzy look the same for every style; Cheer, Sad, Victory and the
  round finale follow the style. The phone's Sizzle Cube avatar (`web/play/js/sizzle3d.js`) mirrors the same table
  (its baked faces and clips include smug, laughing, pouty and clap, win, point, taunt, rub hands, pout).

  | Mood | cute | cool | evil |
  |---|---|---|---|
  | Cheer (react) | happy, cheer / clap | smug, fist pump / point | laughing, rub hands / taunt |
  | Sad (react / lasting) | crying, cry / cry loop | disappointed, slump / slump | pouty, pout / pout (anger, steam) |
  | Victory (react / lasting) | cheering, cheer / dance or cheer | smug, fist pump / win jump | laughing, taunt / taunt or dance |
  | `Celebrate` (winner) | cheering clap or cheer (heart) | smug fist pump or point (star) | laughing taunt or rub hands |
  | `Grieve` (loser near a winner) | crying, cry | disappointed, head in hands or look away | pouty, stomp (anger) or pout (steam) |
- Style identity: **cute** — pastel, round or droopy eyes, blush, bows/animal ears, dots; **cool** — sharper
  eyes, sporty or sleek outfits, headphones/caps/scarves, stripes; **evil** — mischievous little villains (horns,
  capes, bat wings, fangs, slit pupils) in grape/berry/lime on dark-but-not-black clothes, diamonds.
- Do not use near-black (< `#2B2833`) on characters or props: cel shading needs room for a darker shadow tone.

## 8. Motion and FX

- **Timing**: UI moves fast and bouncy. Enter 220-320 ms with back/elastic overshoot (scale 0.8 → 1.06 → 1),
  exit 140-180 ms ease-in, hover/press 80-100 ms. Nothing fades in linearly; nothing takes longer than 400 ms
  except celebratory sequences.
- **Squash and stretch** on everything that pops (buttons, tiles, score numbers, characters on jump/land).
- **Idle life**: twinkling string lights, drifting snow, gently swinging tags (±3°, 2-3 s), mascot blinks. Idle
  motion amplitude is small so 36 names stay readable.
- **Particles** are flat toy shapes with ink-free solid colours: stars, hearts, snowflakes, confetti rectangles,
  ribbon curls, sparkles (4-point). Hit = white 4-point burst + 3-5 gold stars; elimination = puff of snow +
  the name tag flips to grey; win = confetti cannon in the palette + gold sparkles; steal = grape swirl. Effects never cover names: comic pops (opaque cream, plum outline, 350 ms) keep 12 px clear of every name tag and badge (nudged to free space, dropped when there is none), confetti and sparkles keep a 240 x 240 px square clear around a winner, and tags are drawn above every effect.
- **Countdown** 3-2-1-GO: Fredoka 700 numerals 320 px as toy letters, each stamps in with a scale punch and a ring
  shockwave; GO in pine with confetti.
- **Transitions between screens**: gift-wrap wipe — a wrapping-paper sheet with a ribbon sweeps across
  (350 ms), bow spins at the centre, then tears away. Round results slide in as gift tags on a string.
- **Camera FX**: tiny screen shake (≤ 6 px, 120 ms) on big hits only; no motion blur, no bloom-heavy looks; a soft
  vignette (plum, 15 %) is fine. Target 60 fps on the Radeon 8060S with 36 characters: unlit toon materials, GPU
  particles, one shadow-casting light at most (blob shadows under characters are preferred).
- Colour-coded feedback always has a shape or sound partner (✓ bauble, ✗ cracked bauble).

## 9. Minigame art and cameras (PLAN §4)

Shared: toy-diorama look, floating islands/platforms over a soft gradient sky with falling snow, chunky props with
ink outlines where feasible (or dark rim via the same inverted-hull shader), pastel fog for depth, blob shadows.
Name tags always face the camera and scale to stay ≥ 22 px tall on a 1080p screen.

| Minigame | Scene | Camera |
|---|---|---|
| **Sizzle Cube 滋滋骰子牛** (split 1×1 … 6×6) | Each cell is a little winter-market grill stall: striped awning in the player's slot colour + pattern, pan over a stove, seen first person (the handle with a slot-coloured grip points at the bottom of the cell), the avatar small at the side. Pan and cube break the toy style on purpose and look real: a spun-brushed stainless pan with depth (seasoned darker floor, curved wall, rolled rim, radial highlight streak), a film of hot oil that glints, bubbles and spits (most around a raw face searing, rippling on impacts), and a steak cube whose edge is about a quarter of the rim diameter: raw marbled red → golden-brown crust → char, per face; faint steam; a ring gauge around the pan fills per face. | One fixed camera per SubViewport, 3/4 top-down (pitch about −50°, FOV 30-35°) framing pan + cube large in the lower two thirds and the avatar's head and shoulders above; no camera motion except a 4 % punch-in on a flip and a quick tilt when the cube flies off. At 6×6 hide the stall dressing and keep pan, cube, face, the shared name tag (numbered badge + 28 px name) and a plum `n/6` progress pill (32 px, bottom right) instead of six pips; the FLIP! / 翻！ cue is an opaque gold sticker at the top centre (116 x 46 px at 6 x 6) kept until the player responds. Cell border = slot colour, 1st-to-finish cells get a gold ribbon. |
| **Glide Academy 滑翔學園** (shared) | A candy-cane striped ice tunnel through the night sky: rings of string lights rush past (speed feel), obstacles are toy things — snowball swarms, gift boxes, giant baubles, candy-cane gates — in warm colours against the cool tunnel so gaps read instantly. Each avatar in `glide` under a paper glider in slot colour + pattern. | Chase camera behind and slightly above the flock centre (pitch about −8°), looking down the tunnel; FOV 60° widening to 75° as speed rises; distance auto-fits the flock's bounding box with 15 % margin and damped follow (0.3 s); the tunnel narrowing is shown by the walls, not by zoom. Hit = glider blinks white (`rim_amount`) and drops a puff; obstacles get a ground-truth shadow ring on the tunnel wall for depth. Gliders near the camera fade to 60 % if they cover others. |
| **Trapdoor Twirl 陷阱轉轉樂** (shared) | A round music-box stage: ring floor of 24 wooden toy tiles around a giant spinning Christmas-tree pillar; the danger sector is a sweeping spotlight wedge in hot red-orange with a hazard-stripe edge and trapdoor seams glowing; tiles under it rattle before they drop. Below: soft cloud and snow (falling players get a parachute puff, not a death). The countdown appears on the pillar as big ornament numbers. | Fixed high 3/4 camera (pitch about −55°, FOV 35°) showing the whole ring with the pillar slightly above centre so the near half of the ring is unobstructed; the pillar is cut low / semi-transparent toward the camera so players behind it stay visible. Slow 2° sway only. On freeze: 150 ms hit-pause, 5 % zoom to the sector, then back. |
| **Bumper Bash 碰碰大亂鬥** (shared) | A frozen pond-rink on a floating snow island, edged with candy-cane bumpers that fall away as the platform shrinks (the ice cracks along a glowing line 1.5 s before a ring drops). Each player rolls inside a translucent (about 25 %) toy capsule ball in slot colour + pattern with a 5 px plum silhouette, a 7 px slot-colour equatorial band and one white reflection, the avatar running (`run`) inside at full contrast, on a 6 px slot-colour ground ring with 3 px plum keylines and a 30 % plum contact shadow, over ice whose spokes are 8 %; dash = speed streak + star burst on impact. | Top-down 3/4 (pitch about −60°, FOV 35°) centred on the platform, auto-zooming in as the platform shrinks so balls stay large; damped. Knock-outs get a brief (0.4 s) picture-in-corner replay bubble only if performance allows; otherwise a name tag toast with a star icon. |

Ranking / podium: three gift-box steps (gold, silver, bronze) under a spotlight on a snowy stage, winners play
`win`, everyone else `wave`/`lose` in a row behind as stickers; camera starts wide, pushes in on 1st with confetti.
White elephant gallery: gifts are wrapped boxes on shelves of a toy shop; unwrapped ones show the photo in a
polaroid frame with the owner's tile clipped to it; steal draws a grape ribbon from thief to gift.

## 10. Phone page

- Portrait first, one-thumb reachable, 100dvh without scrolling in play states. Light theme: Cream background with
  a very faint dotted wrapping pattern, plum ink text; header bar in the player's **slot colour** with slot marker,
  avatar tile (48 px) and name, so a glance confirms "this is me".
- Same candy buttons, gift-box cards and tags as the TV, simplified: 4 px ink borders, radius 20 px, no heavy
  shadows (cheap phones), decorations as CSS/SVG, no large images besides avatar tiles (lazy-loaded webp, 384 px
  shown at 96-128 px in a 3- or 4-column picker with sex and style filter chips: 可愛 / 帥氣 / 邪惡).
- Touch targets ≥ 56 px, primary action ≥ 64 px tall, full width, pinned to the bottom above the safe-area inset.
- Controller states are near-full-screen and glanceable without looking down for long: stick = big cream pad with a
  slot-colour knob; dash = red candy button on the right; tilt/pan-flick screens show a simple animated phone
  pictogram and a huge state word (「翻！」 / "FLIP!") with colour + shape + vibration; eliminated = grey with a
  snow puff and "watch the TV".
- Ready toggle: giant pine bauble with ✓; not ready: hourglass. Waiting/paused: Pao the elephant bobbing.
- Motion is CSS transforms only (200 ms bouncy `cubic-bezier(.34,1.56,.64,1)`); respect
  `prefers-reduced-motion`. Keep the page light: system CJK fonts, Fredoka subset, SVG icons.
- White elephant on the phone: gift cards in a 2-column grid (photo, owner tile, steal count as little grape
  dots), tap to zoom, a single grape "Steal 偷走" or red "Unwrap 拆禮物" button when it is your turn.

## 11. Branding

`game/assets/branding/`: `logo.png` (2400 px wide, transparent: mascot + 派對大象 toy letters + PARTY ELEPHANT),
`logo_mark.png` (1024, mascot only), `app_icon_256.png`, `app.ico` (16/24/32/48/64/128/256; the sizes ≤ 32 px zoom
in on the face). Sources: `assets-src/branding/` (`build_mark.py` in Blender, `compose.py` with Pillow).
Keep clear space of half the mascot's ear around the logo; on photos or busy scenes use the sticker edge as is.
