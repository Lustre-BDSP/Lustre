"""The last steps of the converter's Metal programs (setup/runtime_shader_sources/convert/MetalPrograms.cs) through the real C# code; no Unity, no
Mac, no game inputs."""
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


@unittest.skipUnless(DOTNET, "Needs an already installed .NET SDK; nothing is downloaded")
class MetalProgramsTests(unittest.TestCase):
    def test_settings_behind_a_vector_of_three_and_invalid_colours(self):
        env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
        listed = lambda what: subprocess.run([DOTNET, what], env=env, capture_output=True, text=True, check=True).stdout
        sdks = re.findall(r"^(\S+) \[(.+)\]$", listed("--list-sdks"), re.MULTILINE)
        if not sdks:
            self.skipTest("No installed .NET SDK")
        version, folder = sdks[-1]
        major, sdk = version.split(".")[0], Path(folder) / version
        packs = sorted((sdk.parent.parent / "packs/Microsoft.NETCore.App.Ref").glob(major + ".*/ref/net*"))
        runtimes = re.findall(r"^Microsoft.NETCore.App (" + major + r"\.\S+) \[", listed("--list-runtimes"), re.MULTILINE)
        if not packs or not runtimes:
            self.skipTest("No installed SDK reference pack or runtime")
        shaders = ROOT / "setup/runtime_shader_sources"
        sources = [Path(__file__).with_name("MetalProgramsChecks.cs"), shaders / "convert/MetalPrograms.cs", shaders / "compiler/MetalTranslator.cs",
                   shaders / "codec/Unity7Parameters.cs"]
        with tempfile.TemporaryDirectory() as t:
            program = Path(t) / "MetalProgramsChecks.dll"
            response = Path(t) / "compile.rsp"
            response.write_text("\n".join(["-nologo", "-nostdlib+", "-target:exe", "-langversion:latest", '-out:"%s"' % program] +
                                          ['-r:"%s"' % p for p in packs[-1].glob("*.dll")] + ['"%s"' % p for p in sources]) + "\n")
            built = subprocess.run([DOTNET, str(sdk / "Roslyn/bincore/csc.dll"), "@" + str(response)], env=env, capture_output=True, text=True)
            self.assertEqual(built.returncode, 0, built.stdout[:2000])
            program.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {"framework": {"name": "Microsoft.NETCore.App", "version": runtimes[-1]}}}))
            ran = subprocess.run([DOTNET, str(program)], env=env, capture_output=True, text=True)
            self.assertEqual((ran.returncode, ran.stdout.strip()), (0, "ok"), ran.stderr[:1500])

    def test_every_vertex_program_written_here_flips_y_once(self):
        """The Metal text is the Vulkan one without its flip (MetalPrograms.Unflipped), which stops at a program that has none."""
        seen = 0
        for path in sorted((ROOT / "setup/runtime_shader_sources/convert").glob("*.cs")):
            for text in re.findall(r'@"((?:[^"]|"")*)"', path.read_text(encoding="utf-8-sig")):
                if re.search(r"gl_Position\s*=", text) and "void main" in text:
                    seen += 1
                    self.assertEqual(len(re.findall(r"gl_Position\.y\s*=\s*-\s*gl_Position\.y\s*;", text)), 1, path.name + ": " + text[:300])
        self.assertGreater(seen, 8)


if __name__ == "__main__":
    unittest.main()
