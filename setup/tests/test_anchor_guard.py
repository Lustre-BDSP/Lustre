"""Graft's anchor guard (Assets/Scripts/_Ours/Player/Graft/AnchorGuard.cs): a before_call / before_call_skip anchor that is a later
operand of && / || / ?: in its statement is refused, unless its descriptor ends the anchor with `~in_condition` (hooks 0357, 0331,
0231, 0230 and 0242 ran only when the earlier operand held). The real descriptors are checked against the generated game code by
the edit layer build itself (graft refuses such a row, and --build-editlayer fails on any refusal); here the guard runs on small
compiled shapes, with an installed .NET SDK and local AsmResolver DLLs (nothing is downloaded)."""
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
GRAFT = ROOT / "Assets/Scripts/_Ours/Player/Graft"
HERE = Path(__file__).resolve().parent
DOTNET = shutil.which("dotnet")
ASMRESOLVER = ("AsmResolver.dll", "AsmResolver.DotNet.dll", "AsmResolver.PE.dll", "AsmResolver.PE.File.dll")


def version(text):
    return tuple(int(n) for n in re.findall(r"\d+", text))


def asmresolver_folder(runtime_major):
    """The AsmResolver DLLs graft builds with: LUSTRE_ASMRESOLVER, the set-up project's Plugins/Cpp2IL, else the local NuGet cache."""
    candidates = [os.environ.get("LUSTRE_ASMRESOLVER"), ROOT / "Assets/Plugins/Cpp2IL"]
    nuget = Path(os.environ.get("NUGET_PACKAGES") or Path.home() / ".nuget/packages")
    for release in sorted((nuget / "asmresolver.dotnet").glob("6.*"), key=lambda p: version(p.name), reverse=True):
        frameworks = sorted((release / "lib").glob("net[0-9]*.0"), key=lambda p: version(p.name), reverse=True)
        for framework in frameworks:
            if version(framework.name)[0] > runtime_major:
                continue
            folder = Path(tempfile.mkdtemp(prefix="asmresolver-"))
            for name in ASMRESOLVER:
                package = nuget / name[:-4].lower() / release.name / "lib" / framework.name / name
                if not package.is_file():
                    break
                shutil.copy(package, folder / name)
            else:
                candidates.append(folder)
            break
    for folder in candidates:
        if folder and all((Path(folder) / n).is_file() for n in ASMRESOLVER):
            return Path(folder)
    return None


class AnchorGuardWiringTest(unittest.TestCase):
    def test_atcall_guards_before_and_before_skip(self):
        text = (GRAFT / "Patch.cs").read_text(encoding="utf-8")
        start = text.index("static void AtCall(")
        body = text[start:text.index("\n    }\n", start)]
        self.assertIn("AnchorGuard.ShortCircuit(", body)
        self.assertIn("anchor.EndsWith(AnchorGuard.Marker)", body)
        self.assertRegex(body, r"if \(Guard\(start, call\) is \{ \} \w+\) throw", "before_call_skip must be guarded")
        self.assertRegex(body, r'if \(how == "before" && Guard\(at0, call\) is \{ \} \w+\) throw', "before_call must be guarded")

    def test_marker_only_on_before_rows(self):
        bad = []
        for folder in ("tools/editlayer/ported/hooks/descriptors", "tools/editlayer/manual/descriptors"):
            for path in sorted((ROOT / folder).glob("*.tsv")):
                for n, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
                    cols = line.split("\t")
                    if not line.startswith("#") and len(cols) > 2 and "~in_condition" in cols[2] and (
                            cols[0] not in ("before_call", "before_call_skip") or not cols[2].endswith("~in_condition")):
                        bad.append(f"{path.name}:{n}")
        self.assertEqual(bad, [], "~in_condition ends a before_call / before_call_skip anchor, nothing else")


@unittest.skipUnless(DOTNET, "Needs an already installed .NET SDK; nothing is downloaded")
class AnchorGuardShapesTest(unittest.TestCase):
    def test_guard_on_compiled_shapes(self):
        env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
        sdks = re.findall(r"^(\S+) \[(.+)\]$", subprocess.run([DOTNET, "--list-sdks"], env=env, capture_output=True, text=True,
                                                               check=True).stdout, re.MULTILINE)
        if not sdks:
            self.skipTest("No installed .NET SDK")
        sdk_version, sdk_dir = max(sdks, key=lambda s: version(s[0]))
        sdk = Path(sdk_dir) / sdk_version
        major = sdk_version.split(".")[0]
        packs = sorted((sdk.parent.parent / "packs/Microsoft.NETCore.App.Ref").glob(major + ".*/ref/net*"))
        runtimes = re.findall(r"^Microsoft.NETCore.App (" + major + r"\.\S+) \[", subprocess.run(
            [DOTNET, "--list-runtimes"], env=env, capture_output=True, text=True, check=True).stdout, re.MULTILINE)
        if not packs or not runtimes:
            self.skipTest("No reference pack / runtime for the installed SDK")
        libraries = asmresolver_folder(int(major))
        if libraries is None:
            self.skipTest("No local AsmResolver 6 (set-up project Plugins/Cpp2IL, LUSTRE_ASMRESOLVER or the NuGet cache)")
        with tempfile.TemporaryDirectory() as temp:
            work = Path(temp)
            refs = [str(p) for p in packs[-1].glob("*.dll")]

            def compile_(output, sources, extra=(), options=()):
                rsp = work / (output.stem + ".rsp")
                rsp.write_text("\n".join(["-nologo", "-nostdlib+", "-langversion:latest", "-nullable:disable", *options,
                                          '-out:"' + str(output) + '"'] + ['-r:"' + r + '"' for r in refs + list(extra)]
                                         + ['"' + str(s) + '"' for s in sources]) + "\n")
                result = subprocess.run([DOTNET, str(sdk / "Roslyn/bincore/csc.dll"), "@" + str(rsp)], env=env, capture_output=True,
                                        text=True)
                self.assertEqual(result.returncode, 0, output.name + " did not compile: " + result.stdout[-3000:] + result.stderr[-1000:])

            shapes = HERE / "AnchorGuardShapes.cs"
            compile_(work / "AnchorGuardShapes.dll", [shapes], options=["-target:library", "-optimize+"])
            compile_(work / "AnchorGuardShapesDebug.dll", [shapes], options=["-target:library", "-optimize-", "-debug:portable"])
            dlls = [libraries / n for n in ASMRESOLVER]
            checker = work / "AnchorGuardChecks.dll"
            compile_(checker, [HERE / "AnchorGuardChecks.cs", GRAFT / "AnchorGuard.cs"], [str(d) for d in dlls],
                     options=["-target:exe", "-nowarn:CS8632"])
            for d in dlls:
                shutil.copy(d, work / d.name)
            checker.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
                "tfm": "net" + major + ".0", "framework": {"name": "Microsoft.NETCore.App", "version": runtimes[-1]}}}) + "\n")
            result = subprocess.run([DOTNET, str(checker), str(work / "AnchorGuardShapes.dll"), str(work / "AnchorGuardShapesDebug.dll")],
                                    env=env, capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn("anchor guard checks: all passed", result.stdout)
            self.assertEqual(result.stdout.count("PASS "), 26, result.stdout)


if __name__ == "__main__":
    unittest.main()
