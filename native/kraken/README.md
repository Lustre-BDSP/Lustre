# Lustre's Kraken decoder

Unpacks the compressed blocks in the archives of Scarlet/Violet, Legends: Arceus and Legends: Z-A, for the National Dex import. One source file, one C function, MIT
([LICENSE](LICENSE)); `Kraken` in `Assets/Scripts/_Ours/Player/Converter/TrinityArchive.cs` calls it in Lustre's own process on every system.

```c
int32_t lustre_kraken(const uint8_t *block, uint32_t length, uint8_t *to, uint32_t size);   // 0 done, 1 refused, 2 no memory
```

It keeps nothing between calls, any number of threads may call it, and it takes about 1 MB of memory per call. It never reads or writes outside the two
buffers: a damaged or made-up block is refused.

**Where it comes from.** It was written from a description of the format alone. The description was made by reading another decoder, and holds
no code or names of it. The code was written separately, with only the description and test data at hand and no other decoder looked at. Keep it so: whoever has read another decoder reports what is wrong, and does not change `lustre_kraken.cpp`.

## Building

```sh
python3 -I native/kraken/build.py --out <new folder> --ndk <.../PlaybackEngines/AndroidPlayer/NDK> [--mingw /opt/llvm-mingw]
```

| System | File in `Assets/Plugins` | Made with |
|---|---|---|
| Linux x86-64 | `Linux/x86_64/liblustre_kraken.so` | clang 23.1.7; asks for glibc 2.14 or later |
| Windows x86-64 | `Windows/x86_64/lustre_kraken.dll` | LLVM-MinGW 23 (UCRT), as Lustre's other Windows library |
| Mac, Apple silicon and Intel | `macOS/liblustre_kraken.dylib` | clang 23.1.7 and lld, without an Apple SDK; signed ad hoc |
| Android arm64, x86-64 | `Android/<abi>/liblustre_kraken.so` | NDK 27.2, Android 10 or later, pages of 16 KB |
| iPhone arm64 | `iOS/liblustre_kraken.a` | clang 23.1.7, iOS 15 or later; one object, linked into the app |

The same compiler gives the same bytes. The script stops when a file offers another function or needs more than the system's C library. After a change of the source copy
the new files and `kraken.json` (to `setup/data/`) over the old ones; `setup/tests/test_kraken.py` fails until both are done.

## Tests

`build.py --test` runs [test/cases.cpp](test/cases.cpp) and [test/fuzz.cpp](test/fuzz.cpp) under the address and undefined-behaviour checker, with clang++ and g++. Their data,
`test/made_*.test.xz`, holds **no bytes from any game**: a script made it from counted numbers, a seeded random generator and words like `ABCDEFGH`. Both programs also take
`real_*.test` files with blocks from games; those never go into the repository.

`tools/tests/KrakenChecks.cs` sends the same blocks through the C# call.
