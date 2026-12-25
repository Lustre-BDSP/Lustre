# Small system headers for macOS on Apple silicon

Written for `toolchains/macos_arm64.cmake`, which builds Lustre's shader libraries for Macs on any system, without an Apple SDK, and for the Kraken
helper (`native/ooz/build.py --macos`). They hold only what those and libc++'s headers ask for: names, numbers and sizes of macOS' public C interface, nothing of Apple's text. The
type names (`__mbstate_t`, `__sFILE`, `_xlocale`, `_opaque_pthread_t`) are macOS' own, because C++ puts them into the names of functions.
`libSystem.tbd` and `libc++.tbd` tell the linker where the two libraries are on a Mac; `libcxx/__config_site` are libc++'s settings there
(threads by pthread, and only functions that the oldest macOS we support has).
