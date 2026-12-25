"""Joining a saved session again (docs/MULTIPLAYER_SECURITY.md, "Saved sessions"): the list's file, the host's proof, and the real certificate
service over this machine's own network. Needs a .NET SDK; downloads nothing."""
import sys
import tempfile
import unittest

from test_updates import DOTNET, build


@unittest.skipUnless(DOTNET and sys.platform.startswith("linux"), "Needs Linux and an already installed .NET SDK")
class SavedSessionTests(unittest.TestCase):
    def test_saved_sessions(self):
        with tempfile.TemporaryDirectory() as temp:
            run = build(self, temp, "SavedSessionChecks.cs", ["Player/PcPlatform/PcFileMode"] + ["Multiplayer/" + n for n in (
                "MpWire", "MpText", "MpIdentity", "MpProfiles", "MpProtocol", "MpJoinCode", "MpSavedSessions", "MpSessionCert", "MpCertService")])
            result = run(temp)
        self.assertEqual((result.returncode, result.stdout), (0, "ok"), result.stderr[:2500])


if __name__ == "__main__":
    unittest.main()
