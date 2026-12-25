"""unity.run's licence retry: another editor only after the first one's stop was confirmed."""
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

LIB = Path(__file__).resolve().parents[1] / "lib"
sys.path.insert(0, str(LIB))
import unity  # noqa: E402


class LicenceRetryTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.log = os.path.join(self.temp.name, "unity_X.log")

    def runs(self, results):
        calls = []

        def once(*args, **kwargs):
            calls.append(1)
            ok, stopped = results[len(calls) - 1]
            Path(self.log).write_text(unity.NO_LICENCE + "\n")
            return ok, unity.NO_LICENCE, self.log, stopped
        with mock.patch.object(unity, "_run_once", side_effect=once), mock.patch.object(unity.time, "sleep"):
            ok = unity.run("X.Y")
        return ok, len(calls)

    def test_confirmed_stop_without_licence_retries(self):
        self.assertEqual(self.runs([(False, True), (True, True)]), (True, 2))

    def test_unconfirmed_stop_never_starts_another_editor(self):
        self.assertEqual(self.runs([(False, False), (True, True)]), (False, 1))


if __name__ == "__main__":
    unittest.main()
