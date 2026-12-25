# Lustre on macOS

Lustre builds for Apple silicon Macs, from a Linux or Windows PC, without a Mac or Xcode. It is a **test build**. The game has run on one
Mac so far (M1 MacBook Air, 8 GB, macOS 27.3, 2026-12-23): opening, bedroom and Twinleaf Town, with sound, at about 42 frames a second in
2880x1800. Unity 7 players need macOS 12 and Apple silicon; there is no Intel version.

| Part | State |
|---|---|
| CoreCLR, code generated at run time, files, SDL3 controllers, BC and ASTC textures, MetalFX | work on the M1 (check app) |
| Shaders converted to Metal | the game's 79 are converted and draw on the M1. The first runs showed two faults (the towns' ground, the bedroom's television; below), corrected since and not yet seen there |
| The player and the game's code | build and sign on Linux; run on the M1 |
| Sound | Wwise's iOS engine with our shim plays the game's sound on the M1 |
| Converting the game on the Mac itself | built in, not tried on a Mac yet: the app looks whether its shader libraries work, and takes a file from a PC (below) in any case |
| Release package | `release.py` with `"build_target": "macos"`: a .zip with the app and a read-me, checked like the other two |
| Setup, updates, National Dex and mods for a Mac | not yet; these stages say so |

## Build and prepare on a PC

1. Unity's "Mac Build Support (CoreCLR)" module, `"build_target": "macos"` in the setup config.
2. Sound: `native/ios_sound_on_mac/build.py` (its README). Without it, `native/silent_sound` gives a player that plays nothing.
3. A Linux product player of the same commit (`setup/stages/product.py`), then the Mac player:
   `setup/stages/product.py --mac-sound <folder> --editlayer-from <Linux product player>`.
4. The converter's Metal part, `native/shader_msl` (its README), beside the Linux player's other plug-ins.
5. On the PC: `Lustre -batchmode -nographics --prepare --for mac --data <folder> --dump <your dump>`. It writes
   `<folder>/Brilliant Diamond.lustre` for the Mac, with the game's code in it.

The prepared file holds **your own game**: it is for your own Mac only, never for a package. The app holds nothing of the game.

## On the Mac

`Lustre.app` may lie anywhere. Its first start asks for the prepared file, checks that it is for a Mac and for this version, and moves it into
Lustre or uses it where it lies. Data, saves, settings and logs are in `~/Library/Application Support/Lustre`, or beside the app when a folder `data`
lies there.

The game's code has to lie among the player's files, and the app must stay as it was downloaded. So the app copies itself to `program/Lustre.app` in
that folder (a clone: no room on the Mac's own disk), puts the code there and goes on in the copy; a new version of the app makes a new copy
(`PcMacApp`). **None of this has run on a Mac yet.**

**Gatekeeper.** The first package was refused as "damaged" after its download (macOS 27.3) and opened only after
`xattr -dr com.apple.quarantine <app>`. Our own check finds the seal whole; why macOS does not is open.

`--for` is meant to grow: a phone needs the same three things (its number in the bundles, its shaders, its sound folder).

## How the parts work

- **Whole numbers in shader settings.** The game reads some settings as whole numbers. SPIRV-Cross declares all of them as `float4` and
  reinterprets the bits after the load; a small whole number's bits are a denormal there, which a GPU may read as 0.
  `MetalPrograms.Exact` loads them as what they are. The programs also carry the mark of `#pragma disable_fastmath` (0x80 in the header word) and use `min`, `max`, `clamp`
  without `fast::`. At its start the player draws one such shader and logs whether the number arrives (`[shader check]`).
- **Vectors of three.** Unity's Metal compiler gives a `float3` setting 16 bytes, its Vulkan compiler 12 (measured with a shader built for both). The
  Switch's layouts put a further setting into the last four, and Unity's write for the vector would clear it: `_BlendUVIndex` behind
  `_WindDirection` became 0, and the towns' ground took its blend mask by the wrong UV set. `MetalPrograms.RoomForVectors` moves such
  settings to the end of their buffer (`tools/tests/test_metal_programs.py`).
- **The television switched off.** A script sets its `_BlinkCycle` to 0 and the vertex program divides by it. Vulkan drivers end at black; on the M1
  the colour that is no number arrived in the picture as 2.8e38, a white box the bloom's net (`PcEffectFrame.Finite`) rightly takes for a number.
  `MetalPrograms.SwitchedOff` makes it black where the 0 is read, in the two shaders that have a blink time. There is no limit for bright colours anywhere.
  No other shader can meet this through one setting: each of the 53,485 settings of 1,125 programs was set to 0 in turn on the CPU, and besides
  this one only values that are never 0 (TextMeshPro's texture size, the screen's size) turn a result into no number.
- **Exact maths.** The mark in the header asks Unity for it, `#pragma METAL fp math_mode(safe)` in the text asks Apple's compiler itself. Whether the
  mark alone reached it is not known; `[shader check]` shows the television's colour.
- **MetalFX.** Off by default like every upscaler. As Native AA at 2880x1800 the M1 measured 25.7 fps at the start menu, against about 51 without.
- **Pictures for a report.** Command+P (or F9) saves the picture, camera, scene and materials to `screenshots`, beside `logs`.
- **Shaders.** The converter makes SPIR-V as for Vulkan; SPIRV-Cross turns it into Metal source text, which Unity compiles on the Mac.
  Unity keeps one program per stage with slots per stage (`MetalPrograms.cs` has the measured layout). The y flip of the Vulkan
  programs goes; the position is `invariant`, so depth and colour passes agree. Converted data carries `:metal:` and a digest of the
  Metal-only sources (`shader_convert.METAL`) in its identity; Linux and Windows do not go by those, so a change there makes only a Mac's file old.
- **Edit layer.** One for every desktop, so game-side code asks at run time (`PcSystem`), never with `#if UNITY_STANDALONE_*`.
- **App.** `Contents/Resources/Data` holds what `Lustre_Data` holds elsewhere.
- **Signature.** Ad hoc, no hardened runtime, so no entitlement is needed for run-time code. The first start needs System Settings >
  Privacy & Security > Open Anyway. Any change inside the app needs a new signature.
- **Icon.** `native/mac_app/Lustre.icns` (`tools/icon`) takes the place of the one Unity makes, just before the app is signed.
- **Sound.** Wwise 2019.2.5 has no Apple silicon library for macOS, only for iOS. See `native/ios_sound_on_mac`.
