"""Native option spelling compatibility, using only an installed C++ compiler and authored input."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
COMPILER = shutil.which(os.environ.get("CXX", "c++"))


@unittest.skipUnless(COMPILER, "Needs an already installed C++ compiler; nothing is downloaded")
class NativeEnvironmentTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        folder = Path(cls.temp.name)
        source = folder / "environment.cpp"
        source.write_text('#include "environment.h"\n#include <iostream>\n'
                          'int main(){const char* v=lustre::environment("LUSTRE_NATIVE_ENV_TEST","UDPR_NATIVE_ENV_TEST");'
                          'if(v)std::cout<<"VALUE:"<<v;else std::cout<<"UNSET";}\n')
        cls.executable = folder / ("environment.exe" if os.name == "nt" else "environment")
        result = subprocess.run([COMPILER, "-std=c++17", "-Wall", "-Wextra", "-Werror", "-I", str(ROOT / "native/lustre_fsr4"),
                                 str(source), "-o", str(cls.executable)], capture_output=True, text=True)
        if result.returncode:
            raise AssertionError("Native option fixture did not compile: " + result.stderr[:1800])

    def value(self, current=None, legacy=None):
        env = {key: value for key, value in os.environ.items() if key not in ("LUSTRE_NATIVE_ENV_TEST", "UDPR_NATIVE_ENV_TEST")}
        if current is not None:
            env["LUSTRE_NATIVE_ENV_TEST"] = current
        if legacy is not None:
            env["UDPR_NATIVE_ENV_TEST"] = legacy
        # the fixture prints getenv's bytes unchanged: on Windows those are in the ANSI code page ("mbcs"), elsewhere UTF-8
        return subprocess.run([str(self.executable)], env=env, capture_output=True, check=True).stdout.decode(
            "mbcs" if os.name == "nt" else "utf-8")

    def test_unset_legacy_only_and_current_precedence(self):
        self.assertEqual(self.value(), "UNSET")
        self.assertEqual(self.value(legacy="old launcher"), "VALUE:old launcher")
        self.assertEqual(self.value(current="new launcher"), "VALUE:new launcher")
        self.assertEqual(self.value(current="current", legacy="old"), "VALUE:current")

    def test_presence_and_raw_values_are_preserved(self):
        for value in ("", "0", "-120", "1.5,0.75", "folder with 'quotes' $() é"):
            with self.subTest(value=value):
                self.assertEqual(self.value(current=value, legacy="fallback"), "VALUE:" + value)
                self.assertEqual(self.value(legacy=value), "VALUE:" + value)


if __name__ == "__main__":
    unittest.main()
