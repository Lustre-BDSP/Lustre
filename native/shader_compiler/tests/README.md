# Compiler adapter tests

`run_cpu.py` compiles `GlslCompiler.cs` and the test program `Program.cs`, then runs 39 checks against a built compiler
library:

```sh
python3 -I -B native/shader_compiler/tests/run_cpu.py \
  --plugin /path/to/liblustre_shader_compiler.so \
  --sdk-root /path/to/installed/dotnet \
  --work /path/to/new/compiler-check \
  --spirv-val /path/to/installed/spirv-val
```

`--plugin`, `--sdk-root` and `--work` are required; the work directory must be new and outside this folder and any Unity
`Assets` folder. The library must match the host architecture. With `--spirv-val` the vertex and fragment modules are
also validated for Vulkan 1.1.

The SDK root must contain a .NET 10 or later SDK, the net10 reference pack and the net10 shared runtime; the highest
installed stable versions are used. The sources are compiled directly with the SDK's C# compiler (no MSBuild project,
restore or package feed). The netstandard2.1 reference assemblies are taken from the SDK's
`packs/NETStandard.Library.Ref/2.1.0` or the local NuGet cache; `--netstandard-ref` names another directory.

The adapter defaults to `setup/runtime_shader_sources/compiler/GlslCompiler.cs` in this repository; `--adapter` selects
another file. `AssemblyInfo.cs` only gives the test compile of the adapter its netstandard2.1 target-framework attribute.

The checks cover vertex and fragment compilation, repeated and concurrent use, result ownership after the compiler is
disposed, UTF-8 diagnostics, stage/source/name limits, invalid input, refused `#include`, and the NaN rule of
`min`, `max` and `clamp`. The run writes the GLSL and
SPIR-V files to `emitted/`, the command logs, and `result.json` with the input, module and library hashes; a failed run
writes `failure.json` instead and the script exits 1.
