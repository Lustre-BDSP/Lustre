# Sound for Apple silicon Macs from Wwise's iOS engine

Wwise 2019.2.5 ships its Mac library for Intel only, and Unity 7 players run on Apple silicon only. The same Wwise has the engine for
64-bit ARM iOS. An iPhone and an Apple silicon Mac run the same machine code; what differs is a few system services, which `shim.m`
supplies: the audio session, the device's version, and iOS's output unit, answered with the Mac's default output.

    python3 -I native/ios_sound_on_mac/build.py --sdk <Wwise2019.2.5.7349/SDK> --integration <Wwise/AkSoundEngine>
            --api <Assets/Wwise/Deployment/API> --out <folder>

`--integration` is the folder from your own `WwiseUnityIntegration_Mac_Src.zip`. It needs clang and lld, no Apple SDK: `include/` declares
the few system functions the integration's sources name. The result goes to `product.py --mac-sound <folder>`.

- `libLustreSound.dylib`: the engine, the integration and the shim. Linked for iOS, then our own result is marked as a macOS library.
- `libAkSoundEngine.dylib`: what the game opens. It passes every call on, or to `native/silent_sound` when the engine does not load, a
  function is missing or `no-sound.txt` lies in `~/Library/Application Support/Lustre`. A start that ends while sound starts makes the next one silent.

Nothing of Audiokinetic's is changed or committed, and neither library may be. Whether your licence covers using the iOS runtime this way is
for you to check. It plays the game's sound on an M1 with macOS 27.3 (2026-12-23).

The player's log shows what every step answered (`[sound] SetBasePath ...: 1 (ok)`) and what reaches the output: how often the system asked
for sound, in how many channels, the loudest sample so far, and how far left and right were apart at most (0: mono).
