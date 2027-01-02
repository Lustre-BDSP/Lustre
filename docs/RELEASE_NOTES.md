# Lustre 1.2.1

**Pokémon Brilliant Diamond and Shining Pearl, running natively on PC, built from your own copy of the game.** No emulator: the
game's logic runs as ordinary .NET code, at any resolution and frame rate, with mouse, keyboard, controller and touch.

**No game files are included.** Lustre contains none of the game's assets and none of its code. Its first start makes both from
your own copy.

Lustre is a fan project, not affiliated with Nintendo, The Pokémon Company, GAME FREAK inc., Creatures Inc. or ILCA. The full
legal notice is in the [README](../README.md#legal).

## Fixed in 1.2.1

Only the Linux version is new. For Windows, Macs and Android, 1.2.0 is the current one.

- **Steam Deck and many other Linux PCs: Lustre closed right at its start.** One file, the one for FSR, used instructions (AVX-512) that only some newer
  processors have. It happened in every version so far. Thanks to Breyyn for the report.

## New in 1.2.0

**An Android version**

- **Lustre for Android** 10 or later, for phones with a 64-bit processor and, better, 6 GB of memory or more. The app contains no game: make its files with Lustre on a computer
  (**Options**, **Prepare for a phone**), or let the phone convert your own copy itself. How: [PHONES.md](PHONES.md).
- **It is new and lightly tested:** the game was played on one real device so far, an AYN Thor. Please say how it runs on yours.
- Frame rates up to what the screen can show, and fast-forward by touch. Thanks to maxiking913, who tested it there.

**Playing together**

- **Team Up**: two players fight wild Pokémon and Trainers side by side, each with their own Pokémon. Talk to a player, or choose them on the Players page.
  Everybody keeps their own experience, items, prize money and catches.
- **The same wild Pokémon for everybody**: with **Visible wild Pokémon** on, players in the same place see and meet the same ones.
- **Emotes** above your head, for everyone near: the L button in the field.
- **Answering an invitation**: walk up to the player who invited you and press A to accept or decline, or use the Players page as before. An
  invitation now waits a minute instead of 30 seconds, and the line that says how to answer stays until then.

**National Dex for Luminescent Platinum, with Scarlet or Violet**

- **Raids at rifts**: fight the Pokémon behind a tear as a raid, with computer partners or up to three other players, Normal or Hard.
- **A Tera type for each Pokémon**: set **Terastallization** to **Each Pokémon's own**. The type stays when the Pokémon evolves, and its summary shows it.
- **Tera Shards** change that type: 50 of a kind, from raids and wild Terastallized Pokémon. They have a pocket of their own in the Bag.
- **Wild Tera Pokémon**: rarely, a wild one is Terastallized and glows in the field. Break its crystal first; then you can catch it, and it keeps its type.
  For a Champion, one in ten is Stellar.

**Options**

- **How rare Alpha Pokémon are**, and wild Terastallized ones: from very rare to very often. If you had Alphas on, they come as often as before.
- **Shiny odds** also go down to 1 in 32768, and can be chosen in Luminescent Platinum too.
- Under **Alpha Pokémon**: **Keep red eyes**, so that an Alpha you caught has them as well, in battle, beside you and on its pages, and **Sign in Boxes**, a sign on
  its icon.
- **Signs in battle**: a shiny or Alpha sign stays beside the name.
- **IVs and EVs on the summary**, as numbers, in the second view of the stats (X).
- **An option that belongs to another one** now stands under it, set in a little, and is only there while that one is on.
- **RecompLauncher** can open the game you played last, and "Start by itself" works there.
- **Randomizer**: Trainers' Pokémon and the items you find or are given can be random too, each as an option of its own. Key items stay where they
  are. Thanks to LinkIsNotZelda23.

**Fixed in 1.2.0**

- **Changing the nickname in Professor Rowan's lab**, or at the Name Rater's, no longer opens the keyboard again and again, which stopped the story. The same for your
  birthday, which someone in Jubilife City asks for. Thanks to LinkIsNotZelda23.
- **Typing on Linux**: a session's password, a join code, an address, a port and your birthday could only be entered with the buttons on the screen. The
  keyboard works there now. A session's password also no longer stands in the log.
- **Fast-forward** reaches the speed it is set to, whatever the screen and the frame rate. So far it stayed at 2x on a 60 Hz screen or with the frame
  rate limited to 60. Only a slow processor can still hold back the highest settings; the corner shows the speed it really runs at. On Android the
  screen's rate still sets the limit.
- **Online, doors open and close** for the other players you see walking through them.
- **Badge Case:** you can polish the badges with the mouse or a finger without the case closing. Click the clasp, press A or use Close below to shut it.
- **The icons of the Bag's pockets** in messages, as in "You put the Potion in your Bag's Medicine pocket.", are the game's own again. So far another sign
  stood there, on Windows a magnifying glass, a tick or an empty square. For this, Lustre asks once more for your own
  copy of the game. You can also go on without it.
- With animations from your other games, a bird that took off after standing with folded wings could show both pairs of wings for a moment.
- **Bag**: after a click or a tap on the first or last tab, the first press of Left or Right did nothing. Messages such as "HP was restored" now go on with
  a click or a tap.
- **Shorter waits at the start of battles and raids**: Pokémon with animations from your other games are ready about a third faster.
- **Screens wider than 16:9**: the coloured background at the start of a battle fills the screen, with its grass, rocks and waves, against wild Pokémon,
  Trainers and Gym Leaders and in raids. So do the colours and speed lines of moves. So far the place of the battle showed at both sides of them.

## Fixed in 1.1.1

- **Touch and mouse**: the contest pages, Poffins, the Group Ranking on TV, Hyper Training, the lists of the Underground and of Secret Bases
  take a tap or a click, and they show which entry is selected. On the contest pages the first tap selects an entry and the second takes it.
- **Digging in the Underground**: a tap or a click on the wall digs right there, at any resolution. So far it often met another place or none.
- One swipe goes on to the next starter Pokémon, however long it is, and a tap beside a treetop walks to the ground behind the tree.
- **Screens wider than 16:9**: the Bag, the Explorer Kit, the Poffin Case, the ball capsules, the move pages, the digging page and the
  Secret Base's pages reach the screen's edges instead of having black sides, and the Exp. Points after a battle are shown at the screen's edge.
- **National Dex from games without their update**: a copy of Legends Z-A, Scarlet, Violet, Sword or Shield that is not up to date now gives everything it
  has. So far one missing Mega Evolution could leave out all of Legends Z-A, and a few missing moves turned off all Gen 9 moves and Terastallization.
  The pages before and after the import name what such a copy lacks. Nobody has to import again; with an updated copy you can.
- **A Pokémon you own that is missing from your National Dex import** (imported again from fewer or older games) now stays exactly as it is until you
  import it again: no experience, no new level, moves, Evolution or form, and an egg of it does not hatch. So far a battle or an item could change its
  level and experience for good. Its pages show an egg instead of the Pokémon before it. Medicine works on it, services that would change it take no
  fee or item; it cannot be traded or take part in a link battle, and the game says why.
- **It does not fight either**, as an egg does not: the next Pokémon goes out, and the party's page in a battle says why. Only when no other Pokémon of
  your party can fight does it still go out, so that you can always go on.
- **A warning before the import**: when your save has Pokémon that would be missing with the games you chose, the page names them before it
  starts, and you can go back or import anyway. Turning the National Dex off warns you too.
- **Black screen after a lost battle**: this happened when a Pokémon in your party or a Box knew a move your import does not have, such as a Gen 9 move
  after an import without Scarlet or Violet. Such a move now shows as one that cannot be used.
- **Only Double Battles**: the screen stayed black when you or the Trainer had only one Pokémon. Such a battle is now a single battle.
- A Pokémon of the National Dex that eats a Poffin, or is seen through the binoculars of the Great Marsh, is shown as itself. So far a Ditto stood there.
- An Ability, move or species your import does not have is shown as "???". So far the party's page in a battle kept the text of the Pokémon before it.
- **Nuzlocke**: pressing A quickly after a battle could start a conversation underneath the run's message, and the game stood still.
- **Which games everything needs**: the README and the guides now say it. All Mega Evolutions need Legends: Z-A, Z-Moves and Ultra Necrozma need
  Ultra Sun or Ultra Moon, and Let's Go is not required for any of them.
- **Habitats in the Pokédex**: Pokémon that the National Dex adds to Luminescent's wild ones, such as Tandemaus and Rookidee on Route 201, now
  show their places on the map. The page also opens for Pokémon from Dipplin on, and it works with the randomizer.
- **National Dex Pokémon in the Pokédex, its habitat page and the Boxes** stand inside the picture. So far some small or floating ones, such as Tatsugiri,
  Cosmoem and Pecharunt, were below it, tall and wide ones were cut off, and some walked out of it, such as Beartic.
- **Animations from your other games**: with a National Dex, the eyes and mouth of Gastly, the pores of Koffing and parts of many other Pokémon stayed
  behind when the body moved, flying Pokémon such as Golbat sank out of their Pokédex page, and birds such as Starly kept their folded wings beside
  the open ones. This is fixed without a new import.
- **Flames in battle** keep their own colours: Skeledirge, Fuecoco, Charcadet, Hisuian Typhlosion, Galarian Moltres, Chandelure and others had pale flames,
  Skeledirge's with a green tinge.
- **Terastallization**: the last picture shows the whole Pokémon with its jewel. It cut off small and tall ones.
- **Screens wider than 16:9**: the wipe and the speed lines at the start of a battle fill the screen, and the Trainer
  Card is gone from the sides while you look at the Gym Badges.
- Pokémon that wander about in the open no longer walk through each other.
- The Pokédex's size comparison shows you beside the Pokémon every time, not only the first time.
- Luminescent: Steven no longer gives you a second Red Orb and Blue Orb when the Bag has them already.
- **Multiplayer**: when the connection breaks, Lustre no longer says that the host refused, and what the two games do not have in common has
  the same names as in the menus.
- **Options**: a few long option names in German, French, Italian, Spanish and Japanese are shorter, so they are no longer shown in small letters.
- **Mac**: preparing the game through a launcher writes `logs/Lustre.log` too.

## New in 1.1.0

**New features**

- **A Mac version**, for Apple silicon and macOS 12 or later. **It had limited testing:** the further you get in the game, the more likely you are to see
  something drawn wrongly. Please report it, with a screenshot if you can.
- **Music from other games**: import the music of the Pokémon games you have on Nintendo Switch, Nintendo 3DS and Nintendo DS, or add files of
  your own, and choose for wild battles, Gym Leaders, towns, routes and many more what plays: the original, songs you pick, or a shuffle. You
  say what of a game to import (only the battle music, for example), and can change everything while you play: the X menu has a Music button.
  This game's own songs are in the list by themselves, so Cynthia's battle song can play for every Gym Leader too.
  Mods can bring music too. See [MUSIC.md](MUSIC.md).
- **Song names** can show which song starts and what game it is from, and **Next song** goes to another one while you play.
- **Day and night**: **Moving sun** lets the sun, the shadows and the colours change all day long, and **A day lasts** gives the game a clock of its
  own, with a day in 24 minutes (as in Legends: Arceus and Legends: Z-A), 72 minutes (as in Scarlet and Violet), 2 hours or a length of your
  own. Both are off by default. In multiplayer everybody has the host's time of day.
- **Strong trainers can use the battle gimmicks**: **Trainers Mega Evolve**, **Trainers use Z-Moves** and **Trainers Terastallize**, off by default.
- **[RecompLauncher](RECOMPLAUNCHER.md)** can set Lustre up and start it, on Linux, Windows and Macs.
- **Prepare for a phone**, a new page under Options, lets you get ready for the Android and iPhone versions, **which are not released yet**. It lists what is
  installed on your computer - the game, mods, the National Dex, music from other games - and makes a file for a phone of everything you tick. When
  a phone version is out, it may need one more small file for what changed since. See [PHONES.md](PHONES.md).
- A mod folder that was made for another system or another kind of graphics card is refused, with the reason, and no longer shown with wrong textures.
- Your copy of the game can also be a `.nup` file.
- The new page **Updates** in the start menu says when an update could improve something you imported but needs its game for that: what gets
  better, and which games it needs. You can always go on without them.

**Changes**

- **New menus**: the start menu, the Music page and the Multiplayer menu are new, with tabs and pictures, for controller, mouse and touch. The
  Games page shows where each save is, with its badges and party, and the Multiplayer menu is in all nine languages.
- **An incomplete copy of the game is noticed before anything is converted**, and Lustre says how many files are missing. Files that only the folder's list leaves out (some
  programs that show a Linux disk on Windows do that) are used. If the game finds a file of the converted game missing or damaged, it says so instead of
  staying on a black screen. **Make it again** then checks the whole converted game and makes only what is damaged again, from your copy. Your saves stay as they are.
