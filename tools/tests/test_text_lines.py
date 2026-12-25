"""The options window's help texts: where a text is broken into the box's two lines (PcTextLines), without the game's font - the test step
`setui texts` measures the real texts in the player. Needs a .NET SDK; downloads nothing."""
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
DOTNET = shutil.which("dotnet")


@unittest.skipUnless(DOTNET and sys.platform.startswith("linux"), "Needs Linux and an already installed .NET SDK")
class TextLineTests(unittest.TestCase):
    def test_two_lines(self):
        env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
        run = lambda *a: subprocess.run([DOTNET, *a], env=env, capture_output=True, text=True)
        sdks = re.findall(r"^(\S+) \[(.+)\]$", run("--list-sdks").stdout, re.MULTILINE)
        if not sdks:
            self.skipTest("No installed .NET SDK")
        version, folder = sdks[-1]
        major = version.split(".")[0]
        packs = sorted((Path(folder).parent / "packs/Microsoft.NETCore.App.Ref").glob(major + ".*/ref/net*"))
        runtimes = re.findall(r"^Microsoft.NETCore.App (" + major + r"\.\S+) \[", run("--list-runtimes").stdout, re.MULTILINE)
        if not packs or not runtimes:
            self.skipTest("No installed SDK reference pack or runtime")
        player = ROOT / "Assets/Scripts/_Ours/Player/PcPlatform"
        sources = [Path(__file__).with_name("TextLineChecks.cs")] + [player / (n + ".cs") for n in ("PcTextLines",)]
        with tempfile.TemporaryDirectory() as temp:
            program = Path(temp) / "TextLineChecks.dll"
            response = Path(temp) / "compile.rsp"
            response.write_text("\n".join(["-nologo", "-nostdlib+", "-target:exe", "-define:UNITY_STANDALONE_LINUX", '-out:"%s"' % program] +
                                          ['-r:"%s"' % p for p in packs[-1].glob("*.dll")] + ['"%s"' % p for p in sources]) + "\n")
            built = run(str(Path(folder) / version / "Roslyn/bincore/csc.dll"), "@" + str(response))
            self.assertEqual(built.returncode, 0, built.stdout[:2000])
            program.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
                "framework": {"name": "Microsoft.NETCore.App", "version": runtimes[-1]}}}))
            result = run(str(program))
        self.assertEqual((result.returncode, result.stdout), (0, "ok"), result.stderr[:2500])


if __name__ == "__main__":
    unittest.main()
