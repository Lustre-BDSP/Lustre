"""Build interruption/resumption with authored step implementations and no Editor."""
import contextlib
import importlib.util
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest import mock

SOURCE = Path(__file__).resolve().parents[1] / "stages/build.py"
spec = importlib.util.spec_from_file_location("lustre_build_checkpoint_tests", SOURCE)
build = importlib.util.module_from_spec(spec)
with mock.patch.dict(os.environ):
    spec.loader.exec_module(build)


class BuildCheckpointTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.state = Path(self.temp.name) / "steps.json"

    def run_build(self, *args, fail=None, players=None, target="win64", cfg=None):
        # (the Windows product's Linux player is its own dependency, tested in LinuxProductPlayerTests;
        # here it is stubbed and the target pinned, so the result does not depend on the machine's build_target)
        calls = []

        def step(name):
            calls.append(name)
            if name == fail:
                raise RuntimeError("authored failed step")

        with mock.patch.object(build.paths, "work", return_value=str(self.state)), \
             mock.patch.object(build.paths, "CFG", cfg if cfg is not None else {"release_after_build": True, "ooz_helper": False}), \
             mock.patch.object(build, "step", side_effect=step), \
             mock.patch.object(build.glob, "glob", return_value=players or []), \
             mock.patch.object(build, "TARGET", target), \
             mock.patch.object(build, "linux_product_player", return_value="authored/product_linux64_x") as linux, \
             mock.patch.object(build, "prune_players") as prune, \
             mock.patch.object(build.subprocess, "run") as package, \
             mock.patch("sys.argv", ["build.py", *args]), \
             contextlib.redirect_stdout(io.StringIO()) as output:
            package.return_value.returncode = 0
            build.main()
            self.release_args = package.call_args[0][0] if package.call_count else None
            return calls, output.getvalue(), prune.call_count, package.call_count

    def test_a_product_release_names_the_kraken_helper(self):
        # (2026-12-19: setup config "ooz_helper" is release.py's --ooz; false = --without-ooz; unset refuses before building)
        with self.assertRaises(SystemExit) as e:
            self.run_build(cfg={"release_after_build": True})
        self.assertIn("ooz_helper", str(e.exception))
        player = Path(self.temp.name) / "linux64_x" / "Lustre.x86_64"
        player.parent.mkdir()
        player.write_bytes(b"")
        self.run_build(players=[str(player)], target="linux64")
        self.assertEqual(self.release_args[-1], "--without-ooz")
        self.state.unlink()
        helper = os.path.join(self.temp.name, "ooz")
        self.run_build(players=[str(player)], target="linux64", cfg={"release_after_build": True, "ooz_helper": helper})
        self.assertEqual(self.release_args[-2:], ["--ooz", os.path.abspath(helper)])

    def test_bundles_checkpoint_resumes_without_rebuilding_assets(self):
        first, output, prune, package = self.run_build("--until", "bundles")
        self.assertEqual(first, build.STEPS[:6])
        self.assertEqual(json.loads(self.state.read_text()), first)
        self.assertIn("resume with --from player", output)
        self.assertEqual((prune, package), (0, 0))
        second, _, _, _ = self.run_build("--from", "player")
        self.assertEqual(second, ["player", "editlayer", "product"])
        self.assertEqual(json.loads(self.state.read_text()), build.STEPS)

    def test_player_checkpoint_does_not_prune_or_package_prior_builds(self):
        self.state.write_text(json.dumps(build.STEPS))
        calls, _, prune, package = self.run_build("--from", "player", "--until", "player", players=["old/Lustre.exe"])
        self.assertEqual(calls, ["player"])
        self.assertEqual((prune, package), (0, 0))
        calls, _, _, _ = self.run_build("--from", "editlayer")
        self.assertEqual(calls, ["editlayer", "product"])

    def test_reversed_range_refuses_before_changing_state(self):
        self.state.write_text('["prereq"]')
        with contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
            self.run_build("--from", "player", "--until", "bundles")
        self.assertEqual(self.state.read_text(), '["prereq"]')

    def test_release_refuses_an_incomplete_build(self):
        with contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
            self.run_build("--until", "player", "--release")
        self.assertFalse(self.state.exists())

    def test_failed_step_is_not_recorded_and_resumes_at_failure(self):
        with self.assertRaisesRegex(RuntimeError, "authored failed step"):
            self.run_build("--until", "bundles", fail="bundles")
        self.assertEqual(json.loads(self.state.read_text()), build.STEPS[:5])
        calls, _, _, _ = self.run_build("--until", "bundles")
        self.assertEqual(calls, ["bundles"])

    def test_checkpoints_resume_on_both_targets(self):
        for target in ("win64", "linux64"):
            with self.subTest(target=target):
                self.state.unlink(missing_ok=True)
                self.run_build("--until", "bundles", target=target)
                second, _, _, _ = self.run_build("--from", "player", target=target)
                self.assertEqual(second, ["player", "editlayer", "product"])


