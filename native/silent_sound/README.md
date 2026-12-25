# A sound library that plays nothing

For test players on a system your Wwise has no library for. The game does not run without a sound library: it waits for its banks and for
sounds to end. This one reports banks as loaded and ends every sound after half a second, so nothing waits. Our own code.

    python3 -I native/silent_sound/build.py --api <Assets/Wwise/Deployment/API> --target macos|linux64 --out <folder>

The function names come from your own Wwise integration; the generated code and the library are not committed.
