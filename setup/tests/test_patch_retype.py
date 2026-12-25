"""Graft's retype descriptor (Assets/Scripts/_Ours/Player/Graft/PatchRetype.cs, 2026-12-19): inside one generated method the old type's
newobj / isinst / castclass / locals become the new type's (Camera.CameraCallback -> Action<Camera> in GameManager.Initialize,
tools/editlayer/api_retarget/api_retarget.tsv), refused unless contained. Run on small compiled shapes (RetypeShapes.cs, optimized
and debug) with an installed .NET SDK and local AsmResolver DLLs (nothing is downloaded): what is refused, that a refused method is
left unchanged, that stores into retyped locals take the new type, and the written assembly run: += / -= and the call as before."""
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



class RetypeWiringTest(unittest.TestCase):
    def test_patch_applies_retype_rows_on_their_own(self):
        text = (GRAFT / "Patch.cs").read_text(encoding="utf-8")
        self.assertIn('"layout" or "retype")).GroupBy(d => d.Target)', text, "retype rows must stay out of the hook groups")
        self.assertIn("PatchRetype.Apply(rm, d.Anchor, PatchFieldType.Parse(target, d.Hook))", text)

    def test_used_only_for_the_camera_callback(self):
        rows = [line.split("\t") for folder in ("tools/editlayer/api_retarget", "tools/editlayer/manual/descriptors",
                                                 "tools/editlayer/ported/hooks/descriptors")
                for path in sorted((ROOT / folder).glob("*.tsv")) for line in path.read_text(encoding="utf-8").splitlines()
                if line.startswith("retype\t")]
        self.assertEqual(rows, [["retype", "GameManager::Initialize()", "UnityEngine.Camera/CameraCallback", "System.Action<UnityEngine.Camera>"]])


@unittest.skipUnless(DOTNET, "Needs an already installed .NET SDK; nothing is downloaded")
class RetypeShapesTest(unittest.TestCase):
    def test_retype_on_compiled_shapes(self):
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

            shapes = HERE / "RetypeShapes.cs"
            (work / "opt").mkdir()
            (work / "dbg").mkdir()
            compile_(work / "opt/RetypeShapes.dll", [shapes], options=["-target:library", "-optimize+"])
            compile_(work / "dbg/RetypeShapes.dll", [shapes], options=["-target:library", "-optimize-", "-debug:portable"])
            dlls = [libraries / n for n in ASMRESOLVER]
            checker = work / "PatchRetypeChecks.dll"
            compile_(checker, [HERE / "PatchRetypeChecks.cs", GRAFT / "Modules.cs", GRAFT / "PatchFieldType.cs", GRAFT / "PatchRetype.cs"],
                     [str(d) for d in dlls], options=["-target:exe", "-nowarn:CS8632"])
            for d in dlls:
                shutil.copy(d, work / d.name)
            checker.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
                "tfm": "net" + major + ".0", "framework": {"name": "Microsoft.NETCore.App", "version": runtimes[-1]}}}) + "\n")
            result = subprocess.run([DOTNET, str(checker), str(work / "opt/RetypeShapes.dll"), str(work / "dbg/RetypeShapes.dll"),
                                     str(packs[-1])], env=env, capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn("retype checks: all passed", result.stdout)
            self.assertEqual(result.stdout.count("PASS "), 2 * 16, result.stdout)


if __name__ == "__main__":
    unittest.main()
