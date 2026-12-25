"""setup/lib/paths.py: build_target defaults to this machine's desktop player; a configured one wins."""
import json
import os
import subprocess
import sys
import tempfile
import unittest

LIB = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib")


def target(config):
    with tempfile.TemporaryDirectory() as d:
        path = os.path.join(d, "config.json")
        with open(path, "w", encoding="utf-8") as f:
            json.dump(config, f)
        env = dict(os.environ, BDSP_SETUP_CONFIG=path)
        out = subprocess.run([sys.executable, "-I", "-c", "import sys; sys.path.insert(0, %r); import paths; "
                              "print(paths.CFG['build_target'])" % LIB], env=env, capture_output=True, text=True, check=True)
        return out.stdout.strip()


class BuildTarget(unittest.TestCase):
    def test_default_is_this_machine(self):
        self.assertEqual(target({}), "linux64" if sys.platform.startswith("linux") else "win64")

    def test_configured_target_wins(self):
        self.assertEqual(target({"build_target": "win64"}), "win64")

    def test_default_is_not_saved(self):
        with tempfile.TemporaryDirectory() as d:
            path = os.path.join(d, "config.json")
            with open(path, "w", encoding="utf-8") as f:
                json.dump({"work": d}, f)
            env = dict(os.environ, BDSP_SETUP_CONFIG=path)
            setup = os.path.join(os.path.dirname(LIB), "setup.py")
            subprocess.run([sys.executable, "-I", setup, "--plan", "--from", "verify"], env=env, capture_output=True, check=True)
            with open(path, encoding="utf-8") as f:
                self.assertNotIn("build_target", json.load(f))


if __name__ == "__main__":
    unittest.main()
