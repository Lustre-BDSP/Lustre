# Lustre on iPhones and iPads

(For developers. For players: [PHONES.md](PHONES.md).)

**Being built; the game has not run on a phone yet.** The way it works:

| Part | How | State |
|---|---|---|
| Code | iOS lets no app make code at run time. The app is compiled with IL2CPP; the game's code is interpreted (HybridCLR) | runs as a Linux test player |
| The game's data | converted by the phone from the player's own copy ([PHONES.md](PHONES.md#converting-on-the-phone)), or prepared on a PC: `--prepare --for ios --data <folder> --dump <your dump>`; or in the menu, Options, Prepare for a phone; two files ([DATA_FILES.md](DATA_FILES.md)), put into the app's folder with the Files app | written, not run |
| The game's code | in that file, never in the app. It is read where it lies in the file, so it does not count as the app's memory | written, not run |
| Shaders | Metal, as for the Mac | as on the Mac |
| Converting on the phone: native parts | the shader compiler, the translator to Metal ([native/phones](../native/phones/README.md)) and the Kraken decoder ([native/kraken](../native/kraken/README.md)) as static libraries, linked into the app | linked on Linux against the names of the system the Mac's libraries use; not run on an iPhone |
| Textures | ASTC stays, BC becomes ETC2 / EAC (iPhones before the A17 Pro read no BC) | converter as for Android |
| Sound | Wwise's own iOS engine (`native/ios_sound`) | compiles, not heard |
| Movies | the game's are WebM with VP8 | a small check app plays one on an iPhone |
| Building | an Xcode project, made on Linux; a Mac with Xcode builds and signs it | a small check app builds |

## Make the Xcode project

1. Unity's iOS module, `"build_target": "ios"` in the setup config.
2. `native/ios_sound/build.py` (its README).
3. A Linux product player of the same commit, and the game's code in its phone form (`code/Assembly-CSharp.dll` out of a file made with `--prepare --for ios`)
   in a folder of its own: `LUSTRE_PRODUCT_HYBRID`. The build reads it to decide what the app must keep; it is never copied into the app.
4. The patched IL2CPP sources, from [HybridCLR-Lustre](https://github.com/Lustre-BDSP/HybridCLR-Lustre): its `unity7/install_sdk.py <project> --editor <Unity 7000.0.0b2> --ios`,
   then `UNITY_IL2CPP_PATH` set to the folder it prints.
5. `setup/stages/product.py --ios-sound <folder> --editlayer-from <Linux product player> --converter-from <the finished Linux package made of it>/program`.

The last step goes over the project (`setup/lib/xcode_fix.py`), so that Xcode has nothing to complain about.

## On the Mac

You need Xcode, opened once. Copy the whole project folder to the Mac (packed as `.tar.gz` it keeps the programs' right to run).

- **For your own iPhone:** open `Unity-iPhone.xcodeproj`, choose the target **Unity-iPhone**, **Signing & Capabilities**, your team; choose the phone at the
  top, **Run**. The iPhone asks for Developer Mode (Settings, Privacy & Security) the first time.
- **An unsigned app for others:** double-click `make_ipa.command`. It builds without an Apple ID and leaves `Lustre.ipa` beside it, after taking this
  Mac's folder names out and checking that nothing of the game is in it. Whoever installs it signs it with their own Apple ID. **Not run on a Mac yet.**

- **More memory (off, untested):** `product.py --ios-more-memory` lets the app ask for Apple's entitlement `com.apple.developer.kernel.increased-memory-limit`;
  in a finished project the same is **+ Capability**, Increased Memory Limit. It counts only in an app signed with it, so not in the unsigned one, and
  whether a free Apple ID may sign it was not tried. If signing complains, take it out again: Lustre runs without it.

Do not give the Xcode project itself to others: it holds Wwise's library for developers and parts of Unity's build tools, not only a finished app.

## Rules on iOS

- No code made at run time, no libraries loaded at run time, no other programs started.
- Writing only in the app's own folders. `Documents` is what the Files app shows.
- The system ends an app that takes too much memory: 3,376 MB on an iPhone Duo with 12 GB. The aim is an ordinary phone with 6 or 8 GB.
  What converting takes is in the log, stage by stage: [PORTING_ANDROID.md](PORTING_ANDROID.md#the-memory-log-of-a-conversion).
