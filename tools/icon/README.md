# tools/icon - Lustre's icon and logo

Drawn for this project; the project's MIT licence covers them. No part comes from a game.

- **Icon:** a drop of three materials - a diamond's facets, a pearl, a platinum cup. `icon.svg` is the free shape (Windows, Linux),
  `icon_square.svg` the full square (macOS and iOS cut the corners). `_32` and `_16` are drawn by hand for those sizes: keep them in
  step when the large drawing changes.
- **Logo:** `logo.svg`, a platinum L that holds the drop. `logo_wide_for_light.svg` and `logo_wide_for_dark.svg` have the name beside
  it; its letters are outlines of Adwaita Sans (Inter), SIL Open Font License 1.1, so no font is needed.

After a change:

```
python3 tools/icon/make_icon.py          # needs rsvg-convert (librsvg) and Pillow
native/windows_launcher/build.sh         # the icon is part of Lustre.exe
```

Commit what both write. `make_icon.py --extra <folder>` also makes every size, the square for iOS and the logo files.

| Where | File |
|---|---|
| Linux window and taskbar | `Assets/_Ours/Icon/`, set in `ProjectSettings/ProjectSettings.asset`: Unity writes the 128 pixel one to `Lustre_Data/Resources/UnityPlayer.png` |
| Windows program, window and taskbar | `native/windows_launcher/lustre.ico`, number 103 in `launcher.rc` |
| Android launcher | Generated mipmaps and adaptive icon layers in the Gradle project's launcher resources |
| README | `docs/images/` |

The Android finisher runs make_icon.py with --android-res and uses the setup environment's Pillow.
It uses the original transparent icon and full square tile. It writes legacy square and round mipmaps, adaptive layers and the
Android 13 themed icon declaration. This mode does not rewrite any desktop or iOS artwork and does not need librsvg.

The Linux package has no `.desktop` file: it is a folder that runs from anywhere, and a `.desktop` file needs full paths.
