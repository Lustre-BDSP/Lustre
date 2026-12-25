#!/usr/bin/env python3
"""Compile the shader converter's GlslRewriter.cs with GlslNewlinesChecks.cs and check that the translator's GLSL rewrites the same
with Windows ("\\r\\n") and Linux ("\\n") line ends once it passes GlslRewriter.Lines. No Unity, translator or game inputs.

  python3 setup/tests/run_glsl_newlines.py --dotnet <Unity's DotNetSdk/dotnet> --work <new dir>
"""
import argparse
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--dotnet", type=Path, required=True)
    parser.add_argument("--work", type=Path, required=True)
    args = parser.parse_args()
    dotnet, work = args.dotnet.resolve(), args.work.resolve()
    if not dotnet.is_file():
        raise FileNotFoundError("Need an installed SDK: " + str(dotnet))
    if work.exists():
        raise RuntimeError("Refusing existing fixture output: " + str(work))
    version = lambda p: tuple(int(n) for n in p.name.split(".") if n.isdigit())
    sdk = max((dotnet.parent / "sdk").iterdir(), key=version)
    pack = max((dotnet.parent / "packs/Microsoft.NETCore.App.Ref").iterdir(), key=version)
    runtime = max((dotnet.parent / "shared/Microsoft.NETCore.App").iterdir(), key=version).name
    refs = list(next((pack / "ref").iterdir()).glob("*.dll"))
    work.mkdir(parents=True)
    runner = work / "GlslNewlinesChecks.dll"
    response = work / "GlslNewlinesChecks.rsp"
    lines = ["-nologo", "-nostdlib", "-langversion:latest", "-target:exe", "-define:UNITY_STANDALONE_WIN", '-out:"' + str(runner) + '"']
    lines += ['-r:"' + str(p) + '"' for p in refs]
    lines += ['"' + str(p) + '"' for p in (ROOT / "setup/runtime_shader_sources/convert/GlslRewriter.cs",
                                           Path(__file__).with_name("GlslNewlinesChecks.cs"))]
    response.write_text("\n".join(lines) + "\n")
    with (work / "compile.log").open("w") as log:
        subprocess.run([str(dotnet), str(sdk / "Roslyn/bincore/csc.dll"), "@" + str(response)], stdout=log, stderr=subprocess.STDOUT,
                       check=True)
    runner.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net" + runtime.split(".")[0] + ".0", "framework": {"name": "Microsoft.NETCore.App", "version": runtime}}}) + "\n")
    result = subprocess.run([str(dotnet), str(runner)], capture_output=True, text=True)
    print(result.stdout + result.stderr, end="")
    raise SystemExit(result.returncode)


if __name__ == "__main__":
    main()
