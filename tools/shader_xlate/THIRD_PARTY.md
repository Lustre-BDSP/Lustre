# Shader translator source notices

The selected source under `vendor/ryujinx` is from Ryubing/Ryujinx, tag `Canary-1.4.4`, git commit
`6639e2de53d2fbd4666ce26fb086723a34d2f702`. The local, already cached source archive is pinned by SHA-256
`1b2183309e26ae42e450077059ab8a978138b0d607fb0dd7d34510bc06c4e058` and its git-archive PAX commit comment.
The recorded origin is `https://git.ryujinx.app/projects/Ryubing`; the archive route is recorded in `vendor/ryujinx/SOURCE.json`.

Ryujinx is Copyright (c) Ryujinx Team and Contributors, under MIT. Its original notice is preserved verbatim in
`vendor/ryujinx/LICENSE.txt`. Spv.Generator also carries its original MIT notice in
`vendor/ryujinx/src/Spv.Generator/LICENSE`. Only shader translator, SPIR-V generator, three Common helper sources and three
GLSL helper resources are included. No game program, generated shader, emulator executable or UI frontend is included.

`patches/netstandard21.json` records exact, hash-bound Lustre edits separately from the unmodified upstream files:
constant-buffer literal folding hooks; static-abstract transform dispatch replaced by delegates; the ref-struct/ref-field
compatibility change; two GLSL string-span compatibility edits; and the owned Call argument propagation guard.
The guard prevents removal of the private addressable input copies created for SPIR-V function calls, preserving caller
isolation from writable function parameter pointers. `owned/CbufConstantReplace.cs` is the owned literal
folding pass. `owned/Shims.cs` contains the owned netstandard2.1 API compatibility shims.
The Lock shim locally documents/suppresses CS9216 because its EnterScope and older lock lowering deliberately share the
same Monitor object. This changes no locking code.

The package references the already installed `System.Runtime.CompilerServices.Unsafe` 6.0.0 NuGet package, MIT,
Copyright (c) .NET Foundation and Contributors. Its repository metadata points to dotnet/runtime commit
`4822e3c3aa77eb82b2fb33c9321f923cf11ddde6`. `dependencies.json` pins the cached package and reference assembly bytes.
The preparation/build tool clears package feeds and refuses a missing/different dependency; it never downloads one.
A runtime distribution must include that package's MIT and third-party notices with any copied dependency binary.

No code from the LumiOS-Platinum source tree (a differently patched Ryujinx) is included; its game-specific
translator/runtime code is not part of this package.

The ninth owned compatibility edit groups `InstGen.Negate`'s existing zero-minus expression and its operand. It preserves the upstream workaround and raw vendor source, while fixing operator-precedence leakage from Special AST nodes. `tests/glsl_grouping` contains wholly authored FP32/FP64/S32 generator assertions, not upstream or game shaders.
