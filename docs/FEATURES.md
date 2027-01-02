# Lustre feature list

Everything Lustre adds to Pokémon Brilliant Diamond and Shining Pearl, in one place. The [README](../README.md) explains how to
use the main features; this list is the complete inventory.

**Nearly everything that changes the game is an option and starts at the original game's behaviour**; this list says which options start
switched on. Settings live on the page they belong to and apply when you confirm "save these settings?". For one run, any setting can also be
given on the command line (`--set <name>=<value>`).

The options work in Brilliant Diamond, Shining Pearl and Luminescent Platinum. Some are already part of Luminescent and don't appear a second
time there. How they are marked here:

- **(Luminescent: always on)** - built into the mod, nothing to switch on.
- **(Luminescent: its own)** - the mod's own version. The level cap and EXP Share are in the settings of any PC, and Infinite Repel
  and an endless Rare Candy are items for the Bag.
- **(Luminescent)** - for Luminescent Platinum only.
- **(Lustre)** - part of the name in the game: Lustre's own idea, not from another game or mod.

[The app](#the-app) · [Start menu and saves](#start-menu-and-saves) · [Display](#display) · [Graphics](#graphics) · [Sound](#sound) ·
[Controls](#controls-and-input) · [Quality of life](#quality-of-life) · [Gameplay options](#gameplay-options) · [Randomizer](#randomizer) ·
[Mods](#mods) · [National Dex](#national-dex-add-on-for-luminescent-platinum) ·
[Mega Evolution and Z-Moves](#mega-evolution-primal-reversion-and-battle-bond) · [Multiplayer](#multiplayer) ·
[Mystery Gift](#mystery-gift-from-files)

## The app

- **One program.** The player is the only thing you run. On first start it converts your own dump (ExeFS + RomFS, decrypted,
  update 1.3.0 applied; as a folder or a `.nup` file) into a `data/` folder next to itself, then plays. `--prepare` does the same without a
  window, with exit codes.
- **RecompLauncher.** [RecompLauncher](https://recomplauncher.com) can set Lustre up, start either game and update it
  ([how](RECOMPLAUNCHER.md)).
- **The game's code is generated from your dump.** On first start Lustre generates the game's code from your own copy of the
  game, checks it against known hashes, and applies Lustre's changes to it. Brilliant Diamond 1.3.0 and Shining Pearl 1.3.0
  are accepted.
- **A prepared game can move.** The setup page takes a file made on another computer with the same system and the same version of Lustre
  (**I have a prepared file...**). `--prepare --for mac` makes a Mac's file on a PC.
- **Portable.** On a PC everything Lustre writes stays in its own folder: the prepared game as one file in `data/`, saves, settings,
  screenshots, logs. So Lustre needs a folder it can write to and says so when it is started from one it can't. On a Mac these
  files are in the Library folder, under `Application Support/Lustre`.
- **Updates keep everything:** saves, settings, mods and the prepared game ([how to update](../README.md#updating)). A damaged game file is noticed
  at the start and made again.
- **Systems:** Linux (`.tar.gz` or AppImage) and Windows with Vulkan. Windows is lightly tested. A Mac version follows.

## Start menu and saves

- **A start menu before the title screen:** pages as tabs, for controller, mouse and touch: **Games** (Brilliant Diamond, Shining Pearl, and each
  game mod such as Luminescent Platinum, with the place, badges and party of its save), **Mods** (with the National Dex import), **Characters**
  (when you have a character pack), **Options**, **Music** and **Updates**.
- **Per game:** Start, Start by itself (skip the start menu next time), Randomizer, Import save, Restore backup, Export
  save (to `saves/exported/<game> <date>/`), Delete save.
- **Start menu: Shown / Skipped** - skipped starts the game played last at once.
- **Saves are never lost:** a replaced or deleted save is moved to `earlier saves/` with the date and reason. Saves keep the
  Switch's own format, so they move to and from a console's save tools unchanged. Each game and each mod played as a game has its
  own saves.
- **A lone backup is not overwritten unasked:** a start whose SaveData.bin is missing or holds no game while Backup.bin holds one
  asks first: Restore the backup, or Start a new game (the backup copied to `earlier saves/` first). The original game starts a new
  game that saves over the backup.
- **Save backups** (option, off by default) - keeps copies of your last 5 saves and one for each of the last 7 days; restore one from the game's page in the start
  menu.

## Display

| Setting | Choices |
|---|---|
| Display Mode | Windowed, Borderless Window, Full Screen |
| Resolution | any your display offers |
| Frame Rate | 30, 60, 120, 144, 165, 240, your monitor's rate, Unlimited (default). The game's 30 fps logic is adapted, so it plays correctly at any rate. |
| V-Sync | On (default), Off |
| HDR | Off (default), On. Linux with an HDR display (for example gamescope with HDR). Experimental. |
| HDR Paper White | how bright white menus and text are in HDR (203 nits is standard) |
| HDR Highlights | how bright the brightest colours get in HDR, or Off (kept at paper white) |
| Brightness | brightens or darkens the 3D scenes' mid-tones; 0 (default) is the game as made, menus unchanged |
| Reduce Flashing | Off (default), On: holds back sudden bright flashes (some move animations); fades are unchanged |
| UI Area | 16:9 (default), or Full Width: menus and battles spread across a screen wider than 16:9 |

The menus' 3D views (trainer card, summary, Pokédex, ...) render at your full resolution instead of a stretched 720p.

On a screen wider than 16:9, the pictures that the game lays over the whole screen (the wipe into a battle, the background, grass and rocks at its start,
the colours and speed lines of moves) fill it too, unlike the original, which made them for 16:9 only. Streaks and colours are drawn wider, rows of grass
and rocks go on at both sides in their own size, and leaves, sparks and snow keep their shape and come from further out. 16:9 is as in the original.

## Graphics

**Upscaling**

| Setting | Choices |
|---|---|
| Render Scale | the quality modes: Native (100 %, the default and the original: no upscaler, the game's FXAA), Native AA (100 % through the upscaler, as anti-aliasing; FXAA then keeps only its colour grade), Ultra Quality (77%), Quality (67%), Balanced (59%), Performance (50%), Ultra Perf. (33%) - lower is faster, upscaled back to your resolution |
| Upscaler | from Native AA down (greyed out at Native): Auto, then the upscalers your system runs (DLSS, FSR 4, FSR 3, FSR 2, XeSS, MetalFX, STP - see below), FSR 1, Bilinear; `settings.ini` also takes `point`. One that stops running (another GPU) falls back to the next. FSR 1, Bilinear and Point do no anti-aliasing: at Native AA Auto's choice runs instead |
| FSR 4 Model | Full (default), or Lite (AMD's smaller, faster model, the one it gives the RX 6000 and mobile GPUs) - on Linux and Windows; on Windows a change applies at the next start (AMD's DLLs settle on a model when they load) |
| Sharpness | sharpening of the upscaled picture (FSR 4 / 3 / 2), or Off |

**Auto's order**: DLSS, FSR 4, FSR 3, FSR 2, XeSS, MetalFX, STP, FSR 1, Bilinear - the first that runs on the machine. Every
upscaler works in every mode from Native AA down. DLSS and XeSS are given the quality mode of the render scale - DLSS: DLAA (Native
AA), Quality (Ultra Quality and Quality: DLSS keeps the render inside its Quality range), Balanced, Performance, Ultra Performance;
XeSS: AA, Ultra Quality Plus, Ultra Quality, Quality, Balanced, Ultra Performance. MetalFX, the FSRs and STP take the render scale as
it is.

`settings.ini`: `render_scale=1` (Native) | `native_aa` | `0.77` | `0.67` | `0.59` | `0.5` | `0.33`; `upscaler=auto` |
`dlss` | `fsr4` | `fsr3` | `fsr2` | `xess` | `metalfx` | `stp` | `fsr1` | `bilinear` | `point`; `fsr4_model=full|lite`;
`fsr4_sharpness=0..1`.

What each platform offers (the rows hide what does not run on the machine):

| Upscaler | Windows | Linux | Mac |
|---|---|---|---|
| DLSS (DLAA at Native AA) | Unity's DLSS on NVIDIA RTX GPUs (Vulkan) | Lustre's DLSS module on NVIDIA RTX GPUs - `dlss/` beside the game: `liblustre_dlss.so` built from `native/lustre_dlss` with NVIDIA's DLSS SDK, plus NVIDIA's `libnvidia-ngx-dlss.so`; neither is in the repository or a release (NVIDIA's licence) | - |
| FSR 4 (Full / Lite, sharpness) | AMD GPUs FSR 4 supports (Lustre's plugin, Vulkan; AMD's DLLs loaded as they are, Lite chosen by the plugin's answer to their GPU question) | the same, through ffx-vk-linux | - |
| FSR 3, FSR 2 | AMD GPUs (Lustre's plugin) | AMD GPUs | - |
| XeSS | Unity's XeSS (Vulkan; DP4a GPUs, best on Intel Arc) | - (Intel ships no Linux library) | - |
| MetalFX | - | - | Unity's MetalFX |
| STP | Unity's STP | Unity's STP | Unity's STP |
| FSR 1, Bilinear | upscaling only | upscaling only | upscaling only |

DLSS and XeSS have not been tested with this version: there was no NVIDIA or Intel graphics card to test on.

FSR 4 runs on the AMD GPUs AMD's FSR 4 supports - RX 9000, RX 7000, RX 6000 and select mobile GPUs such as the Radeon 800M (the
Lite model is for the RX 6000 and mobile GPUs); other AMD GPUs get FSR 3 and 2. No RX 9000 card was there to test it on. On NVIDIA and Intel GPUs Lustre's FSR does not
start (its plugin makes the Vulkan device for AMD's runtime only). AMD's FidelityFX files come with Lustre in `fsr4/`, on Windows and
Linux alike; Windows also needs the Microsoft Visual C++ 2015-2022 Redistributable (x64), which AMD's DLLs are built with.

Battles are drawn with a stack of cameras: Lustre's FSR and Linux DLSS jitter the whole stack themselves; Unity's DLSS, XeSS and
STP get no jitter there (URP jitters only cameras without a stack), so they smooth battles less than the field.

**Quality**

| Setting | Choices |
|---|---|
| Shadow Quality | Original (default), High (sharper, smoother), Ultra (also softer edges away from objects) |
| Shadow Distance | x1 (default), x1.5, x2: how far shadows are drawn, times the game's own distance for each place |
| Mirror Reflections | Original (default), High: mirror-like floors and water at the 3D view's resolution |
| Texture Filtering | Original (default), Trilinear, 4x, 8x, 16x anisotropic: sharper textures on slanted ground |
| Water Reflections | Off (default), Subtle (like real water, mostly at low angles), Clear (the scenery plainly mirrored) |
| Water Quality | Original (default), Realistic (clear shallows, darker deep water, reflections at low angles, sun glints) |

**Effects** - all on, as in the original; each can be turned off: Anti-Aliasing (FXAA), Bloom (Off keeps the fog), Depth of Field (Off keeps the
haze and blurred menu backgrounds), and the move-animation effects Radial Blur, Chromatic Aberration, Feedback Blur, Color Effects (sepia,
inverted colours ...) and Screen Tint.

**Photo Mode** (off by default) - in battles: F8 or hold the right stick; the sticks move the camera, A takes a photo, B goes back.

**Field Camera** (on the Controls page) - Original (default), Free, or Free + wide. Free: turn it with the right stick, the middle mouse button or
two fingers on a touch screen; zoom with the wheel or a pinch; R3 / H / double tap resets.

## Sound

| Setting | Choices |
|---|---|
| Sound Output | On Linux, choose ALSA (default) or direct PulseAudio for the next launch. ALSA lets Wwise reconnect to the sound server after a stream loss. Direct PulseAudio can crash when a stream drops. The option warns you if no ALSA plugin can connect and the game falls back to PulseAudio. |

## Controls and input

- **Keyboard** - every key can be rebound (two keys per action) under Options > Controls > Keyboard Keys.
- **Controllers** - Xbox, PlayStation, Nintendo and other controllers, all through SDL: plug them in and out
  while playing, several at once, with rumble. Lustre brings SDL3 on Windows and the Mac and uses the system's SDL3 or SDL2 on Linux. If SDL
  cannot be loaded on Windows, Xbox controllers still work through XInput. No motion controls. Buttons can be rebound under
  Controller Buttons.
- **Button Layout** - Switch positions (the button in the Switch's spot), Xbox labels (the button with the same letter), or
  Custom.
- **Button Prompts** - the buttons the on-screen help shows: Switch (default), Xbox, PlayStation, Keyboard, or Auto (follows the keyboard or
  controller you used last).
- **Mouse** - in menus, messages and battles: left click = A (or the clicked hint), right click = B, wheel = up / down, hovering
  selects. In the options a click on an arrow or a value changes it. In the overworld: click the ground to walk there (hold to keep
  steering), click a person, sign or water to walk up and interact, hold the right button to run. The mouse works as the touch screen for the Pokétch, the fossil dig and the badge case.
- **Touch screens** - an on-screen stick and buttons in the overworld; menus and battles are tapped
  directly. Minimal mode (☰) hides the controls: tap to walk and talk, ☰ opens a menu with the other buttons. Swipe sideways to
  turn pages in windows with pages.
- **Text entry** - an on-screen keyboard you can type into (Enter = OK, Esc = cancel, Ctrl+V pastes), or use with a controller or
  the mouse.
- **Fast-forward** - a key (Tab, or clicking the left stick) with a **>> 4x** badge; Fast-Forward Speed 2x, 3x, 4x
  (default), 6x or 8x; Fast-Forward Key: Toggle (default) or Hold. The higher your frame rate, the closer you get to the full speed. Contests, Poffin cooking and movies always run at normal speed.
- **Automatic fast-forward** (option) - Key only, In battles, or Battles + text (not in contests or movies).
- **X menu** - adds Multiplayer, Music and Quit Game (quitting waits for a save in progress). With more buttons than two rows hold, it scrolls.

## Quality of life

On the Options window's Game and Controls pages, all off by default:

| Option | What it does |
|---|---|
| Instant text | text appears a whole line at a time; contests and timed scenes keep their pace |
| Auto-advance text | messages move on by themselves after a pause (Fast / Normal / Slow); a press still moves on at once |
| Running | Hold B (default) or Always: run without holding B, hold B to walk; the bike, surfing and ice work as before |
| Soft reset | L + R + − + + (keyboard Ctrl + R) restarts the game straight into your last save, without start menu, opening or title screen; what was not saved is lost |
| Save backups | see [Start menu and saves](#start-menu-and-saves) |
| Battle camera fix | the camera no longer cuts back to its default view after each move (Luminescent Platinum's fix) |
| Luminescent buttons | Pokétch on +, registered items on Y; Y no longer opens the Union Room question |
| Two-button Pokétch | ZL (keyboard Q) goes to the previous app; in the field ZL no longer acts as A; Pokémon apps show colours |

In the start menu under Options, and in game under Options > Extras:

| Option | Default | What it does |
|---|---|---|
| EXP Share (Luminescent: its own) | On, as in the original | Off: only the Pokémon that battled get Exp. Points |
| Reusable TMs (Luminescent: always on) | Off | a TM stays in your Bag when you use it |
| Reusable Rare Candies (Luminescent: its own) | Off | a Rare Candy stays in your Bag when you use it |
| Remember and rename (Luminescent: always on) | Off | a Pokémon in your party can remember moves and get a new name from its menu |
| Infinite Repel (Luminescent: its own) | Off | weak wild Pokémon stay away all the time |
| IVs and EVs in the Box | Off | as numbers instead of the Judge's words |
| IVs and EVs on the summary | Off | the stats page has a second view (**X**): it shows each stat's IV and EV as numbers too |
| Signs in battle (Lustre) | Off | a sign stays beside the name while a shiny or an Alpha is in battle, on both sides |
| Hidden Power's real type (Luminescent: always on) | Off | Hidden Power is shown with its real type |
| Bike music | On, as in the original | Off: the area's music plays on |
| Bump sound on people | Off | walking into a person sounds like walking into a wall |
| Fit big Pokémon (Lustre) (Luminescent) | **On** | the battle camera moves back while a very large battler, such as Wailord or Dondozo, is cut off or fills the picture |
| No clock penalty | Off | berries, the lottery and other daily events go on after the clock is changed |

## Gameplay options

In the start menu under Options, and in game under Options > Extras. All off by default. An option that belongs to another one stands under it, set
in a little, as soon as that one is on. Switched off, the other one hides it and keeps what you had chosen.

**Difficulty**

- **Level cap** (Luminescent: its own) - no Exp. Points or Rare Candies past the next Gym Leader's highest level.
- **Only Double Battles** - every Trainer battle in which both sides have two Pokémon.
- **No running away** - from wild Pokémon; escape items and moves like Roar don't help either.
- **No level catch penalty** (Luminescent: always on) - a wild Pokémon above your Pokémon's level is no harder to catch.
- **No levels mode** - stats follow your badges instead of levels (level 6 up to 53 with eight badges); levels still count for moves and
  evolution.

**Nuzlocke** - turn on **Nuzlocke**; its rules then appear:

| Rule | Choices (the first is the default) |
|---|---|
| A fainted Pokémon | Boxed, Released |
| First one in each area | On, Off |
| An area is | A named place, A map |
| Dupes clause | Evolution line, Species, Off |
| Shiny clause | On, Off |
| Nicknames | Always, Ask, Off |
| A whiteout | Ends the run, Continues |
| Items in battle | Any, No healing, One healing, Balls only |
| Pokémon Centers | Any, Once per town, None |
| Hard level cap | Off, On |
| Set battle style | Off, On |

**Music** (also in Luminescent; with this game's own songs, music you imported from other games, and files of your own)

- **Wild battles**, **Trainer battles**, **Gym Leader battles**, **Towns**, **Routes** and twelve more - **Original** (default), **My songs** or **Shuffle**.
  See [MUSIC.md](MUSIC.md).

**Day and night** (also in Luminescent)

- **Moving sun (Lustre)** - the sun moves all day, from its rise over noon to its setting, then the moon. Shadows turn and grow long in the
  morning and evening, the colours of light and sky change slowly, and each window and street lamp comes on at its own minute. Off: five
  fixed times of day, as in the original. Every place keeps the colours the original gave it.
- **A day lasts (Lustre)** - 24 hours (default: the game follows your computer's clock), or 24 minutes (as in Legends: Arceus and Legends: Z-A),
  72 minutes (as in Scarlet and Violet), 2 hours or a length of your own.
  - **Your own day (Lustre)** - with "Your own": from 10 minutes to 12 hours.
  - Battles and story scenes take no more of the day than they really last.
  - In multiplayer everybody has the host's time of day. Your own clock is back when you leave.
  - Wild Pokémon, evolutions, music and what people do follow the game's own clock, and berries and honey trees need less time.
  - While Lustre is closed, time goes on at its real speed.
  - What happens once a day, the day of the week and the date stay real: you get one lottery ticket a real day.

**Encounters and shinies**

- **Poké Radar perfect IVs** (Luminescent: always on) - a chain of 20 gives one perfect IV, and one more for every 20 up to 100.
- **Shiny look Underground** - shiny Pokémon in the Underground's hideaways look shiny before the battle.
- **Shiny odds** - 1 in 512, 1024, 2048, 4096, 8192, 16384 or 32768. The default is the game's own: 1 in 4096, in Luminescent 1 in 512.
  - It goes for the wild Pokémon you meet, visible ones and Alphas, raids, and the eggs your own Pokémon lay. In Luminescent the Shiny Charm
    improves every step by a quarter (1 in 410 by default).
  - The Underground (1 in 4096 in Luminescent too), long Poké Radar chains and eggs from parents of two languages or with the Shiny Charm have odds of their own.
    8192 and rarer make them rarer in the same proportion. The steps from 2048 to 512 help the Underground and these eggs in Brilliant Diamond and Shining Pearl.
  - Gifts and event Pokémon never get rarer than in the game itself, and no Pokémon you already have changes.
  - In multiplayer, more shiny Pokémon than the game's own count as a boost, fewer do not.
- **Statue types (Lustre)** (Luminescent) - Secret Base statues bring more Pokémon of their types to the hideaways, with Brilliant Diamond's
  rates, on top of the mod's even draw. Which Pokémon can appear, and how many, stays the mod's.
- **Visible wild Pokémon** - With random ones, or Only these: wild Pokémon walk about in grass and water, shiny ones in
  their shiny colours. **Visible at once**: 1-8 (4 by default).
  **Pokémon that chase you**: 0-100 % (25 % by default).

**Alpha Pokémon (Lustre)** - rarely, a wild Pokémon is much bigger and has glowing red eyes, three perfect IVs, a higher level and a move
from an egg or a tutor (a TM for species with neither).

- How often is up to you. The one that is visible then chases you. The second number is for encounters in grass and water with Visible wild
  Pokémon off, and always for the hook of any rod. One at a time: while a rare one is about, no other comes.

  | Setting | Visible | Encounters and rods |
  |---|---|---|
  | Very rare | 1 in 240 | 1 in 400 |
  | Rare | 1 in 120 | 1 in 200 |
  | Normal | 1 in 60 | 1 in 100 |
  | Often | 1 in 30 | 1 in 50 |
  | Very often | 1 in 15 | 1 in 25 |

  A save that had Alpha Pokémon on before there was a choice has Normal: the same as before.
- Never legendary, Great Marsh, Poké Radar, scripted or gift Pokémon.
- Caught, it keeps its size in battle and as a follower, its IVs and its move; its eyes are its own again. The summary shows an Alpha Mark, which
  goes along through Boxes, trades and exported saves (the original game shows an ordinary Pokémon).
- **Keep red eyes (Lustre)** - an Alpha you caught has the glowing red eyes as well: in battle, beside you, and on the pages that show its
  model, such as its summary and the Boxes. Only the look: switch it off, and its own eyes are back. With other players, everybody sees it their own way.
- **Sign in Boxes (Lustre)** - the sign on an Alpha's icon too, at the top right. A shiny one's sparkle is at the top left.
- A few Pokémon whose eyes are part of the body's picture, such as Zubat, only get bigger. The scenes of an Evolution, a trade and the Hall of Fame, and
  contests, show every Alpha with its own eyes.
- Its appearance sounds come from a National Dex made with Legends: Z-A or Legends: Arceus; without them it only cries.

**Livelier Pokémon (Lustre)** - the Pokémon walking with you looks around, eats, rests and falls asleep when you stand still, reacts to you by
its friendship and health, and hops down ledges after you.

- Visible wild Pokémon do the same. Most sleep at night, Ghost and Dark types and other night owls by day. A sleeping one notices nobody;
  touch it and its battle starts.
- **Best with a National Dex**, which brings most of the motions from the newer games. Without one it still works, but a Pokémon only has what
  its original model can do: a small gesture, being pleased or annoyed, eating, dozing and hopping, and not every Pokémon has all of them.
- Encounters, scripts and link play stay as they are.

**Cheats** (in game only, for the session, never saved) - No random encounters, Every ball catches, Wild Pokémon are shiny, Catch trainers'
Pokémon, Add money (up to 999,999 in all).

## Randomizer

Start menu → a game → Randomizer; works with the base games, Luminescent Platinum and the National Dex.

- Wild Pokémon: globally, per area, or off; how far species may stray (close, loose, wild, anything, custom range); keep
  evolution stages; allow legendaries.
- Trainers' Pokémon, by area and level, with or without random wild ones; they know the moves of their level.
- Items: what lies about and what people give, by area. Key items and fossils stay, and a TM becomes another TM.
- Starters (off, first stage, any), static encounters, gift Pokémon.
- Levels: wild and trainer levels from −50 % to +100 %, and the level from which Pokémon are fully evolved (30-60).
- Reshuffle draws a new seed. The settings and seed belong to the save; in multiplayer everyone uses the host's.

## Mods

- **Adding** - start menu → Mods → Add a mod: an archive (`.zip`, `.7z`, `.rar`, `.tar`) or a folder with `romfs/` (and maybe
  `exefs/`), converted once when added. Without a file picker, put it in `mods/` next to the game.
- **Managing** - on / off per mod, load order for data mods, use a data mod with another game, delete.
- **Luminescent Platinum 2.2F** - recognised and run natively (its code is never run), as a game of its own with its own saves.
- **Reformed Platinum** and **Coronet Platinum** - games of their own on top of Luminescent Platinum.
- **Dechibified Platinum** (up to 2.0.0) - full-size character models; furniture and doorways raised to match; its character packs fill the
  Characters page (choose which character takes each outfit slot, with a turning 3D preview).
- **Data mods** - romfs-only mods; Lustre suggests which game a mod belongs to. Code mods other than Luminescent Platinum's are
  used for their data only ("code left out").

## National Dex (add-on for Luminescent Platinum)

Off until you import it. Lustre makes it from your own copies of other Pokémon games.
[Which game adds what](../README.md#national-dex) · [Import guide](NATIONAL_DEX.md)

**What it brings**

- Up to all 1,025 species with regional forms, the newer generations' moves and abilities, cries, icons and a rebalance.
- Later Pokémon in the wild and the Grand Underground, later fossils, and the later games' ways to evolve, with their items.
- [Items that change a form](NATIONAL_DEX.md#items-that-change-a-form), such as the Reveal Glass, and
  [fused Pokémon](NATIONAL_DEX.md#fused-pokémon) (Kyurem, Necrozma, Calyrex). Take fused Pokémon apart before you move a save to a Switch.
- Pokédex pages for each form, models of their own for females that look different, and extra animations from the games you add.

**Its options**

- **Trade evolutions** - Luminescent's way (default: by level or item) or By trading.
- **Palafin evolution** - Level 38 (default), or Level 38, together: only while another player is in your session.
- **Distortion rifts per day** - 6 by default; 3, 9, 12 or Off. Once you are Champion, tears open in the air across Sinnoh, a new set every day.
  - Nothing tells you where. Professor Rowan in Sandgem Town gives you the Griseous Flute; with it Giratina opens or closes a tear, and you
    can step through into the Distortion World.
  - One Pokémon waits there: a legendary or mythical Pokémon or Ultra Beast, a Paradox Pokémon, or a fully evolved Pokémon with high potential.
    Paradox Pokémon are found only here.
  - The tear of a legendary or a Paradox Pokémon stays open, so you can meet it again; the others close after one battle, and a new one
    opens elsewhere. Legendaries you have not caught yet come first. A Pokémon whose forms need an item, such as Kyurem, hands it over once
    ([the list](NATIONAL_DEX.md#items-that-change-a-form)).
  - Rifts are each player's own, also in a multiplayer session.
- **Raids at rifts (Lustre)** (Lustre extension, off by default, needs Scarlet or Violet in the National Dex). On, an open tear also asks whether you want to **Start a raid**: you
  and three computer partners against the one Pokémon behind the tear. Meeting it alone stays as it is.
  - Choose **Normal** (the boss at Lv. 75) or **Hard** (Lv. 90: it sometimes moves twice in a turn, its shield is tougher and it does more besides),
    then one of your Pokémon. It fights healed, with its own moves and held item. Your party stays as it was: no Exp. Points, no lost items.
  - Everybody together has 15 turns; a Pokémon that faints is back a turn later, and if it was yours, it costs one of them (with other players the
    cost is shared: a raid of three loses one turn for every three such faints, begun threes count). In place of the Bag there are three
    **cheers**: for attack, for defense, or to heal everybody.
  - Below part of its HP the boss puts up a shield. Best against it are your Tera type, a Z-Move or a Mega Evolution. A Pokémon that
    can't Terastallize builds up **focus** with every attack that hits, and gets through better once it is full. So a raid can be won with
    Mega Evolution, Z-Moves and Terastallization on or off.
  - Win, and you catch it for certain, at Lv. 75 at most, with moves its species knows. Run out of turns, and the rift pushes you out: you don't
    black out, and the tear stays open.
  - A raid does not start when your party and Boxes are full, or when a Nuzlocke run would not allow the catch. A Pokémon that faints in a raid
    is not lost in a Nuzlocke run.
  - The shield, the cheers and the end of a raid look as in Scarlet and Violet, with scenes from your own copy. While your National Dex has none of them, the
    option is off and greyed out and says what is missing; rifts work as ever. If you had it on, it is on again once the scenes are there.
  - In a multiplayer session the tear also asks who should come along: computer partners, your team, or everybody near. The others see a row on the screen for
    30 seconds, join with **A** from where they stand and choose one Pokémon. You can begin sooner with **A** or call it off with **B**; up to four play, computer partners
    take the places left. Everybody who wins throws a ball of their own and catches their own copy, also somebody who has not become Champion yet.
  - Everybody in a raid needs the raid scenes of Scarlet or Violet; whoever lacks them is told so before it starts, and so are you.
  - If the connection breaks during a raid, it ends for all, and everybody has what they had before it.
- **Remember folders (Lustre)** (Lustre extension, on by default, National Dex page): the dump folders of a finished import
  stay in this computer's settings, so a newer Lustre can update an older National Dex at start. **Forget saved folders**
  removes them. See [Remembered dump folders](NATIONAL_DEX.md#remembered-dump-folders-lustre-extension).
- **Pokémon HOME colors** is off by default. Every imported Pokémon and form always has colours fitted to Pokémon HOME, normal and
  shiny. On, the game's own Pokémon, No. 1 to 493, get them too. Restart the game after changing it.

**Terastallization**

- **Terastallization** is off by default. Choose **Each Pokémon's own**, its primary type, or one type for all of your Pokémon. It is its own group and does not need Mega Evolution.
  It needs a National Dex made with Scarlet or Violet. Use it in offline single battles, team battles (**Team up**) and raids: press **R** in the move list, once per battle. There is
  no Tera Orb: nothing has to be found, and nothing has to be recharged at a Pokémon Center as in Scarlet and Violet. Native Terapagos can Terastallize.
- **Each Pokémon's own**: every Pokémon has a Tera type of its own, one of its types at first. It stays when the Pokémon evolves, is traded or changes its
  form, and the summary shows it beside its types.
- **Tera Shards** change that type. Raids and wild Terastallized Pokémon leave them. Use 50 of one type from their own pocket in the Bag, **Tera Shards**.
  Ogerpon and Terapagos have a fixed type, and an Egg takes none. The pocket is there while the option is set to each Pokémon's own type.
  Ogerpon uses the Tera type of its current mask. Update National Dex to install all four active mask forms.
  Pokémon transformed into Ogerpon or Terapagos and Pokémon eligible for a competing transformation are excluded. As in Violet, a move of the Tera type has at
  least 60 power; multi-hit moves, moves with raised priority and moves whose power varies keep their own. As in Violet,
  type-changing moves (Soak, Reflect Type, Conversion, Forest's Curse, Trick-or-Treat, and Burn Up's or
  Double Shock's type loss) fail on a Terastallized Pokémon. Limits:
  - Opponents Terastallize only with **Trainers Terastallize**, below. Wild ones only with **Wild Tera Pokémon**, below.
  - **Short** (Transformation animations) plays the end of Violet's activation scene: your trainer throws the orb in
    Violet's own close shot, then on the battle camera the orb's burst, the crystal and its shattering, and the crown's
    appear effects. **Off** changes the form at once.
  - When a Terastallized Pokémon faints, the imported timeline controls the crown fade, flash, sparks and falling
    crystal fragments. **Newer move look (Lustre)** adds the star filter where the timeline calls for it.
    **Full** also uses the imported camera, collapse and trainer reaction. It uses the Pokémon’s own ball
    for the return when there’s a matching model and the required effects are installed. Otherwise the base
    game handles the return. **Short** and **Off** keep the base game’s faint animation and recall.
- Dynamax remains unavailable.

**Wild Tera Pokémon (Lustre)** (Luminescent Platinum) - rarely, a wild Pokémon is Terastallized from the start, as in Scarlet and Violet. Off by default, with the same
steps as Alpha Pokémon above. Needs the Terastallization option set to each Pokémon's own type and a National Dex made with Scarlet or Violet.

- A visible one walks about in its crystal with pieces of its type around it. They come where Alphas do, one at a time, and are never an Alpha as well.
- Each place has one type a day, any of the 18, so whoever needs shards of one type can look for a place that has it today.
- It has three perfect IVs, a higher level and, if it can learn one, an attack of its Tera type.
- **The fight:** its crystal is there from the start. No hit takes it below a quarter of its HP. At the end of the turn in which it came down to that, the crystal
  breaks, even if its Leftovers healed it a little: it has its own types again and can be caught. A Poké Ball before that is refused and
  stays in the Bag. One-hit-KO moves do nothing to the crystal; poison, weather and its own recoil can still make it faint.
- Caught, it keeps its Tera type. Caught or beaten, it leaves five Tera Shards of its type; in a team battle each of you gets them. Running away leaves nothing.
- For a Champion one in ten is **Stellar**: ten Stellar shards, and Stellar when caught.
- Without the files from Scarlet or Violet there are none.

## Mega Evolution, Primal Reversion and Battle Bond

This group also has Ultra Burst, Z-Moves and the options for how these scenes look.

**This is a proof of concept.** The transformations work, but the game has not been balanced for them. Most of the items have no place in the
story yet, so for now they are simply in your Bag:

| Item | For | Where to get it today |
|---|---|---|
| Mega Ring | Mega Evolution | Fantina, Hearthome Gym |
| Z-Power Ring | Z-Moves, Ultra Burst | in your Bag from the start (Key Items) |
| Gengarite | Mega Gengar | Fantina, together with the Ring |
| none: the move Dragon Ascent | Mega Rayquaza | - |
| all other Mega Stones | their Pokémon | in your Bag from the start (Mega Stones pocket) |
| Red Orb, Blue Orb | Primal Groudon, Primal Kyogre | in your Bag from the start (Mega Stones pocket) |
| Z-Crystals, Ultranecrozium Z | Z-Moves, Ultra Necrozma | in your Bag from the start (Z-Crystals pocket) |
| none (Tera Shards change a Pokémon's type) | Terastallization | raids at rifts, wild Terastallized Pokémon |

The items come with a National Dex that has Mega Evolution, once, in a new game and in a save you already have. An item you have anywhere (in the
Bag, held by a Pokémon in your party, in the Boxes or in the Day Care) is not given again; a later import that knows more stones adds only
those. They fill two pockets of their own, **Mega Stones** and **Z-Crystals**. If you play without the National Dex, the pockets and the items are
not shown; your save keeps them, and they are back when the National Dex is. Before you move a save to a Switch, take the stones and crystals
off your Pokémon: a Switch without them does not know these items.

Places in the story for them, trainers that use them and the balance are on the [roadmap](ROADMAP.md). Help is very welcome.

In Luminescent Platinum, open **Mods → National Dex** and include **Legends Z-A** in your [import](NATIONAL_DEX.md): only it has
all 97 Mega forms and the full transformation scenes. **Let's Go**, **Ultra Sun** and **Ultra Moon** have the 48 older ones. Include **Ultra Sun** or **Ultra Moon** for Z-Moves,
Ultra Burst with Ultra Necrozma, Ash-Greninja, the Battle Bond water sequence and the three Primal weather effects. Import all your sources together.
Then turn on **Mega Evolution**, **Z-Moves** or **Terastallization** in the game options. Each has its own switch, and all of them start off.

- **Get the Mega Ring.** Defeat Fantina in Hearthome Gym to receive the Ring and Gengarite. If you already have
  the Relic Badge, talk to her again. She gives them only with the National Dex, whether or not the option is on.
- **Choose a move.** Give a compatible Pokémon its Mega Stone. In battle, a bar above the moves shows what the Pokémon can do. Press **R**, or
  click or tap the bar, before choosing a move. Press again to cancel. Rayquaza needs Dragon Ascent instead of a stone.
  Each trainer gets one Mega Evolution per battle. Switching keeps the form. Fainting or finishing the battle restores
  the original form. Wild Pokémon never Mega Evolve.
- **Opposing trainers** Mega Evolve whenever they can, but Luminescent Platinum gives none of them a Mega Stone. That leaves
  Champion Cynthia's teams at level 100 with a Rayquaza that knows Dragon Ascent. With the trainer options below, strong trainers use all three.
  Other players in link battles can use both.
- **Primal Reversion** happens on entry for Kyogre holding the Blue Orb and Groudon holding the Red Orb.
  It leaves your Mega Evolution available. Heavy rain, extremely harsh sunlight and strong winds have separate field effects.
- **Ultra Burst** - a Necrozma fused with Solgaleo or Lunala that holds Ultranecrozium Z becomes Ultra Necrozma: press **R** in the move list, as
  for Mega Evolution. It can then use its own Z-Move.
- **Battle Bond** activates when a bonded Greninja knocks out an opponent and the battle continues.
  Ash-Greninja's Water Shuriken strikes three times at 20 power per hit. The change lasts through switching.
  Fainting ends it, and reviving Greninja does not give it another transformation. Before Battle Bond activates,
  a bonded Greninja holding Greninjite can Mega Evolve instead.
- **Battle Bond Greninja** is an optional Lustre addition, on by default once Mega Evolution is on. It does not appear in a multiplayer session. Once you have the Mega Ring, check Route 226
  from 8 pm to 4 am. On one day in seven on average, a message announces Greninja. Surf up to the sea rock and
  press **A**. This level 36 Greninja can be shiny. If you flee or knock it out, another day can bring it back.
  You can catch it once per save. Trading for one does not use up the encounter.
- **Z-Moves** have their own switch, which also stands for Necrozma's Ultra Burst. They use a compatible move, a held Z-Crystal and the Z-Power Ring. The import needs a complete Ultra Sun or
  Ultra Moon. Each trainer can spend Z-Power once per battle.
  Z-Growl raises Defense by one stage and Z-Splash raises Attack by three. Both keep the original move slot.
  Every damaging signature Z-Move can be used, with its Ultra Sun effect: Guardian of Alola takes three quarters of the
  target's HP, Genesis Supernova sets Psychic Terrain, Splintered Stormshards clears terrain. Extreme Evoboost (Eevee
  holding Eeveium Z, from Last Resort) raises all five stats by two stages. Each signature Z-Move plays its own Ultra Sun
  scene, including Extreme Evoboost and the separate Lycanroc, Necrozma and Kommo-o variants. Some special status
  effects are still in development.
- **More Z-Moves (Lustre)** is an optional Lustre addition, off by default. Damaging moves from after Ultra Sun become
  their type's Z-Move. The import works out their power from Ultra Sun's own moves of the same power. Status moves
  without a Z effect in Ultra Sun, and moves whose Ultra Sun counterparts disagree, stay without one.
- Under **Transformation animations**, choose **Full** (default), **Short** or **Off**. Off changes the form immediately.
  Turning off battle effects also skips the sequence.
- **Fit Mega scenes (Lustre)** is off by default. The short Mega Evolution scene keeps the field camera and its
  shakes. The full reveal uses the imported camera movement. Turn the option on to frame the shell in the short scene,
  fit the new form during the full Mega reveal and adjust the field view after Mega Evolution or Primal Reversion.
- **Newer move look (Lustre)** (National Dex group) is **on by default**, because these moves have no look of
  their own in this game. Scarlet and Violet move effects and Tera crowns get Violet's bloom and tone curve, and Legends
  Arceus move effects get Arceus's glow and highlight roll-off; off gives them this game's bloom. Other frames keep this game's bloom either way.
- **Z-A scene glow (Lustre)** is off by default. It gives Mega Evolution and Primal Reversion scenes from Legends Z-A that game's glow.
- **Mixed gimmicks (Lustre)** is off by default. Normally a Pokémon that Mega Evolved, holds a Mega Stone, orb or Z-Crystal, or
  Terastallized uses no other of them. With the option on, one Pokémon can use more than one; each is still once per battle.
  The bar above the moves then shows a symbol for each. **R** goes to the next one, and a click or a tap on a symbol takes that one.
- **Gen 9 Illuminate** (National Dex group) is off by default. On, the Ability Illuminate also keeps accuracy from falling and ignores
  higher evasiveness, as in the newest games.
- **Trainers Mega Evolve**, **Trainers use Z-Moves** and **Trainers Terastallize**, one switch in each group, are off by default. On, Gym Leaders,
  the Elite Four, Cynthia, your rival and Team Galactic's commanders and boss use it too, each once per battle:
  - The highest-level Pokémon that has a Mega Stone holds it and Mega Evolves in its first turn. This starts once you have the Mega Ring.
  - The next one with a fitting move holds the Z-Crystal for it, and keeps the Z-Move for a target that is not nearly beaten.
  - The next one Terastallizes with its first attack, into one of its own two types. Single battles only.
  - The stone or crystal replaces the item that Pokémon usually holds. Other trainers and wild Pokémon stay as they are, and so do the teams
    in a multiplayer session. Levels and teams are not adapted to it.
- **Link battles** lock the Mega Evolution and Z-Moves rules for the session.
  Each trainer needs their own Mega Ring, and for Z-Moves their own Z-Power Ring. Each game reports to the host which of them its trainer has.
  A modified client can misreport ownership, so play with people you trust. See [multiplayer security](MULTIPLAYER_SECURITY.md).

## Multiplayer

- X menu → Multiplayer, with four pages:
  - **Host** - session name, port, password, shown on the LAN or hidden, 2-16 players, Cheats allowed or not (default), Boosts allowed (default) or not
    (better shiny odds, Poké Radar IVs), join code.
  - **Join** - code and password, or a session on the LAN.
  - **Players** - who is in the session, muting a player (chat and emotes), players you allowed or blocked, invites (A accepts, B declines), your player id.
  - **Profiles** - up to 10 host setups.
- The Join page keeps the sessions you joined, favourites first: join again without a new code, even after the host has started a new
  session. **Remember password** (off by default) keeps the password. The page tells you when somebody else is at that address.
- First-time joiners wait for the host's Allow / Deny / Block; the answer is remembered.
- Together: see each other in the region, with outfits and partner Pokémon, and on the Town Map, chat (T), trade and battle (single or double) by
  talking to another player, twelve emotes above your head for everyone near (the L button in the field: E, LB or the touch L; or Emote
  when you talk to somebody), and the game's own link features - Union Room, link battles, the Colosseum, the Underground and secret bases, contests.
- **Team up** - two players fight wild Pokémon and Trainers together, on one side, each with their own Pokémon. Talk to a player, or choose them on
  the Players page, and pick Team up.
  - When one of you meets wild Pokémon or a Trainer and the other is close by, the other presses A to join. No answer within 10 seconds, or B: you
    battle alone.
  - To answer an invitation (team, trade or battle), press A in front of the player who sent it, or use the Players page. It waits 60 seconds.
  - A second wild Pokémon appears, so each of you faces one. An ordinary Trainer's Pokémon are split into two; a Trainer with a single Pokémon,
    Gym Leaders, the Elite Four, rivals, legendary Pokémon and story battles stay for one.
  - Everyone keeps their own: experience, items used, prize money, Pokédex, and the Pokémon they catch. If all of yours have fainted you black out, even
    when your partner wins.
  - If the connection is lost, your Pokémon are as they were before the battle, and what you caught is yours.
  - Mega Evolution and Z-Moves work with each player's own rings, and a Nuzlocke run with its own rules. Terastallization works too, for
    each player who has it on, into the type that player's option says; both games need its files from Scarlet or Violet.
  - A visible wild Pokémon that both of you see can be fought together as well. If your partner is busy, you wait 25 seconds for them there, a minute
    otherwise. Behind a rift everybody battles alone.
- Everyone needs the same version of Lustre, the same mods and the host's rules. Brilliant Diamond and Shining Pearl play together. Friends may have
  made their National Dex from different games: Lustre compares the teams before a battle and names the Pokémon that don't match.
- With **Visible wild Pokémon** on, everyone in the same area sees the same ones: species, shiny ones, Alphas, and where they walk, sleep or chase.
  Whoever touches one first battles it; for the others it stands there and cannot be touched. Beaten, caught or fled, it is gone for everyone;
  after a defeat or an escape it walks on. Leave the session, and those you see stay with you.
- Everyone plays with the host's randomizer until the session ends.
- Encrypted connections; each host is identified by its own key. Internet play needs the host's port and the one after it
  (UDP 7777 and 7778) reachable, and your internet address in the join code ([how](../README.md#multiplayer)); there is no list of internet sessions.

## Mystery Gift from files

Wonder card files (`.wb8`) in `gifts/` are received through the game's Mystery Gift → Get via Internet.