- **One bar for the whole conversion**: it moves evenly, never goes back, and after a stop it goes on from where the last run came to. The shaders are counted beside it.
- **A stopped National Dex import goes on where it was**, and the page shows how far each game is.
- Lustre unpacks the archives of Scarlet, Violet and the Legends games with its own code. The separate helper program of Lustre 1 is gone from the download.
- The help for every option, and in multiplayer the chat and the boxes between two players, are in all nine languages.
- **Updates ask for your original game files less often**: Lustre keeps the two small ones it needs most and brings your prepared game up to date
  by itself. **This one time it still asks for your copy of the game**, because Lustre 1 did not keep them. Only what changed is made again.
- Mega Evolution, Z-Moves and Terastallization are three groups in the options, each with its own switch. What you had turned on stays on.
- Seven more options work in Luminescent Platinum: only Double Battles, no running away, IVs and EVs in the Box, bike music, the bump sound on
  people, no clock penalty and the shiny look Underground.
- The first start is quicker: about a third less time on the PC it was measured on. **Stop** says what it is waiting for, the last files say why
  they take longer, and a note reminds you to keep your original files.
- Linux: FSR 4 is prepared for RX 9000 graphics cards. There was no such card to test it on, so tell us how it runs if you have one.
- `Lustre.exe` shows its name, version and home page in its details.
- Two players need the same version of Lustre again.

