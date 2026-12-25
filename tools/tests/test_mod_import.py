"""The mod importer outside Unity, by ImportChecks.cs: an import that does not finish leaves everybody else's files alone. The whole converter is
compiled, but for the reader of the generated code's types. Needs a .NET SDK; downloads nothing."""
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
DOTNET = shutil.which("dotnet")


@unittest.skipUnless(DOTNET, "Needs an already installed .NET SDK")
class ModImports(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        run = lambda *a: subprocess.run([DOTNET, *a], env=cls.env, capture_output=True, text=True)
        sdks = re.findall(r"^(\S+) \[(.+)\]\s*$", run("--list-sdks").stdout, re.MULTILINE)
        if not sdks:
            raise unittest.SkipTest("No installed .NET SDK")
        version, folder = sdks[-1]
        major = version.split(".")[0]
        packs = sorted((Path(folder).parent / "packs/Microsoft.NETCore.App.Ref").glob(major + ".*/ref/net*"))
        runtimes = re.findall(r"^Microsoft.NETCore.App (" + major + r"\.\S+) \[", run("--list-runtimes").stdout, re.MULTILINE)
        if not packs or not runtimes:
            raise unittest.SkipTest("No installed SDK reference pack or runtime")
        converter = ROOT / "Assets/Scripts/_Ours/Player/Converter"
        sources = [Path(__file__).with_name("ImportChecks.cs")] + [f for f in sorted(converter.glob("*.cs")) if f.name != "ScriptTrees.cs"]
        archives = Path(shutil.copy(ROOT / "Assets/Plugins/SharpCompress/SharpCompress.dll", cls.temp.name))
        cls.program = Path(cls.temp.name) / "ImportChecks.dll"
        response = Path(cls.temp.name) / "compile.rsp"
        response.write_text("\n".join(["-nologo", "-nostdlib+", "-target:exe", "-unsafe", "-langversion:latest", "-nowarn:CS0649,CS0169,CS0414", '-out:"%s"' % cls.program] +
                                      ['-r:"%s"' % p for p in [archives, *packs[-1].glob("*.dll")]] + ['"%s"' % p for p in sources]) + "\n")
        built = run(str(Path(folder) / version / "Roslyn/bincore/csc.dll"), "@" + str(response))
        if built.returncode:
            raise AssertionError(built.stdout[:3000])
        cls.program.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
            "framework": {"name": "Microsoft.NETCore.App", "version": runtimes[-1]}}}))

    def test_checks(self):
        with tempfile.TemporaryDirectory() as folder:
            result = subprocess.run([DOTNET, str(self.program), folder], env=self.env, capture_output=True, text=True)
        self.assertEqual((result.returncode, result.stdout.strip()), (0, "OK"), result.stderr[:3000])


if __name__ == "__main__":
    unittest.main()
