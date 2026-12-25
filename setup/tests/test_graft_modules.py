"""The graft steps read every module through Graft/Modules.cs, whose resolver never looks at the machine (a Windows first start threw in
Patch.Relax when AsmResolver's default context resolved System.Core from the GAC). This test keeps any other way out of the Graft
code; run_graft_modules.py compiles and runs the resolver checks where Unity's .NET SDK and the generator's AsmResolver are installed."""
from pathlib import Path
import re
import unittest

GRAFT = Path(__file__).resolve().parents[2] / "Assets/Scripts/_Ours/Player/Graft"
DIRECT = re.compile(r"\b(?:Module|Assembly)Definition\.From(?:File|Bytes|Image|Stream|Reader)\s*\(")


class GraftModulesTest(unittest.TestCase):
    def test_graft_code_reads_modules_through_modules_load(self):
        direct = [f"{f.name}:{n}" for f in sorted(GRAFT.glob("*.cs")) if f.name != "Modules.cs"
                  for n, line in enumerate(f.read_text(encoding="utf-8").splitlines(), 1) if DIRECT.search(line)]
        self.assertEqual(direct, [], "load these with Modules.Load (AsmResolver's default context probes the machine's GAC)")

    def test_modules_load_gives_its_own_context(self):
        text = (GRAFT / "Modules.cs").read_text(encoding="utf-8")
        self.assertIn("new RuntimeContext(", text)
        self.assertIn("class LocalAssemblyResolver : AssemblyResolverBase", text)
        self.assertNotRegex(text, r"GacDirectory|DotNetFxAssemblyResolver|DotNetCoreAssemblyResolver|DotNetFxPathProvider", "the local resolver must not consult a machine install")


if __name__ == "__main__":
    unittest.main()