class LinuxProductPlayerTests(unittest.TestCase):
    """The Linux product player a Windows product takes its edit layer from."""
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.builds = Path(self.temp.name) / "Builds"
        self.player = self.builds / "product_linux64_1"
        (self.player / "Lustre_Data/StreamingAssets/Lustre/editlayer").mkdir(parents=True)
        (self.player / "Lustre.x86_64").write_text("authored")
        (self.player / "Lustre_Data/StreamingAssets/Lustre/editlayer/manifest.tsv").write_text("authored\n")

    def pick(self, given=None, state=None, recorded=None):
        import source_state
        with mock.patch.object(build.glob, "glob", return_value=[str(self.player / "Lustre.x86_64")]), \
             mock.patch.object(build.paths, "CFG", {}), \
             mock.patch.object(source_state, "current", return_value=state), \
             mock.patch.object(source_state, "recorded", return_value=recorded), \
             contextlib.redirect_stdout(io.StringIO()) as output:
            return build.linux_product_player(given), output.getvalue()

    def test_newest_player_of_this_checkout_is_taken(self):
        now = {"commit": "a" * 40, "changes": "0" * 64}
        self.assertEqual(self.pick(state=now, recorded=dict(now))[0], str(self.player))

    def test_newest_player_of_another_checkout_or_without_record_is_refused(self):
        now = {"commit": "a" * 40, "changes": "0" * 64}
        for recorded, why in ((dict(now, commit="b" * 40), "built from commit"),
                              (dict(now, changes="1" * 64), "uncommitted changes"), (None, "no source record")):
            with self.subTest(why=why), contextlib.redirect_stderr(io.StringIO()):
                with self.assertRaises(SystemExit) as stop:
                    self.pick(state=now, recorded=recorded)
                self.assertIn(why, str(stop.exception))

    def test_named_player_of_another_checkout_is_taken_with_a_warning(self):
        now = {"commit": "a" * 40, "changes": "0" * 64}
        player, output = self.pick(str(self.player), state=now, recorded=dict(now, commit="b" * 40))
        self.assertEqual(player, str(self.player))
        self.assertIn("warning", output)

    def test_a_checkout_git_cannot_read_is_not_compared(self):
        self.assertEqual(self.pick(state=None, recorded=None)[0], str(self.player))


class SourceStateTests(unittest.TestCase):
    def test_record_lives_beside_the_players_and_matches_until_the_checkout_changes(self):
        import source_state
        with tempfile.TemporaryDirectory() as temp:
            player = os.path.join(temp, "Builds", "product_linux64_1")
            os.makedirs(player)
            state = {"commit": "a" * 40, "changes": "0" * 64}
            with mock.patch.object(source_state, "current", return_value=state):
                source_state.record(player, temp)
                self.assertIsNone(source_state.mismatch(player, temp))
            self.assertEqual(sorted(os.listdir(os.path.join(temp, "Builds"))), [".product-sources", "product_linux64_1"])
            self.assertFalse(os.listdir(player))
            with mock.patch.object(source_state, "current", return_value=dict(state, changes="1" * 64)):
                self.assertIn("uncommitted", source_state.mismatch(player, temp))


if __name__ == "__main__":
    unittest.main()
