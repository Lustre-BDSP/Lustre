# Shader translator (Lustre.ShaderXlate.dll)

`Lustre.ShaderXlate.dll` is the shader translator the player's shader converter uses to turn the game's Switch (NVN)
shaders into GLSL. It is the shader subset of Ryujinx Canary-1.4.4, pinned in `vendor/ryujinx`, plus Lustre's own changes,
built for netstandard2.1. [setup/stages/shader_convert.py](../../setup/stages/shader_convert.py) installs it into the Unity
project; see [docs/cleanroom/SHADER_CONVERTER.md](../../docs/cleanroom/SHADER_CONVERTER.md) for the whole pipeline and
[THIRD_PARTY.md](THIRD_PARTY.md) for the licences.

## Layout

- `vendor/ryujinx`: the unmodified upstream files (shader translator, SPIR-V generator, three Common helpers, three GLSL
  helper resources) and `SOURCE.json`, which pins the upstream commit and archive and every file's SHA-256, size and git
  blob id. Never edit these files.
- `patches/netstandard21.json`: Lustre's edits to upstream files, each bound to the file's hash before and after and to
  the exact line text it replaces:
  - two GLSL `AsSpan` -> `Substring` edits for netstandard2.1;
  - `TransformContext` as a class instead of a ref struct with a ref field, and static-abstract transform dispatch
    replaced by delegates, both for netstandard2.1;
  - the constant-buffer literal folding hooks (`IGpuAccessor.TryReadKnownConstantBuffer` and the fold pass);
  - `AstOptimizer`: keeps the addressable copies of Call arguments, and snapshots expressions that read mutable memory,
    arguments, multiply-defined locals or texture samples before later effects;
  - `TranslatorContext`: summarizes raw NVN callees before their callers, so nested register results reach the caller;
  - `InstGen`: groups the zero-minus Negate expression and its operand.
- `owned/`: Lustre's own source files: `Shims.cs` (netstandard2.1 API shims), `CbufConstantReplace.cs` (constant-buffer
  literal folding pass) and `RawCallSummaries.cs` (register effects of raw callees).
- `ShaderXlate.csproj`, `NuGet.Config`, `dependencies.json`: the build template, a NuGet config with all feeds cleared,
  and the pin of the one package dependency (System.Runtime.CompilerServices.Unsafe 6.0.0).

## Building

Needs a .NET 10 SDK (the upstream code uses preview C# syntax; the output targets netstandard2.1) and
System.Runtime.CompilerServices.Unsafe 6.0.0 already in the NuGet package cache. The feeds are cleared, so nothing is
downloaded; `prepare.py` checks the cached package against `dependencies.json`.

```sh
python3 -I -B prepare.py --verify
python3 -I -B prepare.py --work /path/to/new/work-dir --dotnet /usr/bin/dotnet
```

`--verify` only checks the vendor files and patches. With `--work`, `prepare.py` checks them, writes the patched sources,
`Shims.cs`, the build template and the notices to the new directory (it must not exist yet and must be outside this
folder and any Unity `Assets` folder) and records every input hash in `source-inputs.json`. With `--dotnet` it then runs
`dotnet build -c Release` there, checks the inputs again and writes `build.json` with the DLL's SHA-256. The result is
`bin/Release/netstandard2.1/Lustre.ShaderXlate.dll`. `--package-cache` selects another NuGet cache.

`prepare.py` refuses missing, changed, extra or symlinked vendor files, a patch whose text or hashes do not match, and
an owned file that would overwrite an upstream one. The `.csproj` refuses to build without `source-inputs.json`, so it only
builds from a prepared directory.

The build is deterministic and maps the project directory to `/_` (`<PathMap>`), so the DLL is byte-identical whichever
work directory it is built in and contains no build-machine paths. Only install a DLL built this way: `setup/stages/shader_convert.py` refuses a
translator or compiler library that contains a home or removable-media path or this machine's login, and
`tools/tests/test_binary_build_paths.py` (run by `tools/check.py`) fails on such a path in any committed binary.

## Tests

The unit tests need no SDK, game files or network:

```sh
python3 -I -B -m unittest discover -s tests -p 'test_*.py'
```

Three manual checks run a .NET 10 host against real builds. Each needs a new work directory outside this folder, takes
`--package-cache` like `prepare.py`, and prints PASS or FAIL:

```sh
# AST snapshot guard and raw-call register summaries; builds the library itself and checks no test classes ship.
python3 -I -B tests/run_compiler_regressions.py --dotnet /usr/bin/dotnet --work /path/to/new/dir

# Call-argument fix in AstOptimizer; add --resources-only to compare the embedded GLSL helpers with the vendor files.
python3 -I -B tests/run_semantic.py --library /path/to/Lustre.ShaderXlate.dll --dotnet /usr/bin/dotnet --work /path/to/new/dir

# Negate grouping: 15 generated GLSL expressions.
python3 -I -B tests/run_glsl_grouping.py --library /path/to/Lustre.ShaderXlate.dll --dotnet /usr/bin/dotnet --work /path/to/new/dir
```

`run_compiler_regressions.py --package <older shader_xlate> --mode baseline`, `run_semantic.py --expect-baseline-bug` and
`run_glsl_grouping.py --baseline-library <older dll>` run the same checks against a version without the fix and expect
the original bugs. The test classes and hosts under `tests/` are never compiled into the shipped DLL.
