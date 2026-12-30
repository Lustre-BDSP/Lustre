# The converter's native libraries for phones

On a computer the conversion uses two shared libraries. On a phone they are libraries in the app:

| Part | Android (`.so`) | iPhone (`.a`, linked into the app) | The computers' |
|---|---|---|---|
| GLSL to SPIR-V, [shader_compiler](../shader_compiler/README.md) | `liblustre_shader_compiler.so` | `liblustre_shader_compiler.a` | the same library |
| SPIR-V to Metal, [shader_msl](../shader_msl/README.md) | not needed | `liblustre_shader_msl.a` | the same library |

```sh
python3 -I native/phones/build.py --sources <folder> --out <new folder> \
  --android <NDK 27, e.g. .../PlaybackEngines/AndroidPlayer/NDK> --ios <libc++'s include/c++/v1, e.g. LLVM-MinGW's>
```

The script's own text says which source archives the folder has to hold. Each is checked against its pinned SHA-256 (SPIRV-Cross against git's
number of the whole commit), and nothing is downloaded. It needs CMake, Ninja, git and, for iPhones, clang with LLVM's tools; no Apple SDK.
It takes about four minutes. The same compiler gives the same bytes, in whatever folder it runs.

The committed builds are in each part's `prebuilt/`: NDK 27.2 (clang 18.0.3) for Android, clang 23.1.7 with the libc++ headers of LLVM-MinGW 23 for iPhones.
`setup/data/shader_converter.json` names their SHA-256, `setup/stages/shader_convert.py` installs them.

**One object file on iOS.** A static library's functions meet everything else in the app, and Unity's own library could hold another copy of glslang
or SPIRV-Cross. So the parts are joined before they are compiled, and only our own functions (`lc_*`, `lm_*`) keep names others can see.

## The Kraken decoder

Scarlet/Violet, Legends: Arceus and Legends: Z-A are compressed with Kraken. The library for that is made separately, for all systems at once: [native/kraken](../kraken/README.md).
