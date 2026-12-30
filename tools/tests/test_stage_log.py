"""The memory log of a conversion (PcStageLog, docs/PORTING_ANDROID.md): what each stage took, and what is left of a conversion that the system ended.
Needs a .NET SDK; downloads nothing."""
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

from test_updates import DOTNET, build


@unittest.skipUnless(DOTNET and sys.platform.startswith("linux"), "Needs Linux and an already installed .NET SDK")
class StageLogTests(unittest.TestCase):
    def test_stage_log(self):
        with tempfile.TemporaryDirectory() as temp:
            def program(on):
                with mock.patch.dict(os.environ, {"LUSTRE_STAGE_LOG": on}):
                    return build(self, temp, "StageLogChecks.cs", ["Player/PcPlatform/" + n for n in ("PcStageLog", "PcMemory", "PcEnvironment")])

            def ok(run, folder, *what):
                folder.mkdir(exist_ok=True)
                result = run(str(folder), *what)
                self.assertEqual((result.returncode, result.stdout), (0, "ok"), result.stderr[:2500])
            ok(program("0"), Path(temp) / "off", "off")
            run = program("1")
            ok(run, Path(temp) / "whole", "whole")
            ok(run, Path(temp) / "failed", "failed")
            for away in ((), ("away",)):
                folder = Path(temp) / "killed"
                folder.mkdir(exist_ok=True)
                self.assertEqual(run(str(folder), "killed", *away).returncode, -9)
                ok(run, folder, "after", *away)
                ok(run, folder, "clean")


if __name__ == "__main__":
    unittest.main()
