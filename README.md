# Lustre

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/logo_for_dark.png">
  <img alt="The Lustre logo: an L of platinum holding a drop of diamond and pearl" src="docs/images/logo_for_light.png" width="480">
</picture>

**Pokémon Brilliant Diamond and Shining Pearl, running natively on PC - built from your own copy of the game.**

Lustre turns your own dump of the game into a standalone PC game: no emulator, the game's own logic running as .NET code, at
any resolution and frame rate, with mouse, keyboard, controller and touch support. [What it adds](#what-lustre-adds) is below;
the complete list is in [docs/FEATURES.md](docs/FEATURES.md).

**Download Lustre:** [1.2.1 for Linux](https://github.com/Lustre-BDSP/Lustre/releases/tag/release-1.2.1) and the Steam Deck · [1.2.0 for Windows, Macs with Apple silicon and Android](https://github.com/Lustre-BDSP/Lustre/releases/tag/release-1.2.0)

[What is new](docs/RELEASE_NOTES.md#new-in-120) · [Discord](https://discord.gg/z83q3hY3aD)

<a href="https://recomplauncher.com"><picture><source media="(prefers-color-scheme: dark)" srcset="https://recomplauncher.com/assets/press/launcher/badge-light.svg"><img alt="Get it on RecompLauncher" src="https://recomplauncher.com/assets/press/launcher/badge-dark.svg" height="48"></picture></a>

> **No game files are included.** Lustre contains none of the game's assets and none of its code. You need your own legally
> obtained copy of Pokémon Brilliant Diamond or Shining Pearl.

| | |
|---|---|
| <a href="https://github.com/Lustre-BDSP/Lustre/releases/download/previews/02_inside_a_rift.jpg"><img alt="Inside a distortion rift" src="https://github.com/Lustre-BDSP/Lustre/releases/download/previews/02_inside_a_rift.jpg" width="410"></a><br>Inside a distortion rift | <a href="https://github.com/Lustre-BDSP/Lustre/releases/download/previews/04_livelier_wild_pokemon.jpg"><img alt="Livelier wild Pokémon" src="https://github.com/Lustre-BDSP/Lustre/releases/download/previews/04_livelier_wild_pokemon.jpg" width="410"></a><br>Livelier wild Pokémon |
| <a href="https://github.com/Lustre-BDSP/Lustre/releases/download/previews/10_music_import.jpg"><img alt="Music from other games: choose what to import" src="https://github.com/Lustre-BDSP/Lustre/releases/download/previews/10_music_import.jpg" width="410"></a><br>Music from other games: choose what to import | <a href="https://github.com/Lustre-BDSP/Lustre/releases/download/previews/11_music_choice.jpg"><img alt="Your own songs for Gym Leader battles" src="https://github.com/Lustre-BDSP/Lustre/releases/download/previews/11_music_choice.jpg" width="410"></a><br>Your own songs for Gym Leader battles |

[More pictures and three short clips](docs/PREVIEW.md)

## Contents

- [What Lustre adds](#what-lustre-adds)
- [Project status](#project-status)
- [What you need](#what-you-need)
- [Getting started](#getting-started)
- [The start menu and your saves](#the-start-menu-and-your-saves)
- [Settings](#settings)
- [Controls](#controls)
- [Gameplay options](#gameplay-options)
- [Randomizer](#randomizer)
- [Mods](#mods)
- [National Dex](#national-dex) · [Mega Evolution, Z-Moves and Terastallization](#mega-evolution-z-moves-and-terastallization)
- [Multiplayer](#multiplayer)
- [Mystery Gift from files](#mystery-gift-from-files)
- [Where things are stored](#where-things-are-stored) · [Updating](#updating)
- [Reporting a problem](#reporting-a-problem)
- [For developers](#for-developers)
- [Legal](#legal) · [License](#license) · [Credits](#credits)

## What Lustre adds

- **[Picture](#settings)** - any resolution, high frame rates, ultrawide menus and battles, upscalers (DLSS, FSR, XeSS and others), better
  shadows, water and textures, HDR on Linux, a free field camera and a photo mode for battles.
- **[Controls](#controls)** - mouse, keyboard, controllers and touch screens, your own key and button bindings, click to walk, fast-forward.
- **[Saves](#the-start-menu-and-your-saves)** - the Switch's own format, import and export, backups; a replaced or deleted save is kept.
- **[Quality of life](#gameplay-options)** - instant text, always running, soft reset, reusable TMs, Infinite Repel and more.
- **[New ways to play](#gameplay-options)** - a [randomizer](#randomizer), Nuzlocke rules, a level cap, a mode without levels.
- **[A livelier Sinnoh](#gameplay-options)** - visible wild Pokémon, Alpha Pokémon, and Pokémon that look around, eat and sleep.
- **[Mods](#mods)** - Switch mods as you downloaded them; Luminescent Platinum is a game of its own, with its own saves.
- **[National Dex](#national-dex)** for Luminescent Platinum - up to all 1,025 species, made from the other Pokémon games you own,
  with [Mega Evolution, Z-Moves and Terastallization](#mega-evolution-z-moves-and-terastallization), distortion rifts and raids.
- **[Multiplayer](#multiplayer)** - over the local network or the internet: walk around together, chat, trade, battle, and team up.
- **[Mystery Gift](#mystery-gift-from-files)** from wonder card files.

Nearly everything that changes the game is an option and starts switched off. The texts below say which options start switched on.

## Project status

Lustre is a work in progress. What that means for you today:

| | Status |
|---|---|
| Linux (x86_64) | Supported, and where nearly all testing happens. Vulkan only. |
| Windows 10/11 (x64) | **Lightly tested:** in a virtual machine, through Wine and on a few PCs. Reports are very welcome. Vulkan only (no Direct3D, by design). |
| macOS 12 or later, Apple silicon | **Limited testing,** on one Mac (M1, 8 GB). There may be rendering issues the further you get in the game. Uses Metal. Reports are very welcome. |
| Android 10 or later (64-bit) | **New, and lightly tested:** Brilliant Diamond was played on one real device, an AYN Thor with Android 13. The app is an `.apk`; the game comes from your own copy, made ready on a computer or on the phone: [Lustre on a phone](docs/PHONES.md). Reports are very welcome. |
| iPhone and iPad | **Not released yet.** It is being tested. |
| Brilliant Diamond 1.3.0 | Supported. |
| Shining Pearl 1.3.0 | Supported. A first start from either game works; the other can be added later. |
| Ready-made downloads | On this repository's **Releases** page, for Linux, Windows, Macs and Android (Linux: a `.tar.gz`, or an `.AppImage` with the same files, which makes a folder `Lustre` beside itself). What is new and what is known to be wrong: [release notes](docs/RELEASE_NOTES.md). |
| Main story | Plays through on PC; please report anything that breaks. |
| Multiplayer | New. Two PCs have walked around together over the internet; battles, trades and raids were tested with several copies on one PC. Reports from real networks are very welcome. |
| National Dex | Optional, for Luminescent Platinum. Lustre makes it on your PC or Mac from your own copies of other Pokémon games. |

## What you need

- **A PC** running Windows 10/11 (64-bit) or Linux (x86_64), with a GPU that supports Vulkan, or **a Mac** with Apple silicon and macOS 12 or later.
  About **8.5 GB** of free disk space for the converted game, on a disk that is not FAT32 (such a disk holds no file over 4 GB), plus the game itself. The first start needs about **3.5 GB of
  free memory** (8 GB of RAM is comfortable; with less it uses fewer workers and takes a little longer). Controllers on Linux
  need SDL3 (or SDL2) installed. The [National Dex](#national-dex) needs 9 to 14 GB more.
- **Your own copy of Pokémon Brilliant Diamond or Shining Pearl, updated to version 1.3.0**, dumped from your own Switch
  with your own dumping tools. Lustre needs it as **two extracted, decrypted folders** side by side in one folder:
  - `exefs/` - the game's program files (`main`, `main.npdm`, `rtld`, `sdk`, `subsdk0`);
  - `romfs/` - the game's data.

  A `.nup` file with the game and its 1.3.0 update works too; it is read as it is and needs no more room. An encrypted package (`.nsp`, `.xci`, `.nsz`, `.xcz`) is not accepted, and neither is a dump without the 1.3.0 update -
  Lustre tells you which is the problem. How to dump the game is not covered here. Lustre never decrypts anything and never
  needs keys.

You can have both editions: convert Brilliant Diamond first, then add Shining Pearl from the command line with
`--prepare --dump <its folder>`, which only adds what differs.

## Getting started

1. **Start Lustre** - `Lustre` on Linux, `Lustre.exe` on Windows - from a folder you can write to: Lustre keeps everything it
   makes in that folder (see [Where things are stored](#where-things-are-stored)). The first time, it opens a short setup screen.
   On Windows, SmartScreen can block `Lustre.exe` because it is not signed and you downloaded it. Choose **More info**, then
   **Run anyway**; or right-click the downloaded ZIP, open **Properties**, tick **Unblock** and unpack it again.
   On a Mac, unpack the ZIP, put **Lustre** wherever you like, for example into Applications, and open it. macOS stops it the first time because
   it is not notarized: open **System Settings**, **Privacy & Security**, and choose **Open Anyway**.
2. **Pick the folder that holds `exefs/` and `romfs/`**, or your `.nup` file (type it, or use **Browse...**), then press **Convert and play**.
3. Lustre converts your copy of the game into a `data/` folder next to itself. It only reads your dump - nothing in it is
   changed. Code generation and asset conversion take about 10 minutes on first start on a 12-core Linux PC, and about 17 minutes
   in a Windows virtual machine; you can press **Stop** and it continues where it
   left off next time.
   Already prepared the game with this version of Lustre on another computer with the same system? Press **I have a prepared
   file...** instead and choose your `Brilliant Diamond.lustre` or `Shining Pearl.lustre`: that takes a minute, and your dump is not needed.
4. The game starts. From then on, Lustre opens straight into the [start menu](#the-start-menu-and-your-saves).

> Lustre builds the game from **your** dump on **your** machine. Never share the files in `data/` or a build that
> contains it - that is the game's copyrighted content.

**With [RecompLauncher](https://recomplauncher.com):** it asks for your copy of the game, prepares it and starts it. Brilliant Diamond and Shining
Pearl are two games there, and you can add the second one later. Lustre's start menu, with the mods and all options, is under **Play opens**.
Everything Lustre writes is then in the folder `recompdata` inside the launcher's Lustre folder.

## The start menu and your saves

Before the title screen, Lustre shows a start menu. Its pages are tabs at the top left; **L** and **R** turn them, or click one:

- **Games** - Pokémon Brilliant Diamond, Pokémon Shining Pearl, and each game mod you added (for example Luminescent Platinum), with the
  save of the chosen one: where you are, your badges, your party.
- **Mods** - add, order, enable, disable and remove [mods](#mods), and import the [National Dex](#national-dex).
- **Characters** - choose player characters from character packs, with a turning 3D preview (shown when you have a pack installed).
- **Options** - the [gameplay options](#gameplay-options) of each game. What you changed is red.
- **Music** - [music from other games](docs/MUSIC.md) and of your own.
- **Updates** - what an update could make better with your original game files. A red dot marks it when there is something.

**+** quits. Each game has these buttons:

| Entry | What it does |
|---|---|
| **Start** | Plays this game. |
| **Start by itself** | On: next time, skip the start menu and play this game straight away. |
| **Randomizer** | The [randomizer](#randomizer) settings for this game. |
| **Import save** | Pick a `SaveData.bin` to use as this game's save. |
| **Restore backup** | With **Save backups** on: lists the backups; choose one to make it the save. |
| **Export save** | Copies the save to `saves/exported/<game> <date>/`. |
| **Delete save** | Asks first, then starts this game fresh. |

**Your saves are never lost.** A save that is replaced or deleted is moved to an `earlier saves/` folder next to the saves, with
the date and the reason. Saves use the Switch's own format, so they move to and from a console's save tools unchanged. Each game
(and each mod played as a game) has its own saves. With **Options > Game > Save backups** on, Lustre also keeps copies of your
last 5 saves and one for each of the last 7 days. If a save is missing or empty but its backup holds a game, Lustre asks before it
starts: **Restore the backup** or **Start a new game**.

To skip the start menu every time, set **Options > Game > Start menu: Skipped** in game - the game you played last starts
directly.

## Settings

The game's Options window has pages: **Game, Sound, Display, Graphics, Controls, Extras**. Switch pages with **L / R**, by
clicking a tab, or by swiping sideways. Changes apply when you confirm "save these settings?".

**Display**

| Setting | Choices |
|---|---|
| Display Mode | Windowed, Borderless Window, Full Screen |
| Resolution | any your display offers |
| Frame Rate | 30, 60, 120, 144, 165, 240, your monitor's rate, or Unlimited (default). The game's 30 fps logic is adapted, so it plays correctly at high frame rates. |
| V-Sync | On / Off |
| HDR | Off (default) / On - Linux with an HDR display only (for example under gamescope with HDR enabled). Experimental. |
| HDR Paper White / Highlights | how bright white menus and text are in HDR (203 nits is standard); how bright the brightest colours get, or Off |
| Brightness | brightens or darkens the 3D scenes' mid-tones; 0 (default) is the game as made, menus unchanged |
| Reduce Flashing | Off (default) / On - holds back sudden bright flashes, such as some move animations; fades are unchanged |
| UI Area | 16:9 (default), or Full Width - menus and battles spread across a screen wider than 16:9 |

**Sound** - the game's volumes, and on Linux **Sound Output**: ALSA (default) or PulseAudio, from the next start on.

**Graphics**

| Setting | Choices |
|---|---|
| Render Scale | the quality modes: **Native** (100 %, default - the game as made, with its FXAA), **Native AA** (100 % through the upscaler, as anti-aliasing: DLSS there is DLAA), **Ultra Quality (77%)**, **Quality (67%)**, **Balanced (59%)**, **Performance (50%)**, **Ultra Perf. (33%)** - lower is faster, upscaled back to your resolution |
| Upscaler | used from Native AA down: Auto (default), then the upscalers your system runs - DLSS, FSR 4, FSR 3, FSR 2, XeSS, MetalFX, STP (see below) - and FSR 1, Bilinear (upscaling only: at Native AA, Auto's choice runs instead) |
| FSR 4 Model / Sharpness | Full (default) or Lite (AMD's faster model; on Windows a change applies at the next start); sharpening strength of FSR 4 / 3 / 2 |
| Shadow Quality / Distance | Original (default), High or Ultra; how far shadows are drawn (x1, x1.5, x2) |
| Mirror Reflections | Original (default) or High - mirror-like floors and water at the 3D view's resolution |
| Texture Filtering | Original (default), Trilinear, 4x, 8x or 16x anisotropic - sharper textures on slanted ground |
| Water Reflections / Quality | Off (default), Subtle or Clear; Original (default) or Realistic (clear shallows, darker deep water, sun glints) |
| Effects | each of the game's image effects can be turned off: Anti-Aliasing (FXAA), Bloom, Depth of Field, and the move animations' Radial Blur, Chromatic Aberration, Feedback Blur, Color Effects and Screen Tint (all on by default) |
| Photo Mode | Off (default) / On - in battles, **F8** or holding the right stick pauses and frees the camera; **A** saves a picture (to `screenshots/`), **B** goes back |

The menus' 3D views (trainer card, summary, Pokédex, ...) render at your full resolution instead of a stretched 720p.

Every upscaler works in every mode from Native AA down. The Upscaler row lists only what runs on your machine, and **Auto** takes the
first of them in this order: DLSS, FSR 4, FSR 3, FSR 2, XeSS, MetalFX, STP, then FSR 1 and Bilinear.

| | Windows | Linux | Mac |
|---|---|---|---|
| DLSS | NVIDIA RTX GPUs (Unity's DLSS, included) | NVIDIA RTX GPUs, with Lustre's DLSS module in the `dlss/` folder (built with NVIDIA's SDK - not included, see `native/lustre_dlss`) | - |
| FSR 4 (Full and Lite model, sharpness) | AMD GPUs FSR 4 supports | AMD GPUs FSR 4 supports | - |
| FSR 3, FSR 2 | AMD GPUs | AMD GPUs | - |
| XeSS | Unity's XeSS (any GPU it takes; best on Intel Arc) | - (Intel ships no Linux XeSS) | - |
| MetalFX | - | - | yes |
| STP | GPUs that run it | GPUs that run it | GPUs that run it |
| FSR 1, Bilinear (upscaling only) | yes | yes | yes |

DLSS and XeSS have not been tested with this version: there was no NVIDIA or Intel graphics card to test on.

FSR 4 runs on AMD GPUs that AMD's FSR 4 supports: RX 9000 and RX 7000, RX 6000, and select mobile GPUs such as the Radeon 800M -
the Lite model exists for the RX 6000 and mobile GPUs (other AMD GPUs get FSR 3 and 2). No RX 9000 card was there to test it on. AMD's FidelityFX files come with Lustre, in the `fsr4/`
folder next to the game, on Windows and Linux alike (Windows needs the Microsoft Visual C++ 2015-2022 Redistributable, x64).
DLSS and XeSS take the quality mode that matches the render scale (DLSS: DLAA, Quality, Balanced, Performance, Ultra Performance;
Ultra Quality renders inside DLSS's Quality range). In battles (the game draws them with a stack of cameras) only Lustre's own FSR and Linux DLSS get the
jittered frames a temporal upscaler needs; Unity's DLSS, XeSS and STP run there without them, so their anti-aliasing is weaker in battles.

## Controls

**Keyboard** (every key can be changed under **Options > Controls > Keyboard Keys**):

| Switch button | Key | Switch button | Key |
|---|---|---|---|
| A / B / X / Y | Z / X / C / V | Left stick | W A S D |
| L / R | E / U | Right stick | I J K L |
| ZL / ZR | Q / O | D-pad | arrow keys |
| + / − | `=` / `-` (or keypad + / −) | Stick clicks | F / H |
| Fast-forward | Tab | | |

**Controllers** - Xbox, PlayStation, Nintendo and other controllers work through SDL (included on Windows and the Mac; on Linux the system's
SDL3 or SDL2). You can plug them in while playing. Rumble works, motion controls do not. Buttons can be changed under **Options > Controls > Controller
Buttons**, and **Button Layout** chooses Switch positions, Xbox labels or your custom layout. **Button Prompts** picks the
buttons the on-screen help shows: Switch (default), Xbox, PlayStation, Keyboard, or Auto (whatever you used last).

**Field Camera** (**Options > Controls**) - Original (default), Free or Free + wide. Free: turn the camera with the right stick
(keys I J K L) or by dragging with the middle mouse button, zoom with the wheel; the right stick's click (**H**) resets it.

**Rebinding:** open a binding page with **A**, then press **A** on an action and press the new key or button (**Esc**, or
waiting 5 seconds, cancels). **X** clears a binding, **Left / Right** picks the first or second key, **Y** resets everything.

**Mouse**

- Menus, messages and battles: **left click** = A (or the clicked button hint), **right click** = B, **wheel** = up / down;
  hovering selects.
- In the overworld: **click the ground to walk there** (hold to keep steering). Click a person, a sign or water to walk up and
  interact with it. Hold the **right button** to run.
- The mouse works as the touch screen for the Pokétch, the fossil dig and the badge case.

**Touch screens** - on-screen stick and buttons appear in the overworld; menus and battles are
tapped directly. **Minimal mode** (the ☰ key) hides the controls: tap to walk and talk, and ☰ opens a menu with the remaining
buttons.

**Text entry** - names and other text use an on-screen keyboard you can type into directly (Enter = OK, Esc = cancel,
Ctrl+V pastes), or drive with a controller or the mouse.

**Fast-forward** - **Tab** (or clicking the left stick) toggles fast-forward; a **>> 4x** badge shows while it is on. Choose the
speed (2x to 8x) and whether the key toggles or must be held under **Options > Controls**. The higher your frame rate, the
closer you get to the full speed (at 60 fps, up to 2x). Contests, Poffin cooking, movies and the keyboard always run at normal
speed. **Automatic fast-forward** can also turn it on by itself in battles, or in battles and while text shows.

**X menu** - adds **Multiplayer**, **Music** and **Quit Game** (quitting waits until a save in progress has finished).

## Gameplay options

These are additions: none of them is in the original game, except where a line says so. They all start switched off unless a line says
"on by default", and switched off, the game plays as the original does. You find them in the start menu under **Options**, and in game
under **Options > Extras**.

All of this works in Luminescent Platinum too. Some of it is already part of the mod, and those options don't appear a second time there:

- **(Luminescent: always on)** - built in, nothing to switch on.
- **(Luminescent: its own)** - the mod's own version. The level cap and EXP Share are in the settings of any PC, and Infinite Repel and an
  endless Rare Candy are items for your Bag.

**(Lustre)** is part of an option's name in the game: Lustre's own idea, not from another game or mod.

**Difficulty**

- **Level cap** (Luminescent: its own) - no Exp. Points or Rare Candies past the next Gym Leader's highest level.
- **Only Double Battles** - every Trainer battle is a Double Battle.
- **No running away** - you can't run from wild Pokémon.
- **No level catch penalty** (Luminescent: always on) - a wild Pokémon above your Pokémon's level is no harder to catch.
- **No levels mode** - your badges set every Pokémon's stats, from level 6 up to 53 with eight badges. Levels still bring moves and evolution.

**Nuzlocke** - turn on **Nuzlocke**, then set the rules:

- fainted Pokémon go to a Box for good or are released; a whiteout ends the run or not;
- only the first Pokémon met in each area can be caught, an area being a named place or a single map;
- dupes clause (evolution line, species or off), shiny clause, nicknames (always, ask or off);
- items in battle (any, no healing, one healing item, balls only) and Pokémon Centers (any, once per town, none);
- a hard level cap and Set battle style.

**Quality of life** (in game under **Options > Game** and **Options > Controls**)

- **Instant text** and **Auto-advance text** (Fast, Normal or Slow).
- **Running** - Always: run without holding B, hold B to walk.
- **Soft reset** - L + R + − + + (or Ctrl + R) goes straight back into your last save, without the opening and the title screen.
- **Save backups** - see [your saves](#the-start-menu-and-your-saves).
- **Battle camera fix** - no cut back to the default view after each move.
- **Luminescent buttons** - Pokétch on +, registered items on Y. **Two-button Pokétch** - ZL goes to the previous app.

**Quality of life** (**Options > Extras**)

- **EXP Share** (Luminescent: its own) and **Bike music** - on by default, as in the original; here you can turn them off.
- **Reusable TMs** (Luminescent: always on) and **Reusable Rare Candies** (Luminescent: its own).
- **Remember and rename** (Luminescent: always on) - from a Pokémon's menu in your party, anywhere.
- **Infinite Repel** (Luminescent: its own).
- **IVs and EVs in the Box**, and **on the summary** - as numbers. **Signs in battle (Lustre)** - a shiny or Alpha sign stays beside the name. **Hidden Power's real type** (Luminescent: always on) - shown in the move list.
- **Bump sound on people** · **No clock penalty** - daily events go on after you change the clock.
- **Fit big Pokémon (Lustre)** (Luminescent Platinum, on by default) - the battle camera moves back when a very large Pokémon doesn't fit.

**Day and night**

- **Moving sun (Lustre)** - the sun and the shadows move all day, colours change slowly, and windows and lamps come on one by one.
- **A day lasts (Lustre)** - a day in the game can pass in 24 minutes, 72 minutes, 2 hours or a length of your own instead of 24 hours. Berries
  and evolutions follow it; daily events stay with the real day. In multiplayer everybody has the host's time of day.

**Music**

- **Music from other games** - import the music of the Pokémon games you have on Nintendo Switch, Nintendo 3DS and Nintendo DS, or add your own
  files. For wild battles, Gym Leaders, towns, routes and many more you choose what plays: the original, songs you pick, or a shuffle -
  in the start menu or, while you play, with the X menu's Music button.
  [How it works](docs/MUSIC.md).

**Encounters and shinies**

- **Visible wild Pokémon** - wild Pokémon walk around in grass and water, alongside the random encounters or instead of them. Choose how
  many you see at once (1-8) and how many chase you (0-100 %). Shiny ones show their shiny colours.
- **Alpha Pokémon (Lustre)** - rarely, a wild Pokémon is much bigger and stronger, with red eyes, three perfect IVs and a special move. It
  stays big when you catch it, and keeps its red eyes if you like (**Keep red eyes**). From very rare (1 in 240 visible ones) to very often (1 in 15). Its own sounds need a National Dex made with Legends: Z-A or Legends: Arceus.
- **Livelier Pokémon (Lustre)** - the Pokémon walking with you and the visible wild ones look around, eat, rest and sleep. Best with a
  [National Dex](#national-dex): most of these motions come from the newer games. Without one, Pokémon only have the few the original game
  gave them.
- **Statue types (Lustre)** (Luminescent Platinum) - Secret Base statues bring more Pokémon of their types to the Underground's hideaways.
- **Shiny odds** - from 1 in 512 to 1 in 32768. The games' own are 1 in 4096, in Luminescent 1 in 512. **Shiny look Underground** - shiny Pokémon there look shiny.
- **Poké Radar perfect IVs** (Luminescent: always on) - long chains give perfect IVs.

**National Dex** and **Mega Evolution** have options of their own, see [below](#national-dex).

**Cheats** (in game only, for the current session - never saved) - no random encounters, every ball catches, wild Pokémon are
shiny, catch trainers' Pokémon, add money.

## Randomizer

Start menu → a game → **Randomizer**. It works with the base games, Luminescent Platinum and the National Dex.

- **Wild Pokémon** - randomized globally, per area, or off; how far species may stray (close, loose, wild, anything, or a custom
  range); keep evolution stages; allow legendaries.
- **Trainers' Pokémon** and **items** - each an option of its own; key items stay where they are.
- **Starters** (off, first stage, any), **static encounters** and **gift Pokémon**.
- **Levels** - wild and trainer Pokémon levels from −50 % to +100 %, and from which level Pokémon are fully evolved (30-60).
- **Reshuffle** draws a new seed.

The settings and seed belong to the save. In multiplayer, everyone plays with the host's randomizer.

## Mods

Lustre loads Switch mods for Brilliant Diamond and Shining Pearl, converting each one once when you add it.

**Adding a mod:** start menu → **Mods** → **Add a mod**, and pick the mod's archive (`.zip`, `.7z`, `.rar`, `.tar`) or its
extracted folder. The mod must contain `romfs/` (and may contain `exefs/`). Without a file picker, put the archive in the
`mods/` folder next to the game and press **Add a mod** again.

On the **Mods** page you can switch each mod on or off, change the order of data mods (**Move up / Move down**), use a data mod
with a different game, or **Delete** it.

**What is supported**

- **Luminescent Platinum** - the official release (2.2F), for Brilliant Diamond and Shining Pearl. Lustre recognises the
  official release and runs its features natively (the mod's own code is never run), so it appears in the start menu as a game
  of its own, with its own saves.
- **Reformed Platinum** and **Coronet Platinum** - played as games of their own on top of Luminescent Platinum.
- **Dechibified Platinum** - full-size character models, for each base it supports. Lustre raises furniture and doorways to
  match. Its character packs fill the start menu's **Characters** page, where you choose which character takes each outfit
  slot, with a turning 3D preview.
- **Data mods** - mods that only change game data (`romfs`). Lustre asks which game a mod belongs to and suggests the best match;
  the most recently added mod goes on top.

Code mods other than Luminescent Platinum's are not run: their data is used and their code is left out (the Mods page marks them
"code left out"). Mods made for other versions of the game are not supported.

## National Dex

The National Dex is an optional add-on for **Luminescent Platinum** that brings the later Pokémon into the game. Lustre makes it from your own
copies of other Pokémon games:

- up to all **1,025 species** with their regional forms, shinies, cries and icons, and the moves and abilities of the newer generations;
- later Pokémon in the wild, in the Grand Underground and from fossils, and the ways they evolve;
- items that change a form or fuse two Pokémon, such as the DNA Splicers, the Reveal Glass and Ogerpon's masks
  ([where you get them](docs/NATIONAL_DEX.md#items-that-change-a-form));
- Pokédex pages for each form, and extra battle and field animations from the games you add;
- a [rebalance](#the-rebalance), so that they fit in with Luminescent's own changes.

**What you need:** Luminescent Platinum, and at least one of these games. Switch games as an extracted folder that holds `romfs/`, updated
and with their DLC if you have it; 3DS games as a decrypted image or an extracted RomFS folder. Lustre decrypts nothing. What a missing
game would add is left out.

| Game | What it adds |
|---|---|
| Scarlet or Violet | the ninth generation: its Pokémon, moves, abilities and evolution items; Terastallization |
| Sword or Shield | many models, and the look of its moves |
| Legends: Arceus | Hisuian forms and the look of their moves; an Alpha's roar |
| Legends: Z-A | **needed for all Mega Evolutions**: 49 of the 97 are only in this game, updated and with its DLC; their full scenes, the best models of many Pokémon, an Alpha's sounds |
| Let's Go, Pikachu! or Eevee! | the 48 older Mega Evolutions, if you have neither Legends: Z-A nor Ultra Sun or Ultra Moon; more animations |
| Ultra Sun or Ultra Moon | **needed for Z-Moves and Ultra Necrozma**; the 48 older Mega Evolutions, Ash-Greninja, Primal weather |
| Sun or Moon, X or Y, Omega Ruby or Alpha Sapphire | older models, if you do not have Ultra Sun or Ultra Moon; Sun or Moon has Ash-Greninja too, but no Z-Moves here and no Ultra Necrozma |

**For everything** - all 1,025 species, every form, every Mega Evolution, Z-Moves and Ultra Necrozma - you need these five, the Switch games updated and
with their DLC: **Scarlet or Violet**, **Sword or Shield**, **Legends: Arceus**, **Legends: Z-A**, and **Ultra Sun or Ultra Moon**.

**Importing:** with Luminescent Platinum imported and enabled, open **Mods → National Dex**, select all your other games together, then choose **Review** and
**Import** ([import guide](docs/NATIONAL_DEX.md)). Each import replaces the one before. It takes 9 to 14 GB of disk space. **Remember folders
(Lustre)** (on by default) keeps the folders' places on this computer, so that a newer Lustre can bring the National Dex up to date by itself.

**Its options:**

- **Trade evolutions** - Luminescent's way (by level or item, default) or By trading.
- **Palafin evolution** - at level 38 (default), or only while another player is in your session.
- **Distortion rifts per day** - on by default (6; or 3, 9, 12, Off). Once you are Champion, tears open in the air across Sinnoh. Behind each one
  waits a rare Pokémon in the Distortion World: a legendary, an Ultra Beast, a Paradox Pokémon or another strong one. Professor Rowan
  in Sandgem Town gives you what you need.
- **Raids at rifts (Lustre)** - off by default. Take on the Pokémon behind a tear together with three computer partners, on Normal or
  Hard. Needs Scarlet or Violet in the National Dex.
- **Pokémon HOME colors** - every imported Pokémon and form already has colors matched to Pokémon HOME, normal and shiny. This option
  (off by default) does the same for the game's own Pokémon, No. 1 to 493, after a restart.

### The rebalance

**Why:** Luminescent changes many older Pokémon: weak ones get better stats, and some get a new type or other abilities. Later Pokémon added
with their official values alone would not fit in, and the weak ones among them would hardly be worth a place in a team.

**How:**

- **Luminescent's own changes stay.** Where it kept an older game's value, the newest game's value is used.
- **Weak final evolutions get better stats** if Luminescent does not have them yet: the lower the official total, the more they gain. One formula
  for all, modelled on Luminescent's own changes. Legendaries and Pokémon that still evolve keep their stats.
- **Abilities and types:** some of them get other abilities or a second type, picked by us in Luminescent's style.
- **Moves:** they learn up to five more moves by level, taken from the TMs they can learn anyway.
- **Mega Evolutions** build on the rebalanced Pokémon.

**None of this is final.** It was done for the whole Pokédex at once, mostly by rule, and has seen little real play. If you think a Pokémon should be
stronger, weaker or simply different, please [open an issue](https://github.com/Lustre-BDSP/Lustre/issues) and say what you would change and why. Suggestions are very
welcome. The exact rules are in the [import guide](docs/NATIONAL_DEX.md#the-rebalance).

### Mega Evolution, Z-Moves and Terastallization

> **A proof of concept, not a balanced game mode.** Mega Evolution, Z-Moves and Terastallization work, but the game around them has not been
> adapted: trainers, levels and rewards are not balanced for them. The Mega Stones, the orbs, the Z-Crystals and the Z-Power Ring have no place in
> the story yet: with the National Dex they are simply in your Bag. Only the Mega Ring and Gengarite are earned. What is planned is in the [roadmap](docs/ROADMAP.md), and
> [anyone who wants to help](CONTRIBUTING.md) with it is very welcome.

Each of the three has its own group and its own switch in the game's options, off by default; the other options of a group appear once it is on. Details and limits are in
[Features](docs/FEATURES.md#mega-evolution-primal-reversion-and-battle-bond).

- **Mega Evolution** - beat Fantina in Hearthome Gym to get the Mega Ring and Gengarite, give the stone to Gengar, and press **R** in the move list.
  Other Pokémon need their own stone, from the Bag's Mega Stones pocket; Rayquaza needs only the move Dragon Ascent. Kyogre and Groudon have their Primal Reversion.
- **Battle Bond Greninja** (on by default) - with the Mega Ring, a special Greninja waits on some nights at Route 226.
- **Z-Moves** (with Necrozma's Ultra Burst) - give a Pokémon a Z-Crystal from the Bag's Z-Crystals pocket and press **R**. **More Z-Moves (Lustre)** adds them for newer moves. A few special effects of status
  Z-Moves are missing.
- **The bar above the moves** shows what your Pokémon can do. With **Mixed gimmicks (Lustre)** on it can be more than one: **R** goes through them,
  or click or tap the one you want.
- **Terastallization** - in offline single battles, team battles and raids, once per battle; there is no Tera Orb and nothing to recharge. Each Pokémon has a Tera type of
  its own, which 50 **Tera Shards** change, or you choose one type for all in the options.
- **Wild Tera Pokémon (Lustre)** - rarely, a wild Pokémon is Terastallized. Break its crystal to catch it. It leaves Tera Shards.
- **Trainers Mega Evolve**, **Trainers use Z-Moves**, **Trainers Terastallize** - one switch in each group, off by default: Gym Leaders, the Elite Four,
  Cynthia, your rival and Team Galactic's leaders use it too.
- **Transformation animations** - Full (default), Short or Off.
- **Mixed gimmicks (Lustre)** - one Pokémon may use more than one of them in a battle.
- **Z-A scene glow (Lustre)** and **Fit Mega scenes (Lustre)** - how the Mega Evolution scenes look.
- In the National Dex group: **Newer move look (Lustre)** (on by default), how moves from newer games look, and **Gen 9 Illuminate**, the Ability as in
  the newest games.

Dynamax is not available.

## Multiplayer

Open the **X menu → Multiplayer**. The menu has four pages, turned with **L** and **R**:

- **Host** - name your session, choose a port (default 7777) and a password, whether it shows up on the local network, how many
  players can join (2-16), and whether cheats and boosts (better shiny odds, Poké Radar IVs) are allowed. Press **Start hosting**; the
  **join code** appears on the right, with **Copy** beside it, and who is in the session below. The first time someone joins, you **Allow**,
  **Deny** or **Block** them there.
- **Join** - enter a join code (X pastes) and the password, or pick a session on your local network. Sessions you joined are kept here: join
  again without a new code, mark favourites, and let Lustre remember the password if you like (**Remember password**).
- **Players** - mute a player's chat, answer invites (or press A in front of the player who sent one), manage players you allowed or
  blocked, and see your own player id.
- **Profiles** - save up to 10 host setups.

**Together you can**

- see each other walking around the region, with your outfits and partner Pokémon, and on the Town Map;
- chat (**T**);
- trade and battle: talk to another player and pick **Trade** or **Battle** (single or double);
- **Team up** and fight wild Pokémon and Trainers side by side, and play raids at rifts with up to four;
- meet the same visible wild Pokémon, and show each other emotes (**L** in the field);
- use the game's own link features - Union Room, link battles, the Colosseum, the Underground and secret bases, and contests.

Everyone needs the same version of Lustre, the same mods, and the same rules as the host. Brilliant Diamond and Shining Pearl play together. With
the National Dex, you need not have imported it from the same games: Lustre compares the teams before a battle and says which Pokémon don't
match. Distortion rifts are each player's own. Terastallization works in team battles and raids, not in battles against each other.

Connections are encrypted, and each host is identified by its own key. To play over the internet, the host's port must be
reachable from outside; there is no list of internet sessions.

**Hosting over the internet**

1. In your router, forward **UDP 7777 and 7778** to your computer (the port you chose, and the one after it), and let both through your computer's
   firewall. At home only the firewall matters.
2. The join code begins with your computer's address at home. For friends elsewhere put your internet address there instead and leave the rest as it is:
   `10.0.0.5:7777/ABCD...` becomes `203.0.113.7:7777/ABCD...`. A domain name works too.
3. Set a password, and send the code only to people you trust: it contains your address.

If your router's own internet address is not the one websites see, your provider shares it between customers, and forwarding does not work.

## Mystery Gift from files

Put wonder card files (`.wb8`) in the `gifts/` folder in your [Lustre folder](#where-things-are-stored) and use the game's
**Mystery Gift → Get via Internet**. (Getting a gift with a code or password does not work.)


## Where things are stored

Lustre keeps everything in its own folder, and nothing anywhere else:

- `data/`: one file for each prepared game and big import (`Brilliant Diamond.lustre`, `Luminescent Platinum.lustre`,
  `National Dex.lustre`). Deleting a file removes what is in it.
- `mods/`: a folder for each other mod. You can also put mods you downloaded there; the Mods page offers them.
- `saves/`: a folder for each game, with its backups; `saves/exported/` for exported saves, `saves/Multiplayer/`.
- `music/`: music files of your own ([how to sort them](docs/MUSIC.md#your-own-files)). The music of imported games is in `data/music from games/`.
- `gifts/` (Mystery Gift files), `screenshots/` (Photo Mode), `settings.ini`.
- `logs/`: `Lustre.log`, and `Lustre.relaunch.log`, the second half of the first start.
- `cache/`: working files. You can delete it at any time while Lustre is closed.
- `program/`: Lustre itself, on Linux. On Windows its files lie beside `Lustre.exe`.

Deleting the folder removes all of it; copying the folder takes your saves along. Lustre needs a folder it can write to: it
does not start from a system folder such as Program Files or from a read-only mount, and tells you so. Start it with
`Lustre` on Linux and `Lustre.exe` on Windows: these put Unity's log, its cache and its crash reports into `logs/` and `cache/`. Unity's
own preferences (the window's size and mode, and the few the game keeps there) can only live where Unity looks for them - on
Linux `~/.config/unity3d/unknown/unknown/` (this Unity version does not use the game's name there), on Windows the registry
under `HKEY_CURRENT_USER\Software\Lustre\Lustre` - so the launchers put them there from `settings.ini` when the game starts and take
them back when it ends. If the game is stopped so hard that this cannot happen (a power cut), the next start takes them back
first. If another program had preferences in that place, they are set aside for the run and put back after it. That place
is shared by every copy of Lustre you have, so while one copy runs, a second copy with its own folder will not start (it
tells you to close the first); a second start of the same copy is fine. On Linux, starting `Lustre.x86_64` directly skips all
of that, and so does a system without `flock`.

Not Lustre's: your graphics driver keeps its own shader cache (Mesa's `~/.cache/mesa_shader_cache`, NVIDIA's
`~/.cache/nvidia` on Linux, the driver's folders under `%LOCALAPPDATA%` on Windows), as it does for every game, and the
system's file picker, sound server and fonts may remember things in your profile as they do for any program.

**Settings** are in `settings.ini`. Every setting can also be given for a single run: `--set key=value`.

**Command line** (`--help` lists everything): `--fullscreen`, `--borderless`, `--windowed`, `--width` / `--height`,
`--game <id>` (start a game directly, skipping the start menu), `--user-dir <folder>` (another Lustre folder: saves, settings, mods and
data), `--data <folder>` (use data files elsewhere), and for launchers `--prepare --dump <folder> [--mod <archive>]`,
which converts without opening a window ([more for launchers](docs/RECOMPLAUNCHER.md); exit code 0 = done, 1 = failed, 2 = bad arguments, 3 = stopped, 4 = the folder
cannot be written to, 5 = done, only the National Dex could not be brought up to date).

### Updating

An update keeps your saves, settings, mods and prepared game. Close Lustre first, then:

| You have | What to do |
|---|---|
| Windows ZIP | Unpack the new ZIP. Copy everything **inside** its folder into your Lustre folder and let Windows replace the files. |
| Linux `.tar.gz` | Unpack the new archive. Delete `program/` in your Lustre folder, then copy everything **inside** the new folder into it. |
| Linux `.AppImage` | Put the new AppImage where the old one was, beside the folder `Lustre`, and start it. It replaces `program/` by itself. You can delete the old AppImage. |
| Mac ZIP | Put the new **Lustre** where the old one was and choose **Replace**. Your prepared game, saves and settings are not in the app but in your Library folder, under `Application Support/Lustre`; they stay, also when you delete the app. |

**Keep your original game files**, also the ones you imported the National Dex or music from. Lustre does as much as it can without them:

| What a new version changes | What happens |
|---|---|
| How the game works (most updates) | Lustre brings your prepared game up to date by itself at the next start, in a few minutes. The two small files this needs (50 MB) are kept in your prepared game. |
| Something in the converted game data (seldom) | The page **Lustre - update** asks for the folder with `exefs/` and `romfs/`. Games prepared with Lustre 1 also need this once, since that version did not keep the two files. |
| The [National Dex](#national-dex) | Lustre imports it again by itself from the folders you chose before. If one is gone, the page **Updates** in the start menu says what would be better and which games it needs. |
| [Imported music](docs/MUSIC.md) | The page **Updates** says so. |

Without the files for the National Dex or music you can go on playing: everything works as before. If a prepared game file is damaged, Lustre says so at the start and makes
it again from your original files.

## Reporting a problem

Open an issue and say what you did, what you expected and what happened. Attach `logs/Lustre.log` (see
[Where things are stored](#where-things-are-stored)), say where in the game it happened and, if you can, add a save from just
before it (`SaveData.bin`). Mention your OS, CPU, GPU and driver.

**Never attach game files, the files in `data/` or a build** - they contain the game's copyrighted content.

## For developers

Building Lustre from source needs Unity 7000.0.0b2, Audiokinetic Wwise (used under its Free Trial) and DOTween: your own purchase
of DOTween Pro, as the released Lustre is built with, or the free DOTween for development without it. The setup, the project's
layout and how to contribute are in
**[docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)** and [CONTRIBUTING.md](CONTRIBUTING.md). What is planned, and where help is most welcome, is in
the **[roadmap](docs/ROADMAP.md)**. The other documents in [docs/](docs/)
cover the technical details.

## Legal

Lustre is a fan project. It is not affiliated with, endorsed or sponsored by Nintendo, The Pokémon Company, GAME FREAK inc.,
Creatures Inc. or ILCA. Pokémon and all related names, characters and game content are trademarks and copyrights of their
respective owners. This repository contains no game files, no game assets and none
of the game's restored source code; you supply the game yourself. To make the game run on other systems and behave as it should, parts of
Lustre were written after studying how the original programs, and those of the later Pokémon games, work, and Lustre's changes to the game are kept as small edits that are
applied to code generated from your own copy.

AI tools were used in the development of Lustre, as in uDPR's. The project was directed, tested and reviewed by a human.

## License

Lustre's own work is under the [MIT License](LICENSE). Third-party components keep their own licences - see
[THIRD_PARTY.md](THIRD_PARTY.md).

## Credits

Lustre stands on a lot of other people's work. Everything it used, built on, ported from or studied is listed here.

**The base**

- **uDPR** by **pkdec** - [github.com/Manurocker95/uDPR](https://github.com/Manurocker95/uDPR) (MIT). Lustre began as a fork of
  uDPR; only a phone build's setup still downloads its recovered shaders. pkdec's PC layer, setup, editor tooling and documentation are part of this repository under uDPR's
  MIT licence. Copyright (c) 2026 pkdec.
- **uDPR forks** whose changes are in Lustre: **MatheusAugustoGarcia** (the cheats menu), **ElChusky** (the sign-interaction
  softlock fix), and pkdec's later fixes published in forks (opt-in save checkpoints, the fast-forward badge, the opening scene,
  rebindable controls).

**Code used or ported**

- **Luminescent Platinum** by **The Luminescent Team** - its 2.2F code (MIT) ported to C#, active only when you add your own copy
  of the official release; features of its ExLaunch code (BSD-3) were studied and ported the same way.
- **uDPRE** by **u2-bot** - [github.com/u2-bot/uDPRE](https://github.com/u2-bot/uDPRE) (MIT, Copyright (c) 2026 u2-bot).
  Its converter's texture rules and bundle conversion are in `converter/udpr_convert`. Several features of its player were
  backported and changed for Lustre: the Nuzlocke mode, visible roaming wild Pokémon, the in-game keyboard, control bindings,
  game speed, controller support through SDL, the raised species limit and a number of bug fixes. The first version of the
  Luminescent Platinum port came from its Luminescent pack, and Lustre's multiplayer / LAN session and world presence follow its design.
- **Cpp2IL** by **Samboy063** and contributors - [github.com/SamboyCoding/Cpp2IL](https://github.com/SamboyCoding/Cpp2IL) (MIT).
  Lustre's generator is built on **y52en**'s fork,
  [github.com/y52en/Cpp2IL-Vibe-Coding](https://github.com/y52en/Cpp2IL-Vibe-Coding) (MIT); our changes are in
  [github.com/Lustre-BDSP/Cpp2IL-Lustre](https://github.com/Lustre-BDSP/Cpp2IL-Lustre). It generates the
  game's code from your own dump.
- **HybridCLR** by **Code Philosophy**, as ported to Unity 7 by **mmm1h** (MIT), with **UnityHook** (Misaka Mikoto) and **dnlib**
  (0xd4d) - for the phone builds; our changes are in
  [github.com/Lustre-BDSP/HybridCLR-Lustre](https://github.com/Lustre-BDSP/HybridCLR-Lustre).
- **crunch**, Unity Technologies' fork ([Unity-Technologies/crunch](https://github.com/Unity-Technologies/crunch), zlib;
  Copyright (c) 2010-2016 Richard Geldreich, Jr. and Binomial LLC) - the decoder header in `setup/bin/crunch_src`, and its decoding
  half ported to C# for the phone build (`Assets/Scripts/_Ours/Player/Converter/Crunch.cs`).
- **AMD FidelityFX SDK** headers ([GPUOpen-LibrariesAndSDKs/FidelityFX-SDK](https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK),
  MIT) for FSR upscaling; **ffx-vk-linux** ([DuIslingr/ffx-vk-linux](https://github.com/DuIslingr/ffx-vk-linux), MIT) loads AMD's
  upscaler on Linux.
- **NVIDIA DLSS** - Unity's DLSS on Windows; on Linux Lustre's DLSS module, built with **NVIDIA's DLSS SDK**
  ([NVIDIA/DLSS](https://github.com/NVIDIA/DLSS), NVIDIA RTX SDKs License - not part of this repository).
- **Intel XeSS** - Unity's XeSS on Windows (Intel's XeSS runtime, Intel Simplified Software License).
- **DOTween** and **DOTween Pro** by **Demigiant** (Daniele Giardini) - the tweening library the game ships with; DOTween Pro is
  each builder's own purchase. Without it Lustre can be built with the free DOTween and animation components of its own.
- **SharpCompress** by **Adam Hathcock** ([adamhathcock/sharpcompress](https://github.com/adamhathcock/sharpcompress), MIT) - reads
  mod archives; with Microsoft's **System.Text.Encoding.CodePages** and **Microsoft.Bcl.AsyncInterfaces**
  ([dotnet/runtime](https://github.com/dotnet/runtime), MIT).
- **Unity** packages: Universal Render Pipeline, Netcode for GameObjects, Unity Transport, Collections, Burst (Unity's licences).

**Studied for features and fixes** (nothing of theirs is included)

- **opendpr** by the Luminescent Team - prior art for rebuilding the game as a Unity project from your own
  dump.
- **BDSP-Recomp** - compared for fixes and input handling (e.g. the Underground dig input).
- **Pokémon Infinite Fusion** - its randomizer and "No levels mode" were the model for Lustre's randomizer and no-levels mode.
- **PKHeX** - the wonder-card format (`.wb8`) Lustre reads for Mystery Gift.
- **Ryujinx** (MIT) - its shader translator is used; behaviour reference for its default keyboard bindings, how its error applet
  reports errors, and how the console's time, touch, vibration and account services answer.
- **Other Pokémon games, studied in the developers' own dumps**: Pokémon HOME, Sword / Shield, Scarlet / Violet, Legends: Z-A,
  Let's Go Eevee and Omega Ruby / Alpha Sapphire - for the National Dex and research into Mega Evolution, Dynamax and
  Terastal. None of their files are in this repository.
- **Mods the mod loader supports**: Luminescent Platinum, Reformed Platinum, Coronet Platinum, Dechibified Platinum and other
  Switch mods - their authors' work is loaded from your own copies; nothing of theirs is included.

**Tools**

- **[AssetRipper](https://github.com/AssetRipper/AssetRipper)** (GPL-3.0) - exports the game's assets for the developer setup
  (downloaded by the setup).
- **[UnityPy](https://github.com/K0lb3/UnityPy)**, **[texture2ddecoder](https://github.com/K0lb3/texture2ddecoder)** (also the
  reference the BC7 and ETC2 code was checked against), **[Pillow](https://python-pillow.org/)**, **[NumPy](https://numpy.org/)**,
  **Python**.
- **[Il2CppDumper](https://github.com/Perfare/Il2CppDumper)**, **[Ghidra](https://ghidra-sre.org/)** - used to read the game's
  metadata and executable while making uDPR and Lustre (not included).
- **RenderDoc** - graphics debugging. **Android SDK** - phone testing. **.NET SDK** - the code generator and test harnesses.
- **Audiokinetic Wwise** - the game's sound engine. Developers install it; the players contain its runtime under Audiokinetic's
  Free Trial, which allows non-commercial titles (see [THIRD_PARTY.md](THIRD_PARTY.md)).
- **Unity** 7000.0.0b2.

**Specifications** - the Khronos Data Format Specification (ETC2 / EAC) and Microsoft's Direct3D block-compression documentation
(BC1-BC7): Lustre's own BC decoder and ETC2 / EAC encoder for phones are written from them.
