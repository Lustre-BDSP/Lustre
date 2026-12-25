# HybridCLR in Lustre

This is HybridCLR's Unity package (MIT, Code Philosophy, https://github.com/focus-creative-games/hybridclr_unity) as ported to
Unity 7 by mmm1h (https://github.com/mmm1h/hybridclr_unity, branch codex/unity7-support), with Lustre's changes on top:

- MethodBridge's value-type table is keyed by a hash of the type's full name, not the name (Generator.cs HashFullName; the
  runtime side is in the interpreter, InterpreterModule::GetValueTypeSignature), so a player carries no type names of the
  generated game assembly.
- CheckSettings fails a build that has HybridCLR on and a backend other than IL2CPP instead of switching the backend.
- Data~/unity7_runtime.json pins the project's Unity version (7000.0.0a23 since 2026-12-02) and the local, patched runtime sources.

Lustre uses it for the phones only (Android, iOS) and for a Linux IL2CPP test player; the desktops run CoreCLR with HybridCLR
off (docs/PLAYER_PACKAGING.md 1a).