**Fixes**

- **Windows:** Lustre no longer closes itself seconds to minutes after its first page opened, and its window no longer stays black or white with AMD graphics cards
  (confirmed on a Radeon RX 9070 XT). If you have 1.0.2 or 1.0.3, you have both fixes already.
- **The Pokémon in the PC boxes stand in their slots again** in full screen and in any window larger than 1280 x 720. If you have 1.0.3, you have this fix already.
- **Clicking or tapping the ground to walk** now goes through doors, over doormats and up and down stairs, and around signs, letterboxes and people. Clicks near
  the front wall of a room work too.
- Importing or restoring a save also brings back what Lustre keeps beside it when the last write of it was interrupted.
- Imported Pokémon show the right parts in animations taken from another game: some showed a shut lid over an open eye or two pairs of
  wings. About 250 Pokémon and forms were affected.
- The eyes of Froakie, Frogadier, Greninja, Yamask, Falinks, Nymble, Tadbulb, Bellibolt and some others have their proper shape and pupils;
  they were plain black or too big.
- Some imported moves had noise in place of one of their sounds. For this and the two fixes above, Lustre imports the National Dex once more by
  itself, from the game files you chose before.
- Dechibified Platinum 2.0.0 and the character pack "Playable Characters BDSP" can be added. Lustre 1 refused them.
- You can play as a character from a character pack again. In Lustre 1 the game stayed on a black loading screen.
- A save from Luminescent Platinum is recognised: Lustre no longer opens it as a Brilliant Diamond or Shining Pearl save.
- Messages from other players no longer cover the game's own text box, and Salt Cure has its message.
- On screens wider than 16:9, the arrow in a list of choices (Yes and No, a drinks machine, Single or Double Battle) no longer covers the words.
- Photo mode hides the whole message window, and a click on a Bag or shop tab while the game asks something no longer leaves the question behind.

