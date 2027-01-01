# Lustre on Android

(For developers. For players: [PHONES.md](PHONES.md).)

Brilliant Diamond as an app: IL2CPP, the game's code interpreted by HybridCLR like on an iPhone ([PORTING_IOS.md](PORTING_IOS.md)), Vulkan as on Linux and
Windows. The phone converts the player's own copy of the game itself ([PHONES.md](PHONES.md#converting-on-the-phone)), or takes in a file made on a PC. **It has not run on a phone yet.** In Android 15's emulator (2026-12-24) the phone's own APK shows the start page and the
file chooser, plays the opening, reaches the title and the field, and there: touch stick, tap to walk, menu, bag, saving, a wild battle, a walk in Jubilife City, and a new game with its
name typed.

## Making it

1. A Linux product player with its edit layer (`setup/stages/product.py`, `build_target` `linux64`).
2. The game file, with that player (for the way with a computer, and for the game's code that step 3 needs):
   `Lustre --prepare --for android --data <empty folder> --dump <your game>`. ASTC textures stay as they are, BC ones become ETC2 (no phone can be relied on
   to read BC), shaders are the ones of Linux and Windows. It writes the big file and the small one ([DATA_FILES.md](DATA_FILES.md)); the phone needs both, and
   after a new version the small one alone. In the player's own menu: Options, the last row, Prepare for a phone (`PcStartScreenPhone.cs`, `PcForPhone.cs`: the same run in a process of its own).
3. The app: `build_target` `android`, `LUSTRE_PRODUCT_HYBRID` = a folder with the game's code, the patched IL2CPP sources (HybridCLR, below), then
   `setup/stages/product.py --editlayer-from <that Linux player> --converter-from <the finished Linux package made of it>/program --apk <file>`. Unity exports a Gradle project; `setup/lib/android_app.py` finishes it,
   builds the APK, signs and checks it. `--debuggable` makes a test build whose folder adb can write (`run-as`); never for a release.

Unity's Android module brings everything that is needed (SDK, NDK, JDK, Gradle). Gradle runs with `--offline` and, where `bwrap` is there, without a network: its
Android plugin has to be in `~/.gradle` from an earlier build. Unity's development layout wants `Platforms/Android` of its IL2CPP folder under
`CI/artifacts/publish/` as well.

**Wwise:** the Android platform of the Unity integration 2019.2.5, from your own installation (`wwise` in the setup's config). Release libraries only. They are built
for pages of 64 KB, so 16 KB phones can load them. Their file reader takes 32-bit positions; the data file keeps its sounds in the first 4 GB for that
([DATA_FILES.md](DATA_FILES.md)).

**HybridCLR:** the interpreter and the patches for Unity's IL2CPP runtime are in [HybridCLR-Lustre](https://github.com/Lustre-BDSP/HybridCLR-Lustre).
Clone it and run its `unity7/install_sdk.py <project> --editor <Unity 7000.0.0b2> --android` on the project that `product.py --until project` leaves in the work folder, then set
`UNITY_IL2CPP_PATH` to the folder it prints. `Packages/com.code-philosophy.hybridclr/Data~/unity7_runtime.json` names the commit that belongs to this version of Lustre; with
an original HybridCLR the game does not run (every method loses its last `catch` or `finally`, and saving never ends).

**The signature:** without `--android-key` a test key is made in the work folder. Android only updates an app with the same key, so a release needs one key that is
kept safe for good: `--android-key <keystore> --android-key-password <file with the password>`, without `--debuggable`. Only the file's name is passed on. The build
prints which key signed and the certificate's SHA-256.

## Windows build host

The Unity Android module and official project-local HybridCLR installation also work on Windows. Use the same project and runtime installer steps above with the Windows editor. Your local Wwise integration needs the Android player and Windows editor platforms.

The Android finisher accepts a same-source Windows product player as --editlayer-from. Build that Windows player with build_target set to win64 and product.py --native-editlayer on Windows. The edit-layer stage publishes its Managed/ facades after the Windows player exits. Supply a compatible finished desktop package containing converter/scripts.pack with --converter-from. The Android app imports the separate files exported by the desktop application. Use a hydrated Gradle home from the matching Unity module for the offline Android build.

## What is Android's own (`native/android_app`)

| Part | What it does |
|---|---|
| `LustreApp` | first code of the app: opens the log before Unity is loaded, writes how Android says the last runs ended, keeps its crash report |
| `lustre_phone.c` | the log's six functions (PcPhoneLog, the same as in `native/ios_app`), a crash's signal and calls |
| `LustreShare` | "Share log" on the icon: log, settings and newest screenshots as one file in Download, then Android's share menu. Works when the game does not start |
| `LustrePicker` | Android's file chooser. The file is copied into the app's folder, because Unity and Wwise need a path |
| `LustreFolder` | Android's folder chooser, for an import: the parts that are needed of a Switch game's folder are copied into the app's folder |
| `LustreBytes` | copies a chosen file for those two, from a pipe too; stops when the phone has no room left |
| `LustreCopy` | the player's own copy of the game (folder or `.nup`), read where it lies through Android's descriptors; the right to read it is kept (`PcChosenCopy`) |
| `LustreAgain` | starts the app anew: once the game file is in place, and wherever the PC versions start their program again |
| `LustreActivity` | "back" is the game's B; where a name is typed it takes a letter away |

- **Permissions:** network (multiplayer) and the two for hearing sessions in the same Wi-Fi. None for files.
- **Folder:** `Android/data/org.lustre.lustre/files`, Unity's `persistentDataPath`. Removing the app asks whether its data shall stay.
- **StreamingAssets** are no files on Android: `PcShipped` copies the player's own ones out once per build.
- **What converting and importing on the phone needs is in the app:** the code generator (C#, compiled with IL2CPP like the rest), the readers of `.nup`, `.zip`, `.7z` and `.rar`, the shader converter (`liblustre_shader_compiler.so`, `Lustre.ShaderXlate`), from
  [native/phones](../native/phones/README.md), and the Kraken decoder (`liblustre_kraken.so`), from
  [native/kraken](../native/kraken/README.md): committed builds that Unity puts into the app.
- **Mods, the National Dex and music** are imported on the phone too: an app sees only its own folder there, so what the player chooses is copied into it first, and that copy is deleted afterwards.
- **The start menu by touch:** a tap takes the nearest thing within about two millimetres of the finger (`PcMenuScreen.Under`); a swipe sideways turns the tabs, one up or down
  scrolls the list under it, and the words in the key bar are buttons.

## The memory log of a conversion

`PcStageLog`, on phones always, on a computer with `LUSTRE_STAGE_LOG=1`. While the game, a mod, the National Dex or music is converted, each stage writes a line when it starts
and one when it ends, at once: into `Lustre-log.txt` (a computer: Unity's log) and into `Lustre-memory.txt` beside it, which keeps earlier conversions too.

`end   edit layer | most 1034 MB, least left 1970 MB | now used 612 MB, left 2388 MB | of it managed 402 MB | anonymous 604 MB, in swap 8 MB, files 212 MB, RSS 816 MB, PSS 790 MB | 1 worker | 20.4 s`

- **used** is what nobody can take back. iOS: `phys_footprint`, the number iOS ends an app by. Android and Linux: anonymous and shared memory with what lies in swap (zram). Files that
  are only mapped are apart, and so is what the graphics driver holds on Android.
- **left:** iOS: what it still allows this app (`os_proc_available_memory`). Android: `MemAvailable`. Linux: that, or what a memory cgroup leaves if it is less.
- **most** and **least left** are the stage's own: looked at twenty times and four times a second. Stages that run side by side (shaders beside bundles) show the same memory.
- The last line, `CONVERTED ...`, has the most of the whole run and the stage it was in. That number and a margin is what a phone has to allow.
- `Lustre-converting.txt` is there only while a conversion runs. If it is there at a start, the log says "The last conversion stopped during ..., with ... MB used and ... MB left"
  (`PcStageLog.Stopped` for the pages), and whether Lustre was in the background then.
- Android's and iOS's own calls for memory are noted as they come. How Android says a run ended stands at the beginning of the next log.

## Testing in the emulator

Unity passes over graphics drivers that draw with the processor, and then says the device does not meet the requirements. Start the app with
`am start -n org.lustre.lustre/org.lustre.app.LustreActivity -e unity "-force-device-index 0"`; the APK stays the phone's.

- Software drawing: `-gpu lavapipe` reaches 30 pictures a second at the title, 3 to 10 in the field. It aborts (an assertion in Mesa,
  `vk_common_CmdBeginRenderPass2`) as soon as the app goes into the background. `-gpu swiftshader` survives that on the start page, but hangs in the game.
  So going into the background and back **inside the game** needs a real phone.
- `input tap` is shorter than one of the game's pictures. Hold for 120 ms or more: `input swipe x y x y 400`, `input keyevent --duration 150 KEYCODE_Z`.
- Unity ends adb's service after every Android build, and a copy that runs then is cut off. `ANDROID_ADB_SERVER_PORT` gives the test a service of its own.
- Only one test at a time: a second one ends the first one's app (Android's record says FORCE STOP then, and no crash).
- Scripts as on the PC: the lines `-pcinput` and the script's path in the app's `args.txt`.

## Known limits

- **Thread stacks.** IL2CPP ignores the stack size a program asks for its threads on Android; Unity turns that on for iOS only (`IL2CPP_ENABLE_PLATFORM_THREAD_STACKSIZE`,
  `os/Posix/ThreadImpl.cpp`). Every thread got Android's 1 MB, and the code generator ended the app in the game's largest methods: signal 11, without a crash record. The switch is on
  for every IL2CPP build of ours (`additionalIl2CppArgs` in ProjectSettings), and `setup/lib/android_app.py` refuses a project without it. It concerns C#'s threads only, not the
  engine's or the sound's. A thread that asks for nothing has 1 MB, as before; .NET's own watcher of its thread pool has 256 KB; the generator's 16 and 256 MB are address space, of which a phone
  gives memory only for what is used (the largest methods used about 3 MB). Where a phone refuses such a thread, for example because it limits an app's address space, half of it is tried, down to
  8 MB (`DeepThread` in the generator; the log says which size was used). If that is refused too, the page says that this phone cannot convert by itself and offers the way with a computer.
  A Linux test player hides all of this, since Linux gives every thread 8 MB: test with a phone's stacks (`ulimit -s 1024`).
- **The x86 emulator loses objects.** It translates ARM code, and the garbage collector of IL2CPP cannot see there what a stopped thread holds in its registers. The collector stops threads with a
  signal and reads their stacks (`bdwgc/pthread_stop_world.c`, `GC_suspend_handler_inner`). On a phone the kernel puts the registers on that stack with the signal, since the handler asks for no
  stack of its own (`GC_stop_init`, no `SA_ONSTACK`). The translation keeps them elsewhere: measured in Google's x86-64 emulator with Android 15, 0 of 8 registers were on the stack in 200 stops
  while computing and 200 while waiting in `read()`; on a PC's kernel all were. An object held in a register only is then given away while it is in use, and the app ends or reads garbage anywhere.
  Such a crash says nothing about phones: a test that failed there ran clean on a Pixel 9 (2026-11-28) in Lustre's forerunner; today's app has not run on a phone yet. `tools/emulator_collector.py` makes a test app whose collector copies the registers itself; `android_app.py` refuses every app with that collector.
  Unity has no Android player for x86-64, so there is no app without the translation. iPhones are not concerned: there the collector asks the system for each thread's registers
  (`bdwgc/darwin_stop_world.c`, `thread_get_state`, x0 to x28 and lr).
- 64-bit phones with Android 10 and Vulkan 1.1 only. In the emulator the app used up to 1.8 GB in the field and in a battle, the
  driver's share not counted; on a phone it has not been measured, and 4 GB phones are not promised.
- Back is sent as a key, so the touch buttons hide until the next touch.
