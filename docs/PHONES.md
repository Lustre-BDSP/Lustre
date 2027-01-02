# Lustre on a phone

**The Android app is on the [Releases](https://github.com/Lustre-BDSP/Lustre/releases/tag/release-1.2.0) page, `Lustre-android-….apk`.** It is new and lightly tested: the game was played on one real device so far, an AYN Thor. **The iPhone version is not released yet.** See [what was tested](#what-was-tested), including the [Android performance and texture tests](ANDROID_PERFORMANCE.md#validation).

There are two ways to the game on a phone, and you can choose:

- **Convert here:** the phone converts your own copy of the game itself. [Converting on the phone](#converting-on-the-phone) says how.
- **Take files from a computer:** Lustre on a computer makes the files, and the phone only takes them in: the game, Luminescent Platinum, other mods,
  character packs, the National Dex, and music from other games. The pages below start with this one.

Both give the same game. What of this was really tried stands in [what was tested](#what-was-tested).

> **The app contains no game.** You make the game's files yourself, from your own copy of the game, on the phone or with Lustre on a computer. Never share them: they
> are the game's copyrighted content.

## What you need

- **A computer** with the same version of Lustre for Linux, Windows or Mac, on which your game is already set up ([Getting started](../README.md#getting-started)).
  Your copy of the game has to be there too: the folder with `exefs` and `romfs`, or the `.nup` file.
- **An Android phone** with a 64-bit processor, Android 10 or later and Vulkan 1.1, **or an iPhone or iPad** with iOS 16 or later.
- **Memory:** the aim is a phone with 6 GB or more. Less is not promised.
- **Free space:** about 6 GB on the phone for the app and one game, and what you add to it ([sizes](#sizes)). On Android the largest file once more while it is
  copied in; the copy in Download can be deleted afterwards. On the computer as much as the files need.
- A cable.

## 1. Make the files on the computer

1. Start Lustre on the computer. In its start menu choose **Options**, then the last row on the left, **Prepare for a phone**.
2. Choose **iPhone** or **Android**. The two need different files.
3. **Files go to** is the folder they are put into. Keep the same one for the next time.
4. Below it is a list of what is installed on this computer: the game, the other edition, mods, the National Dex, each game's music. Tick what
   the phone shall get. The list says about how big each one becomes, and whether it is new, changed, or made already. What a ticked one needs is
   made with it.
5. Press **Start**. The game takes some minutes, a National Dex longer. You can stop it; the next time it goes on from there.

Lustre makes them from what you imported here, so your copies of the games and the mods' archives have to be where they were. If one is gone, its row says so, and
you choose it anew.

Each thing becomes a file of its own, `Luminescent Platinum.lustre` for example. The game itself is two: a big one, `Brilliant Diamond.lustre` (about 5.5 GB), and a small
one, `Brilliant Diamond update.lustre`. **The phone needs both.** With Shining Pearl they have its name. The game you play on the computer stays as it is.

### Sizes

| File for an Android phone | Size |
|---|---|
| Brilliant Diamond, both files | 5.6 GB |
| Luminescent Platinum | 1.7 GB |
| Lumi Resaturated (a mod with new textures) | 0.8 GB |
| Playable Characters G01 (one character pack) | 0.5 GB |
| National Dex, from Violet alone | 8.8 GB |
| Music of Let's Go, Pikachu! and Let's Go, Eevee! | 0.18 GB |
| Music of HeartGold and SoulSilver | 2 MB |

Measured with files Lustre made. Music has the same size on every system.

The app and the Lustre on your computer have to be **the same version**.

## 2. Android

1. Download the APK from the [Releases](https://github.com/Lustre-BDSP/Lustre/releases/tag/release-1.2.0) page, on the phone or on the computer to copy it over, and open it on the phone. Android asks whether you want to allow apps from this source; that is
   because Lustre is not from the Play Store. Google is making this stricter from country to country; your phone may ask for more steps.
2. Connect the phone with its cable, choose **File transfer** on the phone, and copy the files into the folder **Download**.
3. Open Lustre. Choose **Take files from a computer**, press **Choose a file...** and choose them, several at once or one after the other, in any order. Lustre copies each into its own
   folder and says what is still missing: the game's small file, or Luminescent Platinum for a National Dex.
4. Press **Start the game**. Lustre opens its start menu, and **Start** there starts the game.
5. When it runs, delete the files in Download. Lustre has its own.

## 3. iPhone and iPad

**There is no ready-made iPhone app yet.** Apple lets an app onto an iPhone only when it is signed with the Apple ID of a developer or of the phone's owner,
and the app itself has to be built on a Mac. Who knows Xcode can build it from Lustre's source: [PORTING_IOS.md](PORTING_IOS.md). An app signed with a free
Apple ID runs for seven days and is then signed again; the saves stay.

Then the game's files:

1. Connect the iPhone with its cable. On a Mac open **Finder**, choose your iPhone, then **Files**. On Windows open **Apple Devices** or iTunes and go to
   **File Sharing**.
2. Drag the files onto **Lustre**.
3. Open Lustre on the iPhone. It finds the files and moves them into place, in any order.

## Converting on the phone

1. Copy your copy of the game to the phone with the cable: the folder with `exefs` and `romfs` (about 5 GB), or a `.nup` file. On Android put it into a folder of its own,
   for example in **Download**; Android does not let an app read Download itself. On an iPhone it can lie anywhere in the Files app.
2. Start Lustre, tap **Convert here**, then **Choose the folder...** or **Choose a .nup file...**. Lustre remembers the choice. No permission for all files is needed.
   Or put it into Lustre's own folder: on an iPhone as described above, on Android into `Android/data/org.lustre.lustre/files`. Lustre shows how much has arrived and
   says when it is all there.
3. Put the phone on its charger, close the other apps, press **Convert and play**, and leave Lustre open and in front. The screen stays on.
4. When it is done, Lustre says so. If it asks for it, close it and open it again. After that your copy can be deleted from the phone.

- **Free space:** 7.3 GB, besides your copy (5 GB). The finished game takes 5.6 GB of it (6 GB on the few phones whose graphics chip reads a PC's texture formats). Your copy is read where it lies, a `.nup` file too: nothing is copied or unpacked first.
  Lustre shows what it needs and what is free before it begins.
- **iCloud Drive and other services (iPhone):** your copy has to be on the phone itself. If a part of it is only in iCloud, Lustre says so and does not begin: hold your finger on the folder
  in the Files app, choose **Download Now**, and choose it in Lustre again once it is loaded.
- **When it was ended:** open Lustre again and tap **Convert here** and **Convert and play**. It goes on with what was finished;
  only the files it was at just then are made again. While the game's code is made, only its preparation begins again (two minutes on the PC below).
  The bar shows the whole conversion by the time its steps take, and begins where the last run came to.
  The longest piece that cannot be divided is one shader of the game: about a minute there, longer on a phone.
- **Memory:** this is the hard part. The system ends an app that takes too much. Lustre needs 2.7 GB that the system still gives it (measured on a PC: the whole
  conversion went through with 2.7 GB, 0.5 GB of them never used; in Android's emulator, with nothing to hold it down, it took up to 3.3 GB: 2.8 GB of its own and what it shares with the
  graphics driver there; files that are only read are not counted). How much an app gets is up to the phone; closing other apps helps on Android. Lustre tells you before it begins when it is probably too little,
  and after such an end at which point it happened. Then take the files from a computer.
  Making the game's code also needs one large block of addresses, most of which stays empty. If a phone refuses that, Lustre tries smaller ones; if it refuses all of them, Lustre says that
  this phone cannot convert by itself.
- **Time:** not measured on a real phone yet. A PC that was held down to a phone's memory and four cores took 25 minutes, and 30 with only just enough memory.

## Adding a mod, the National Dex or music later

The pages **Mods** (**Add a mod** and **National Dex** there) and **Music** (**Import**) offer both ways again.

**Take files from a computer:** make the file on the computer, as in step 1, and copy it to the phone. **Add to Lustre**, the last row under **Options**, takes it too, and files that
you put into Lustre's own folder are found when Lustre starts.

**Convert here:** the phone reads your own copy itself. Lustre opens the phone's own chooser:

| | What you choose |
|---|---|
| A mod | its archive as you downloaded it: `.zip`, `.7z` or `.rar` |
| Music of a DS or 3DS game | the game's file |
| Music of a Switch game | the folder with its `romfs` |
| Songs of your own | one or more `.mp3`, `.ogg`, `.wav` or `.m4a` files, under **My files** |
| National Dex | one game after the other: the folder of a Switch game, the file of a 3DS game |

- **Android** copies what an import needs of your choice into Lustre's folder first, and deletes that copy afterwards. Your own file stays as it is. **An iPhone** reads it where it lies.
- **Free space** is checked before anything is written. If there is too little, Lustre says how much is needed and how much is free.
- **Keep Lustre open and the phone on its charger.** An iPhone stops an app that is not in front; the import goes on when you come back. If the system ends Lustre, it tells you the next time.
- **Memory and time**, measured on a PC held to 3.4 GB and four cores; a phone is slower. The open menu itself takes about 1 GB there. Music took up to 0.15 GB more and less than
  half a minute for each game, a character pack 0.2 GB and 41 seconds, a mod of 1,800 files 0.9 GB and five minutes, Luminescent Platinum 1.2 GB and three minutes,
  the National Dex of all nine games 1.0 GB and an hour and three minutes. If a mod or the National Dex
  probably needs more than the phone has free, Lustre says so first; **Try anyway** starts it all the same.
- **When it was ended:** of a mod or music nothing half-made is kept; choose **Import again**. A National Dex goes on where it was: open its page, tap **Convert here** and choose **Go on**. On an iPhone
  choose the same games again first.

A file that was made for another system, by a version of Lustre that does not fit, or that was damaged on its way is refused, and Lustre says why. (The game's own big file is
not read through first; only a copy that broke off is noticed.)

An iPhone app cannot start itself again. When a new mod or another game needs that, Lustre asks you to close it and open it again.

## Playing

- The picture is always wide: hold the phone sideways.
- **Touch:** the left side of the screen is the stick, the buttons are on the right. You can also tap the place you want to walk to, and tap menus and
  answers. In the start menu, swipe sideways to turn its pages, and up or down in a list.
- **The touch menu** is the key with three bars, at the top of the screen while you walk and at the top left in a battle. It has what a keyboard has keys for:
  fast-forward, the next song (once the game plays music you chose), Photo Mode in a battle (once it is on), Soft Reset (once it is on; not on an iPhone), and simpler
  controls for walking.
- **Fast-forward** needs frames to spare: at 60 frames a second the game runs at most twice as fast, at 120 four times, at 30 not faster at all. The options
  offer only the speeds the chosen frame rate has room for, and say so where there is none.
- **Photo Mode:** one finger turns the camera, two fingers bring it closer and move it up or down, the round button takes the photo, the cross leaves. Photos
  are in Lustre's folder under `screenshots`; on Android also in the phone's gallery, in the album Lustre.
- **Mega Evolution, Z-Moves and Terastallization** (Luminescent Platinum): tap their bar in the list of moves, then the move.
- **Controllers** work too, and the buttons on the screen hide while you use one.
- On Android the phone's **back** is the B button.

### Options

A phone has the same options as a computer, and they start the same way: as the original game. Shadows, mirrors and better water cost a phone more than a
computer; turn them back if the game gets slow or the phone warm. The frame rate starts at 60. Only these are missing:

- the window, the resolution, V-Sync and HDR;
- the upscalers DLSS, FSR 2 to 4 and XeSS. The render scale is there, with STP and FSR 1, on an iPhone also MetalFX;
- Soft Reset on an iPhone, where no app can start itself again.

## Your saves

They are in Lustre's folder on the phone, in the Switch's own format:

- iPhone: in the **Files** app, **On My iPhone**, **Lustre**, `saves`.
- Android: `Android/data/org.lustre.lustre/files/saves`. New Android versions show this folder only to a computer on the cable, and some not even there.

Removing the app removes them. On Android, removing asks whether to keep the app's data.

You need not go to that folder. In the start menu, on the page **Games**:

- **Export save** on Android puts a `.zip` with the save into **Downloads** and opens the phone's list of apps to send it with. On an iPhone it lies in Lustre's folder,
  in `saves/exported`, for the Files app.
- **Import save** on Android opens the file chooser; take a `SaveData.bin` or such a `.zip`. On an iPhone put the file into Lustre's folder with the Files app
  first; the page then lists it. The save you had is kept in the folder `earlier saves`.
- **Mystery Gift** adds a gift file (`.wb8`). On an iPhone put it into the folder `gifts`.

## Multiplayer

A phone can host and join like a computer, and everybody needs the same version of Lustre. Join with the host's code. Sessions in the same network are also listed
by themselves on Android. An iPhone neither lists them nor shows up in the lists of others, because Apple allows that only to apps with a special
permission; with the code it hosts and joins like the others. When an iPhone asks whether
Lustre may find devices in your network, allow it: multiplayer in your own network does not work without. If a phone
leaves Lustre for another app, it can come back within half a minute and play on. After that its place in the session is lost, and Lustre says so; if it was
the host, the session is over for everybody.

## Updating

**Using an Android export from before the texture fix?** [Regenerate the base and update files in an empty folder](ANDROID_PERFORMANCE.md#regenerate-your-android-game-files). The usual update steps below apply to subsequent updates.

1. Update Lustre on the computer, and start your game there once.
2. **Prepare for a phone** again, with the same folder in **Files go to**. For the game, a mod or the National Dex Lustre often makes a small file, whose name ends in
   `update`. A phone that has the big one from this folder needs only that.
3. Install the new app **over** the old one, without removing it. Saves and settings stay.
4. Give the phone the new files, as the first time.

## What was tested

| | Android | iPhone |
|---|---|---|
| The app starts, takes the game's files | in Android's emulator on a PC, with the phone's chooser: the big file alone, and the big and the update file chosen together; ended during the copy, it asks for the file again and keeps nothing half-made | not yet |
| Converting the game on the phone | on a Linux PC held to a phone's memory, with the same kind of app; in Android's emulator, from a `.nup` file and from a folder: each stopped once on the way, gone on with, and compared with a PC's conversion afterwards | not yet |
| Making the files of mods, the National Dex and music on a computer | on a Linux PC | Luminescent Platinum and a character pack, on a Linux PC |
| Converting mods and music on the phone | on a Linux PC held to a phone's memory, with the same kind of app | not yet |
| The phone's own chooser: a folder with the game, a `.nup` file, still there after a restart | in the emulator, in Lustre itself | not yet |
| A chosen copy that is only in iCloud, was moved or deleted, or may not be read any more | Android's chooser is asked for files on the phone only; moved or deleted: in the emulator, in the small test app | cannot be run on a PC: written by Apple's documentation, checked by a compiler with stand-ins for Apple's headers only |
| Ending the app while it converts, again and again | on a Linux PC held to a phone's memory | not yet |
| Taking them, and the pages for it | on a Linux PC that behaves like a phone | not yet |
| Playing with Luminescent Platinum, a texture mod and the National Dex, from such files | a first battle on a Linux PC that behaves like a phone; on Android not yet | not yet |
| Title, walking, menu, bag, saving, a battle | in the emulator; with a game converted there: a new game up to the first steps in the bedroom, by touch (it is very slow there); on a Linux PC that behaves like a phone, by touch alone: a new game up to Sandgem Town with saving and loading, and single parts of the later game (a gym, a double battle, catching, learning a fifth move, the contest pages) | not yet |
| Sound | in the emulator | not yet |
| Leaving the game for another app and coming back | on the start page only | not yet |
| Multiplayer | a phone's kind of app together with a computer's Lustre, both on one Linux PC; between two devices not yet | not yet |
| On real hardware | Brilliant Diamond on an AYN Thor with freshly exported game files, see [Android validation](ANDROID_PERFORMANCE.md#validation) | a small test app only |
| Performance and frame pacing | short [60 and 120 Hz benchmarks](ANDROID_PERFORMANCE.md#validation) on the AYN Thor | not measured |
| Memory while other threads work (IL2CPP's garbage collector) | read in its source, not tried on a phone: the registers of a stopped thread lie on its stack (`pthread_stop_world.c`, `GC_stop_init` and `GC_suspend_handler_inner`) | read in its source, not tried on a phone: the system is asked for the registers (`darwin_stop_world.c`, `thread_get_state`) |

Chromebooks and Android emulators are not supported, and files from a computer are no promise that Lustre runs there: they translate the app's code, and it can end at any moment.

## When something goes wrong

- **Android:** hold the Lustre icon and choose **Share log**. It puts the log, your settings and the newest pictures into one file in Download, and offers to send it.
  It works even if the game does not start.
- **iPhone:** in the Files app, Lustre's folder, `Lustre-log.txt`, and `Lustre-memory.txt` if it stopped while converting.
- "This version of Lustre needs a new game file": the app and the files were not made by the same version. See [Updating](#updating).

Please [open an issue](../README.md#reporting-a-problem) with the log, and say which phone you have. For developers: [PORTING_ANDROID.md](PORTING_ANDROID.md),
[PORTING_IOS.md](PORTING_IOS.md).