## What it adds

**Picture and sound**

- Any resolution, frame rates up to your monitor's or unlimited, and menus and battles across the whole width of an ultrawide screen.
- Upscalers: DLSS, FSR 4 / 3 / 2, XeSS, STP and FSR 1. Which ones you can choose depends on your graphics card and system; on
  Linux, DLSS needs a module that is not in the download.
- Better shadows, sharper textures on the ground, realistic water and water reflections, brightness, reduced flashing, and a switch for each of
  the game's image effects.
- A free field camera, and a photo mode in battles. On Linux, HDR (experimental) and a choice of sound output.

**Controls**

- Mouse, keyboard, controllers (with rumble) and touch screens; your own key and button bindings; button prompts that match your controller.
- Click the ground to walk there. Type names on your keyboard. Fast-forward at 2x to 8x, by key or by itself in battles.

**Comfort and saves**

- Instant or automatic text, always running, soft reset, a battle camera that stays where it is, handier Pokétch and item buttons.
- For Brilliant Diamond and Shining Pearl: reusable TMs and Rare Candies, moves and names from the party menu, Infinite Repel, IVs and EVs as numbers,
  Hidden Power's real type, no penalty for changing the clock, switches for EXP Share and the bike music.
- Saves in the Switch's own format, with import, export and backups. A save that is replaced or deleted is always kept.
- Mystery Gifts from wonder card files.
- A game prepared on one PC can be taken to another with the same system and the same version of Lustre. A damaged game file is noticed and made again.

