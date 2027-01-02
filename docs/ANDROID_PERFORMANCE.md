# Android frame rate and texture conversion

## Regenerate your Android game files

If you exported Android files before this change, use the matching version of Lustre on your computer to make them again. In **Options → Prepare
for a phone**, choose **Android** and point **Files go to** at an empty folder. Import both the newly made base and update `.lustre` files
through [Take files from a computer](PHONES.md#2-android). Regenerate any texture mods you already exported from their original mod files as
well. If you converted on Android, convert again from your own game and mod files with the updated player. Your saves are separate from these
files.

Older exports already contain the old ETC2 texture data. Updating the app alone cannot repair those textures. The converter invalidates its
texture cache when it next encodes a texture.

## Frame rate and fast-forward

On Android, the existing **Display** page offers **30, 60, 90, 120 FPS** and **Unlimited**. **Controls** offers **Off (1x), 2x, 3x** and **4x**
for fast-forward. Android keeps every option visible and shows the active display refresh rate and the effective frame-rate limit from Unity's
pacing. The effective limit is an estimate based on the display mode. Actual rendering FPS can be lower.

Normal play keeps the game's 30 Hz logic timing. Fast-forward still uses measured frame time to limit the multiplier to what the player can
sustain. A 4x selection can run at about 2x when the player renders at 60 FPS. **Off** disables fast-forward. **Unlimited** removes the selected
FPS cap while Unity and Android still pace presentation against the active display. The desktop and iOS option lists keep their existing
behavior.

Lustre requests a window preference only. A fixed cap prefers the lowest same-resolution display mode that can present it at an even cadence.
**Unlimited** prefers the highest same-resolution mode. On Android 10–13 Lustre requests the mode ID. On Android 14 and later it requests the
refresh rate. Android can keep a different mode under its display, power or thermal policy. Lustre restores the original window preference when
paused, when no compatible mode is available, during battery saver or under severe thermal pressure. See [the Android window
API](https://developer.android.com/reference/android/view/WindowManager.LayoutParams#preferredRefreshRate), [Unity mobile frame
pacing](https://docs.unity.com/en-us/engine/7000.0/script-reference/unityengine/application/targetframerate), [the Android
activity](../native/android_app/java/org/lustre/app/LustreActivity.java), [mode
selection](../native/android_app/java/org/lustre/app/LustreRefreshMode.java) and [the frame
clock](../Assets/Scripts/_Ours/Player/PcPlatform/PcFrameClock.cs).

## Texture fix

When converting BC3 (DXT5), including Crunch-wrapped DXT5, or BC7 to ETC2 for a device without BC texture support, the converter now preserves
RGB information in zero-alpha texels. Some shaders read those channels independently as material data. Losing them made surfaces that used the
textures look unusually dark. The change applies to all mip levels and to game and mod textures that use this conversion path. BC1 (DXT1) still
pads its transparent index with neighboring color for filtering. Native ASTC and desktop BC textures keep their existing path. See [the texture
converter](../Assets/Scripts/_Ours/Player/Converter/Textures.cs) and [the texture regression checks](../tools/tests/ImportChecks.cs).

## Validation

- The complete `tools/check.py` maintenance and setup groups passed in clean Windows and Ubuntu 24.04 source checkouts. Each run discovered 154
  maintenance tests and 525 setup tests. The new texture and Java mode-selection regression checks also passed individually.
- Built the Windows and signed ARM64 Android players on Windows with Unity 7000.0.0b2. The Brilliant Diamond 1.3.0 profile matched all 45
  generated assemblies. A fresh Android export imported both required files through Android's file picker.
- A fresh Windows conversion reached gameplay. The shared desktop menu saved 30 FPS and the desktop-only 6x fast-forward setting. A second
  process reloaded the settings and an isolated save. Both runs initialized stereo Wwise output.
- On an Android 13 AYN Thor, the texture comparison at the same Vulkan settings and 1696 × 954 render resolution corrected the bedroom walls,
  stair rug, mailbox and nearby tree patches. The 60 FPS tests also covered field movement, a battle at 2x, saving and reloading an isolated
  save, and stereo Wwise initialization.
- Bedroom benchmarks recorded 60.0 FPS with 16.7 ms p99 frame time at 1x and 2x. When the system allowed 120 Hz, the separate high-refresh FPS
  tests measured 118.9 FPS with 9.1 ms p99 over 45–65 second samples. A 4x request reached 3.97x at the 120 FPS setting and 3.96x with
  Unlimited. These runs used the original graphics quality.
- The final menu build let the tester select every FPS and speed option. On the Thor's existing 60 Hz system setting, Android kept the display at
  60 Hz despite the app requesting 120 Hz. The menu reported an effective limit of 60 FPS. The app released the request on pause and reapplied
  it on resume. A saved 4x reached about 2x at the measured 60 FPS, and toggling it off returned to 1x. The menu test made no changes to system
  display settings.
- A native 90 Hz display, the Android 14+ request path, battery saver and thermal transitions, and longer sustained play remain untested on
  hardware. Graphics comparisons covered the reported scenes. Linux desktop, macOS and iOS gameplay were outside this validation.
