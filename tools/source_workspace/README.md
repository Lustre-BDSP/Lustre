# Generated-source workspace

This desktop developer command exports the developer's generated game DLL into a local C# view and records method tokens and
body fingerprints. It uses an already installed `ICSharpCode.Decompiler.dll` and the local SDK's Roslyn. Nothing is downloaded
and neither dependency is added to the player. Source and manifests stay under the checkout's ignored `SetupWork/` folder.

```sh
Lustre.x86_64 -batchmode -nographics --source-workspace --project /checkout/Lustre \
  --refpack /local/dotnet/packs/Microsoft.NETCore.App.Ref/10.0.11/ref/net10.0 \
  --work /checkout/Lustre/SetupWork/source-tool --source-dll /private/data/code/Assembly-CSharp.dll \
  --out /checkout/Lustre/SetupWork/generated-source --reference-dir /player/Lustre_Data/Managed \
  --decompiler /installed/ICSharpCode.Decompiler.dll
```

Export refuses an existing workspace, preserving edits. The decompiler defaults to the already cached 9.1.0.7988 package when
available. No restore/install command runs. Add `--source-action status` with the same arguments to inspect edits. Status writes
`.lustre-source-changes.json`; exit 0 means only supported body edits (or none), 2 means unsupported structural edits, and 1 means
the command failed. The input DLL must still match the workspace's original hash.

`// lustre-method:<token>` comments identify represented method bodies. Keep these comments. Body edits are tracked separately
from fields, signatures, namespaces and added/removed files; unsupported changes are reported. Comments and whitespace alone do
not count as body edits. Decompiler transformations can hide compiler-generated helpers, and some source may not round-trip to
C#. The manifest reports marked methods and input bodies; it is not a claim that every method was exported or compiles.

Add `--source-action build --build-out /checkout/Lustre/SetupWork/source-build-1` to compile edited bodies and graft them into a
new private copy of the input DLL. The compiler uses only changed files with unedited bodies replaced by temporary stubs; those
stubs are never installed. A publicized temporary reference permits calls to internal game members. The graft mapper checks
each original method token and signature, then replaces only its body. The input DLL, source edits and existing outputs remain
unchanged. `source-build.json` records input/output/source hashes and selected tokens. Pass assembly dependencies with repeated
`--reference-dir` arguments. Compilation errors refuse the build; no DLL is published on failure.

This first build path supports ordinary methods, constructors, accessors, generic methods, operators and nested types when their declarations
round-trip. Selected constructors retain the type's unchanged field/property initializers. It refuses destructor edits and bodies that need new lambdas, iterators, async state machines, local
functions, compiler delegate caches or static data helpers. Those need helper-aware support. Unchanged files are never compiled, but a changed
type with unrepresentable declarations can still fail compilation. Editor plugin installation and script GUID retargeting remain
separate work. Generated game source or derived patch bodies must stay private. Shipping edits
still follow the reviewed hook/clean-room protocol; this command does not make generated bodies owned project code.

Authored SDK-only checks:

```sh
python -I setup/tests/run_source_workspace.py --dotnet /installed/SDK/dotnet \
  --decompiler /installed/ICSharpCode.Decompiler.dll --work /new/private/test-output
```

These exercise actual export/tracking code with authored constructors, overloads, generics, properties, iterators, nested types
and structs. They check exact method identity, structural refusals, input-version checks and preservation of existing edits.
Actual one-executable command validation is separate.

Selected-body compiler and actual graft-mapper checks:

```sh
python -I setup/tests/run_source_compile.py --dotnet /installed/SDK/dotnet \
  --decompiler /installed/ICSharpCode.Decompiler.dll --player /current/Lustre.Player.dll \
  --managed /player/Data/Managed --work /new/private/compiler-test-output
```

These execute the resulting authored DLL in separate load contexts, compare unedited IL and declarations, and check that no
private skeleton DLL or marker attribute is installed. They do not establish a full game's source round-trip or Windows runtime.
