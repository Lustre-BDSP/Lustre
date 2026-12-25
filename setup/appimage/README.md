# Lustre's AppImage

`python3 setup/stages/appimage.py <Lustre-linux64-....tar.gz>` makes `Lustre-linux64-....AppImage` beside a finished Linux package, from
exactly that package. It needs `mksquashfs` (squashfs-tools).

- `AppRun` starts it: it puts the program into a folder `Lustre` beside the AppImage, because Lustre has to write into its own folder.
- `runtime-x86_64` is the AppImage project's own start program, unchanged: <https://github.com/AppImage/type2-runtime>, commit fedfad5
  (MIT; it contains squashfuse, BSD-2-Clause, and libfuse, LGPL-2.1, whose sources that repository names). `appimage.py` checks its SHA-256.