**New ways to play**

- A randomizer for wild Pokémon, starters, gifts and levels; Nuzlocke rules.
- A level cap, only Double Battles, no running away, and a mode in which badges set the stats instead of levels.
- Visible wild Pokémon, rare Alpha Pokémon, and livelier Pokémon that look around, eat, rest and sleep, your partner included.
- Better shiny odds, perfect IVs from Poké Radar chains, shiny Pokémon you can recognise in the Underground. In Luminescent
  Platinum, Secret Base statues that attract their types. Cheats for the current session.

**Mods**

- Switch mods added as you downloaded them, with on / off, order and removal in the start menu.
- Luminescent Platinum 2.2F, and Reformed and Coronet Platinum on top of it, run as games of their own with their own saves. Dechibified Platinum
  brings full-size characters, and character packs let you choose who you play.

**National Dex for Luminescent Platinum** (needs your own copies of other Pokémon games; [which game adds what](../README.md#national-dex))

- Up to all 1,025 species with their forms, moves, abilities, evolutions, cries and icons, in the wild, the Grand Underground and from fossils.
- Items that change a form, and fused Pokémon. Pokédex pages for each form.
- Mega Evolution, Primal Reversion, Battle Bond, Ultra Burst and Z-Moves, with their scenes. Terastallization and raids. Options for Z-Moves of
  newer moves, for mixing these in one battle, for how the scenes look, and for the newest games' Illuminate.
- A choice of how trade evolutions and Palafin evolve, and Pokémon HOME's colors for No. 1 to 493 too (the imported Pokémon always have them).
- Distortion rifts: once you are Champion, tears open across Sinnoh with rare Pokémon behind them.
- A newer Lustre brings the National Dex up to date by itself when it still finds the folders of your games.

**Multiplayer** over the local network and the internet

- See each other in Sinnoh and on the Town Map, chat, trade, battle, and use the game's own link features together.
- Join codes, passwords, sessions on your network, a list of the sessions you joined, and an approval for everybody who joins for the first time.
- Friends need the same mods, but may have made their National Dex from different games.

Nearly everything that changes the game is an option and starts switched off. These options start switched on: **EXP Share** and **Bike music** (as in the
original), **Fit big Pokémon (Lustre)** in Luminescent Platinum, **Distortion rifts per day** (6), **Remember folders (Lustre)** and **Newer move look (Lustre)** with
the National Dex, and, once you turn on Mega Evolution, **Battle Bond Greninja**. The complete list is in [FEATURES.md](FEATURES.md).

## What you need

- **Linux (x86_64), Windows 10/11 (64-bit), or macOS 12 or later on a Mac with Apple silicon.** Windows and the Mac are lightly tested, see
  [below](#how-far-it-is-tested).
- **On a PC, a GPU that supports Vulkan.** On Windows too: Lustre uses Vulkan only and has no Direct3D mode, by design. A PC without a
  Vulkan GPU or driver cannot run it.
- **Your own copy of Pokémon Brilliant Diamond or Shining Pearl, updated to version 1.3.0**, as two extracted, decrypted folders side by side in
  one folder: `exefs/` (the game's program files) and `romfs/` (its data). Package files such as `.nsp` or `.xci` are not
  accepted. How to dump the game is not covered here. Lustre decrypts nothing and needs no keys.
- **Disk space:** about 8.5 GB for the converted game, which is one file (so the disk cannot be FAT32; exFAT and NTFS are fine), and about 220 MB for Lustre, plus the space your dump takes. A National Dex takes
  9 to 14 GB more.
- **A folder you can write to.** Lustre keeps everything in its own folder and nothing elsewhere, so it does
  not start from a system folder such as Program Files or from a read-only install; it says so when you try. The
  AppImage makes a folder `Lustre` beside itself and keeps everything in there. On a Mac everything is in `Library/Application Support/Lustre`
  in your home folder, or beside the app if a folder `data` lies there; a launcher or `--user-dir` can name another folder.
- **On Linux:** ICU (`libicu`, present on almost every distribution), and SDL3 or SDL2 for controllers.
- **Memory:** the first start is the heavy part. 8 GB of RAM is comfortable, and it manages with about 3.5 GB of free memory, more
  slowly. A PC with 4 GB in total is untested. Later starts convert nothing.

## First start

1. Unpack the download into a folder of its own and start `Lustre` (Linux) or `Lustre.exe` (Windows). On a Mac, unpack the ZIP and open **Lustre**.
   On Android, [PHONES.md](PHONES.md) says how.
2. Pick the folder that holds `exefs/` and `romfs/`, then press **Convert and play**.
3. Lustre checks your copy, makes the game's code and data from it, and starts the game. It only reads your copy and changes nothing in it.

**This takes about 10 minutes** on a 12-core Linux PC; it took about 17 minutes in a Windows virtual machine. You can stop at any
time, and the next start goes on where it stopped. After that, Lustre opens straight into its start menu.

**Windows: SmartScreen.** `Lustre.exe` is not signed, so Windows can block it when you downloaded the package. To allow it, choose
**More info**, then **Run anyway**; or, before you unpack the ZIP, right-click it, open **Properties**, tick **Unblock** and press OK.

**Mac:** Lustre is not notarized, so macOS stops it the first time. Open **System Settings**, **Privacy & Security**, and choose **Open Anyway**.

**Updates** keep your saves, settings, mods and prepared game. Close Lustre first.

- **Windows:** unpack the new ZIP and copy everything inside its folder into your Lustre folder, replacing the files.
- **Linux, `.tar.gz`:** delete `program/` in your Lustre folder, then copy everything inside the new archive's folder into it.
- **Linux, AppImage:** put the new AppImage beside the folder `Lustre`, where the old one was, and start it.
- **Mac:** put the new **Lustre** where the old one was and choose **Replace**. Your data is in your Library folder and stays.
- **Android:** install the new app over the old one, without removing it ([more](PHONES.md#updating)).

Keep your dump: some versions ask for it once, to bring the prepared game up to date ([more](../README.md#updating)).

## How far it is tested

- **Linux** is where Lustre is made and tested. Most of that was on one PC with an AMD graphics card.
- **Windows is lightly tested:** in a virtual machine, through Wine on Linux and on a few PCs. Reports are very welcome.
- **NVIDIA and Intel graphics cards**, and so DLSS and XeSS, have not been tested with this version.
- **Multiplayer:** two PCs have walked around together over the internet. Battles, trades, Team Up and raids were tested with several copies on one PC.
- **The Mac version had limited testing,** on one Mac (M1, 8 GB): converting, mods, the National Dex and the first part of the game. Later places may be drawn wrongly.
  Reports are very welcome.
- **The Android version is new:** Brilliant Diamond was played on one real device, an AYN Thor with Android 13. Converting on the phone itself was tried in Android's
  emulator only. Details are in [PHONES.md](PHONES.md#what-was-tested).
- **There is no iPhone version yet.** It is being tested.

## Known issues

- **On a Mac** there may be rendering issues, more so the further you get in the game. Most of it has not been seen on a Mac yet.
- **HDR** works on Linux only and is experimental.
- **Internet play** needs the host's port to be reachable from outside (port forwarding).
- **Mystery Gift** with a code or password does not work. Wonder card files do.
- **Mods:** only Luminescent Platinum's code features are supported. Of other mods with code, Lustre uses the data only. Mods for other
  versions of the game are not supported.
- **Mega Evolution, Z-Moves and Terastallization are a proof of concept.** The game is not balanced for them yet. Fantina gives you
  the Mega Ring and Gengarite. The other Mega Stones, the Red and Blue Orb, the Z-Crystals and the Z-Power Ring have no place in the story yet:
  with the National Dex they are in your Bag from the start, in two pockets of their own. In battle, a bar above the moves shows what your
  Pokémon can do: press **R**, or click or tap it. See the [roadmap](ROADMAP.md); anyone who wants to help is very welcome.
- **Terastallization** works in offline single battles, team battles and raids, not in your own Double Battles or in battles against other players. Its lighting and camera still need work.
- **Dynamax** is not available, and some special Z-Move status effects are missing.
- **Fused Pokémon** (Kyurem, Necrozma, Calyrex) exist only in Lustre. Take them apart before you move a save to a Switch.
- **Alpha Pokémon:** a few whose eyes are part of the body's picture, such as Zubat, get bigger but no red eyes.
- **Visible wild Pokémon** sometimes walk through each other.
- Some impact effects of moves from Scarlet and Violet are too bright.
- **Great Marsh, Luminescent Platinum:** the Safari Ball picture in the battle menu is a white square.
- Some of Lustre's newer option pages are in English only. The rifts' texts in other languages were translated by machine, so
  corrections are welcome.
- **On a PC that several people use,** keep Lustre in a folder that is yours alone. On Windows, others can read the session passwords you
  let Lustre remember when its folder is open to everybody.
- Two-player Underground play writes a few errors into the log. Play carries on.
- If you get stuck at the event `ev_guinness_global_btl`, please report it. It stalled in an early test and has passed since.

## Differences from Luminescent Platinum and uDPRE

Lustre's port of Luminescent Platinum matches the mod, and its Nuzlocke mode matches uDPRE's, except where they have a plain bug:

- **Sinnoh Pokédex completion** checks the right species (the mod's check looked at the next one).
- **The Great Marsh binoculars** show the Pokémon of the area you look at (in the mod every area showed the same one).
- **The party window** no longer closes at once after a rename if you pressed B on the same frame.
- **Barry's Pokétch** is not shown on his battle-size model (the opening and his battles). The mod lays it on the orange cuff of his sleeve, where its strap and screen look as if they came through the cloth.
- **Nuzlocke, automatic withdrawals** (the whiteout rule and the encounter-order refill) skip a Pokémon the run's own party rules refuse (unique types, team size, a marked Pokémon), taking the next one in the boxes. uDPRE withdraws it anyway. If none passes, nothing is withdrawn: after a whiteout the run ends as it does when the boxes hold no one.

The full list is in [LUMI_PORT.md](LUMI_PORT.md#departures-from-the-source-each-documented-at-the-spot).

## Corrected bugs of the original

The original game, or Luminescent Platinum in its mode, also has these. Where correcting them changes what you see, it is listed here.

- **Poké Radar:** a grass layout that left no grass at the current rank no longer freezes the game during the draw.
- **A save file missing beside its backup:** when SaveData.bin is missing or holds no game but Backup.bin holds one, Lustre asks
  before the game starts: **Restore the backup** (A) makes the backup your save, **Start a new game** (Y) first copies the backup
  to `earlier saves`. The game starts a new game there without asking, and that game's first autosave replaces Backup.bin; its
  only way to the backup is a hidden button combination (B + X + Up) on the title screen.
- **Save card:** a save whose location the installed game data has no entry for, such as a save from another version or data
  set, shows "Unknown location" on the save card of the backup screen and the start menu. The game threw an error there, and
  in Lustre the start menu could not open. A save card that still cannot be shown is replaced by the save file's own card.
- **Asset loading:** a second request for an asset whose bundle is still loaded no longer waits forever after the first
  request has finished.
- **Pokétch buttons:** a button held when a message or event opens is released without being pressed, and a press or release
  made during the message no longer fires a button when it closes. A button dragged and released over another button no longer
  stays held.
- **Dot Artist app:** drawing through the margin past the canvas edge no longer keeps shading the edge dot.
- **Friendship Checker app:** releasing outside the display ends the hold, so the Pokémon leave their touched pose and the next
  touch is not taken as a long press.
- **Network errors:** when a second error arrives while an error window is open, the first window still reports its own error
  level when it closes.
- **Link play:** if more session events arrive than the delay queue holds, the session ends with an error instead of losing the
  events silently.
- **Ball capsules with other players:** trading capsules without a decorated one of your own no longer stops both players, and
  another player's contest entry can no longer overwrite the seals on your own capsule.
- **Luminescent mode, Pokémon box:** an egg no longer counts as your last battle-able Pokémon, so it can be released while only
  one battle-able Pokémon is left. The key hint shows Judge whenever the Plus/Minus button opens Judge.
- **Balloons over heads** (a trainer's "!", a bite while fishing) keep their pictures. After the first battle, sometimes
  before, they were white squares until the game was started again.

## Earlier versions

### 1.0.3 (Windows and Linux)

Fixes the Pokémon in the PC boxes standing too far to the right in full screen and in any window larger than 1280 x 720.

### 1.0.2 (Windows)

Fixes a window that stays black or white after Lustre starts on Windows with an AMD graphics card (seen on a Radeon RX 9070 XT; with this version
its first page appears there). It has the fix of 1.0.1 as well. Linux does not have this fault.

### 1.0.1 (Windows)

Fixes Lustre 1 closing itself on Windows, usually seconds to minutes after its first page opened. Linux does not have this fault.

## Reporting a problem

Say what you did, what you expected and what happened, and where in the game. Attach `logs/Lustre.log`
([where things are](../README.md#where-things-are-stored)), name your OS, CPU, GPU and driver, and add a save from just before the
problem if you can. Never attach game files, the files in `data/` or a build that contains them.

## Credits and licence

Lustre's own work is under the [MIT License](../LICENSE). It began as a fork of **uDPR** by **pkdec** (MIT) and builds on the work
of many others: see the [credits](../README.md#credits) and [THIRD_PARTY.md](../THIRD_PARTY.md).
