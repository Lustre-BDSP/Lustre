"""The default generated-DLL Editor mode (setup.py stages gamecode + editor_mode): its coordinator steps, the Play gate and the
native asset audit, with authored inputs only (no Unity, no game files)."""
import contextlib
import hashlib
import importlib.util
import io
import json
import os
from pathlib import Path
import struct
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "setup/lib"))
spec = importlib.util.spec_from_file_location("generated_editor_mode", ROOT / "setup/generated_editor.py")
workflow = importlib.util.module_from_spec(spec)
spec.loader.exec_module(workflow)
import opaque_audit  # noqa: E402


class EditorModeTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(tempfile.mkdtemp())
        self.project = self.root / "project"
        (self.project / "SetupWork").mkdir(parents=True)
        self.setup_work = self.root / "work"
        check = self.setup_work / "editlayer/check"
        check.mkdir(parents=True)
        (check / "Assembly-CSharp.dll").write_bytes(b"MZ game 1")
        (check / "DebugLog.dll").write_bytes(b"MZ debuglog")
        final = self.setup_work / "editlayer/out/build/final"
        final.mkdir(parents=True)
        (final / "UnityEngine.SwitchModule.dll").write_bytes(b"MZ switch")
        product = self.root / "product"
        editor = product / "Library/ScriptAssemblies/Assembly-CSharp-firstpass.dll"
        managed = self.root / "Builds/product_linux64_1/Lustre_Data/Managed"
        for folder in (editor.parent, managed):
            folder.mkdir(parents=True)
        editor.write_bytes(b"MZ firstpass editor")
        (managed / "Assembly-CSharp-firstpass.dll").write_bytes(b"MZ firstpass player")
        workflow.store(workflow.gamecode_record(self.setup_work), {"Player": str(managed.parents[1]), "Commit": "c",
                                                                   "Target": "linux64", "ProductProject": str(product)})
        texts = patch.object(workflow, "game_texts")          # the texts writer: test_gametext_literals
        self.game_texts = texts.start()
        self.addCleanup(texts.stop)

    def install(self):
        """What apply / update put in the project: the inputs' bytes under Assets/LustreGenerated."""
        inputs, _ = workflow.mode_wanted(self.setup_work, "linux64")
        for name, source in inputs.items():
            target = self.project / "Assets/LustreGenerated" / name
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(source.read_bytes())

    def run_mode(self):
        calls = []

        def prepare(project, work, game, switch, firstpass, player_firstpass, scripts):
            calls.append(("prepare", Path(work).name, game.name, switch.name, firstpass.name, player_firstpass.parent.name))
            Path(work).mkdir(parents=True)

        with patch.object(workflow, "prepare", side_effect=prepare), \
                patch.object(workflow, "apply", side_effect=lambda p, w, c, f, a: calls.append(("apply", Path(w).name, f)) or self.install()), \
                patch.object(workflow, "update", side_effect=lambda p, i, c, s: calls.append(("update", sorted(i))) or self.install() or Path("u")), \
                patch.object(workflow.cutover, "rollback", side_effect=lambda b, p: calls.append(("rollback", Path(b).parent.name))):
            workflow.editor_mode(self.project, self.setup_work, Path("authored-editor"), Path("metadata"), "linux64")
        return calls

    def test_missing_game_code_refuses_before_any_editor(self):
        (self.setup_work / "editlayer/check/Assembly-CSharp.dll").unlink()
        with patch.object(workflow, "prepare") as prepare:
            with self.assertRaisesRegex(ValueError, "gamecode stage"):
                workflow.editor_mode(self.project, self.setup_work, Path("authored-editor"), Path("metadata"))
            prepare.assert_not_called()
        self.game_texts.assert_not_called()

    def test_restored_game_source_of_an_older_setup_refuses(self):
        (self.project / "Assets/Scripts/Game").mkdir(parents=True)
        with patch.object(workflow, "prepare") as prepare:
            with self.assertRaisesRegex(ValueError, "new clone"):
                workflow.editor_mode(self.project, self.setup_work, Path("authored-editor"), Path("metadata"))
            prepare.assert_not_called()

    def test_cutover_once_then_skip_then_update_in_place_on_a_new_dll(self):
        first = self.run_mode()
        self.game_texts.assert_called_once_with(self.project.resolve(), Path("metadata"))
        self.assertEqual([c[0] for c in first], ["prepare", "apply"])
        self.assertEqual(first[0][2:], ("check", "UnityEngine.SwitchModule.dll", "Assembly-CSharp-firstpass.dll", "Managed"))
        self.assertIs(first[1][2], workflow.wwise_settings)          # the first import creates the Wwise settings
        path, record = workflow.active_record(self.project)
        self.assertTrue(Path(record["Workflow"]).is_relative_to(self.project.resolve() / "SetupWork/generated-editor"))
        self.assertEqual(self.run_mode(), [])                        # same DLLs: nothing to do
        (self.setup_work / "editlayer/check/Assembly-CSharp.dll").write_bytes(b"MZ game 2")
        again = self.run_mode()
        self.assertEqual(again, [("update", ["Assembly-CSharp-firstpass.dll", "Assembly-CSharp.dll", "DebugLog.dll",
                                             "Player/Assembly-CSharp-firstpass.dll", "UnityEngine.SwitchModule.dll"])])
        self.assertEqual(workflow.active_record(self.project)[1]["Workflow"], record["Workflow"])
        self.assertEqual(self.run_mode(), [])
        (self.project / "Assets/LustreGenerated/DebugLog.dll").write_bytes(b"MZ not what the record says")
        self.assertEqual([c[0] for c in self.run_mode()], ["update"])          # installed bytes differ: installed again
        self.assertEqual(self.run_mode(), [])

    def test_an_update_killed_midway_is_undone_by_the_next_run(self):
        self.run_mode()
        path, record = workflow.active_record(self.project)
        previous = self.project / "SetupWork/generated-editor/update_x/previous/Assets/LustreGenerated"
        previous.mkdir(parents=True)
        (previous / "Assembly-CSharp.dll").write_bytes(b"MZ game 1")
        (self.project / "Assets/LustreGenerated/Assembly-CSharp.dll").write_bytes(b"MZ half-validated newer DLL")
        workflow.store(path, dict(record, Updating=str(previous.parents[2])))      # (update_x)
        self.assertTrue(workflow.stale(self.project, self.setup_work, "linux64"))
        self.assertEqual(self.run_mode(), [])           # the earlier DLL is back, and it is the one the record names
        self.assertEqual((self.project / "Assets/LustreGenerated/Assembly-CSharp.dll").read_bytes(), b"MZ game 1")
        self.assertNotIn("Updating", workflow.active_record(self.project)[1])
        self.assertFalse(workflow.stale(self.project, self.setup_work, "linux64"))

    def test_failed_apply_records_no_active_mode(self):
        with patch.object(workflow, "prepare", side_effect=lambda p, w, *a: Path(w).mkdir(parents=True)), \
                patch.object(workflow, "apply", side_effect=RuntimeError("authored import failure")):
            with self.assertRaises(RuntimeError):
                workflow.editor_mode(self.project, self.setup_work, Path("authored-editor"), Path("metadata"))
        self.assertIsNone(workflow.active_record(self.project)[1])

    def test_a_hard_killed_cutover_is_rolled_back_by_the_next_run(self):
        path, _ = workflow.active_record(self.project)
        started = self.project / "SetupWork/generated-editor/x"
        (started / "backup").mkdir(parents=True)
        (started / "backup/PREPARED").touch()
        workflow.store(path, {"Format": 2, "Workflow": str(started), "Pending": True})
        calls = self.run_mode()
        self.assertEqual([c[0] for c in calls], ["rollback", "prepare", "apply"])
        self.assertEqual(calls[0][1], "x")
        self.assertNotIn("Pending", workflow.active_record(self.project)[1])

    def test_killed_before_the_cutover_changed_anything_needs_no_rollback(self):
        path, _ = workflow.active_record(self.project)
        workflow.store(path, {"Format": 2, "Workflow": str(self.project / "SetupWork/generated-editor/y"), "Pending": True})
        self.assertEqual([c[0] for c in self.run_mode()], ["prepare", "apply"])

    def test_failed_self_rollback_keeps_the_pending_record(self):
        def half(project, work, cli, first_import, audit):
            (Path(work) / "backup").mkdir()
            (Path(work) / "backup/PREPARED").touch()       # files changed, and no ROLLED_BACK: apply's own rollback failed
            raise RuntimeError("Cutover stopped; preserve backup")
        with patch.object(workflow, "prepare", side_effect=lambda p, w, *a: Path(w).mkdir(parents=True)), \
                patch.object(workflow, "apply", side_effect=half):
            with self.assertRaises(RuntimeError):
                workflow.editor_mode(self.project, self.setup_work, Path("authored-editor"), Path("metadata"))
        self.assertTrue(workflow.active_record(self.project)[1]["Pending"])

    def test_gamecode_builds_the_product_player_once_then_runs_its_edit_layer(self):
        self.project.mkdir(exist_ok=True)
        workflow.gamecode_record(self.setup_work).unlink()
        built = self.project / "Builds/product_linux64_2"
        commands = []

        def run(command, **kw):
            if command[0] == "git":            # (the checkout state the recorded player was built from: a clean commit)
                return unittest.mock.Mock(returncode=0, stdout=b"abc\n" if "rev-parse" in command else b"")
            commands.append([Path(command[2]).name, *command[3:]])
            if command[2].endswith("product.py"):
                built.mkdir(parents=True)
            return unittest.mock.Mock(returncode=0)
        with patch.object(workflow.subprocess, "run", side_effect=run):
            self.assertEqual(workflow.gamecode(self.project, self.setup_work, "linux64"), 0)
            self.assertEqual(workflow.gamecode(self.project, self.setup_work, "linux64"), 0)
        self.assertEqual(commands, [["product.py", "--until", "player"], ["editlayer.py", "--player", str(built)],
                                    ["editlayer.py", "--player", str(built)]])
        record = json.loads(workflow.gamecode_record(self.setup_work).read_text())
        self.assertEqual(record["Player"], str(built))
        self.assertEqual(record["ProductProject"], workflow.product_project(self.project, self.setup_work))

    def test_an_unfinished_update_is_stale_even_without_a_complete_gamecode_record(self):
        path, _ = workflow.active_record(self.project)
        path.parent.mkdir(parents=True, exist_ok=True)
        workflow.gamecode_record(self.setup_work).unlink()        # (e.g. a record from before it named the product project)
        workflow.store(path, {"Format": 2, "Workflow": "w"})
        self.assertFalse(workflow.stale(self.project, self.setup_work, "linux64"))
        workflow.store(path, {"Format": 2, "Workflow": "w", "Updating": "somewhere"})
        self.assertTrue(workflow.stale(self.project, self.setup_work, "linux64"))

    def test_windows_product_project_letter_case_and_drives(self):
        import ntpath
        with patch.object(workflow.os, "path", ntpath):
            self.assertEqual(workflow.product_project("C:\\Work\\Lustre", "c:\\work\\lustre\\SetupWork"), "C:\\Work\\Lustre.product")
            self.assertEqual(workflow.product_project("C:\\p", "D:\\w"), "D:\\w\\product\\project")

    def test_the_product_project_is_never_inside_the_development_project(self):
        # Unity 7 hands the source generators every *.additionalfile under the project folder: a nested product project's
        # package copies gave NetCode its templates twice (fresh-clone acceptance, 2026-12-12)
        inside = workflow.product_project(self.project, self.project / "SetupWork")
        self.assertEqual(inside, str(self.project) + ".product")
        self.assertEqual(workflow.product_project(self.project, self.setup_work), str(self.setup_work / "product/project"))
        for root in (inside, workflow.product_project(self.project, self.setup_work)):
            self.assertFalse(Path(root).is_relative_to(self.project))

    def test_checkout_state_covers_uncommitted_changes(self):
        import subprocess
        repo = self.root / "repo"
        repo.mkdir()
        git = lambda *a: subprocess.run(["git", "-C", str(repo), *a], check=True, capture_output=True)
        git("init", "-q")
        (repo / "a.cs").write_text("class A {}\n")
        git("add", "a.cs")
        git("-c", "user.name=t", "-c", "user.email=t@t", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "x")
        clean = workflow.checkout_state(repo)
        self.assertNotIn("+", clean)
        (repo / "a.cs").write_text("class A { int b; }\n")
        edited = workflow.checkout_state(repo)
        self.assertTrue(edited.startswith(clean + "+"))
        (repo / "b.cs").write_text("class B {}\n")
        self.assertNotEqual(workflow.checkout_state(repo), edited)
        self.assertIsNone(workflow.checkout_state(self.root / "not-a-repo"))


class PlayCheckTests(unittest.TestCase):
    def setUp(self):
        self.dir = Path(tempfile.mkdtemp())

    def report(self, name, errors, frames, done=True):
        text = "".join("SAMPLE frame %d scenes: x\n" % f for f in frames)
        text += "messages: log 1, warning 0, error 0, exception 0; unique errors/exceptions %d\n" % errors
        (self.dir / name).write_text(text + ("BDSP_PLAY_DONE\n" if done else ""))
        (self.dir / name.replace(".txt", "_log.txt")).write_text("runtime log")

    def test_short_run_input_is_not_a_play_report(self):
        (self.dir / "play_seconds.txt").write_text("4")
        with self.assertRaisesRegex(RuntimeError, "No Play report"):
            workflow.play_check(self.dir, 0)

    def test_pass_and_failures(self):
        self.report("play_1.txt", 0, [1, 400, 900])
        workflow.play_check(self.dir, 0)
        self.report("play_2.txt", 2, [1, 400, 900])
        with self.assertRaisesRegex(RuntimeError, "2 unique errors"):
            workflow.play_check(self.dir, 0)
        self.report("play_3.txt", 0, [5, 6, 7])
        with self.assertRaisesRegex(RuntimeError, "did not advance"):
            workflow.play_check(self.dir, 0)
        self.report("play_4.txt", 0, [1, 18, 33])
        workflow.play_check(self.dir, 0)
        self.report("play_5.txt", 0, [1, 1, 33])
        with self.assertRaisesRegex(RuntimeError, "did not advance"):
            workflow.play_check(self.dir, 0)
        self.report("play_6.txt", 0, [1, 400, 900], done=False)
        with self.assertRaisesRegex(RuntimeError, "did not finish"):
            workflow.play_check(self.dir, 0)
        with self.assertRaisesRegex(RuntimeError, "No Play report"):
            workflow.play_check(self.dir, time.time() + 60)


class PlayAllowanceTests(unittest.TestCase):
    """The reviewed Unity-package Play messages (setup/data/editor_play_allowances.json): only their own originating frame, in
    their own phase, with the Editor and package versions they were reviewed with."""
    QUICK_SEARCH = ("[   1.98] Exception: ArgumentOutOfRangeException: Index was out of range. Must be non-negative and less than "
                    "the size of the collection. (Parameter 'index')\n"
                    "    System.Collections.Generic.List`1.get_Item(Int32 index) in /build/List.cs:line 150\n"
                    "    UnityEditor.Search.SearchDatabase.EnumerateAll()+MoveNext() in /build/SearchDatabase.cs:line 363\n"
                    "    System.Linq.Enumerable.TryGetFirstNonIterator[TSource](IEnumerable`1 source, Boolean& found) in /x:line 90\n"
                    "    System.Linq.Enumerable.TryGetFirst[TSource](IEnumerable`1 source, Boolean& found) in /x:line 72\n"
                    "    System.Linq.Enumerable.First[TSource](IEnumerable`1 source) in /x:line 13\n"
                    "    UnityEditor.Search.SearchDatabase.GetDefaultSearchDatabase() in /build/SearchDatabase.cs:line 337\n"
                    "    UnityEditor.Search.SearchInit.IndexationOnStartup() in /build/SearchInit.cs:line 109\n")
    FONT = ("[  %s] Error: Destroying assets is not permitted to avoid data loss.\n"
            "If you really want to remove an asset use DestroyImmediate (theObject, true);\n"
            "    %s in ./Library/PackageCache/com.unity.ugui@4bfed40df206/Runtime/TMP/TMP_FontAsset.cs:line 779\n")

    def setUp(self):
        self.dir = Path(tempfile.mkdtemp())
        self.project = self.dir / "project"
        (self.project / "ProjectSettings").mkdir(parents=True)
        (self.project / "Packages").mkdir()
        self.versions("7000.0.0b2", "7.0.0")

    def versions(self, editor, ugui):
        (self.project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: %s\n" % editor)
        (self.project / "Packages/packages-lock.json").write_text(json.dumps(
            {"dependencies": {"com.unity.ugui": {"version": ugui, "source": "builtin"}}}))

    def run_check(self, errors, log):
        (self.dir / "play_1.txt").write_text(
            "SAMPLE frame 1 x\nSAMPLE frame 400 x\nSAMPLE frame 900 x\nmessages: log 1, warning 0, error 0, exception 0; "
            "unique errors/exceptions %d\nBDSP_PLAY_DONE\n" % errors)
        (self.dir / "play_1_log.txt").write_text(log)
        workflow.play_check(self.dir, 0, self.project)

    def log(self, startup="", exit_=""):
        return ("BDSP play log\n[   0.00] Log: [BdspPlay] SAMPLE frame 1 scenes: x\n" + startup +
                "[   2.30] Log: [BdspPlay] SAMPLE frame 2 scenes: x\n[  60.00] Log: [BdspPlay] SAMPLE frame 900 scenes: x\n"
                "[  64.34] Log: Unload asset-bundle: font/jpn_font\n" + exit_)

    def test_the_two_reviewed_stacks_pass(self):
        exit_ = "".join(self.FONT % ("64.38", "TMPro.TMP_FontAsset.OnDestroy()") for _ in range(10))
        self.run_check(2, self.log(self.QUICK_SEARCH, exit_))

    def test_the_same_message_from_another_frame_fails(self):
        with self.assertRaisesRegex(RuntimeError, "1 unique errors"):
            self.run_check(2, self.log(self.QUICK_SEARCH, self.FONT % ("64.38", "Dpr.UI.UIManager.OnDestroy()")))
        other = self.QUICK_SEARCH.replace("UnityEditor.Search.SearchDatabase.GetDefaultSearchDatabase()", "Dpr.Battle.Foo()")
        with self.assertRaisesRegex(RuntimeError, "1 unique errors"):
            self.run_check(2, self.log(other, self.FONT % ("64.38", "TMPro.TMP_FontAsset.OnDestroy()")))

    def test_outside_its_phase_fails(self):
        late = self.QUICK_SEARCH.replace("[   1.98]", "[  30.00]")            # during Play, not the Editor's start-up
        with self.assertRaisesRegex(RuntimeError, "1 unique errors"):
            self.run_check(1, self.log(exit_=late))
        during = self.FONT % ("30.00", "TMPro.TMP_FontAsset.OnDestroy()")       # before the bundles unload at exit
        with self.assertRaisesRegex(RuntimeError, "1 unique errors"):
            self.run_check(1, self.log().replace("[  60.00]", during + "[  60.00]"))

    def test_another_package_or_editor_version_needs_a_new_review(self):
        self.versions("7000.0.0b2", "7.0.1")
        out = io.StringIO()
        with contextlib.redirect_stdout(out), self.assertRaisesRegex(RuntimeError, "1 unique errors"):
            self.run_check(1, self.log(exit_=self.FONT % ("64.38", "TMPro.TMP_FontAsset.OnDestroy()")))
        self.assertIn("review it again", out.getvalue())
        self.versions("7000.0.0b3", "7.0.0")
        with self.assertRaisesRegex(RuntimeError, "1 unique errors"):
            self.run_check(1, self.log(self.QUICK_SEARCH))

    def test_windows_editor_logs_parse_the_same(self):
        # a comma-decimal culture writes "[   1,98]"; a Windows Editor's frames end " in C:\\build\\..."
        log = self.log(self.QUICK_SEARCH).replace("[   1.98]", "[   1,98]").replace(" in /build/", " in C:\\build\\")
        entries = workflow.play_log_entries(log)
        quick = [e for e in entries if e[1] == "Exception"][0]
        self.assertEqual(quick[0], 1.98)
        self.assertIn("UnityEditor.Search.SearchDatabase.GetDefaultSearchDatabase()", quick[3])
        self.run_check(1, log)

    def test_without_the_project_nothing_is_allowed(self):
        (self.dir / "play_1.txt").write_text("SAMPLE frame 1 x\nSAMPLE frame 400 x\nSAMPLE frame 900 x\n"
                                            "unique errors/exceptions 1\nBDSP_PLAY_DONE\n")
        (self.dir / "play_1_log.txt").write_text(self.log(self.QUICK_SEARCH))
        with self.assertRaisesRegex(RuntimeError, "1 unique errors"):
            workflow.play_check(self.dir, 0)


class OpaqueAuditTests(unittest.TestCase):
    def test_text_assets_pass_and_unknown_binary_refuses(self):
        project = Path(tempfile.mkdtemp())
        (project / "Assets").mkdir()
        (project / "Assets/a.asset").write_text("%YAML 1.1\n--- !u!114 &1\n")
        (project / "Assets/b.png").write_bytes(b"\x89PNG not serialized")
        opaque, summary = opaque_audit.audit(project)
        self.assertEqual((opaque, summary["Files"]), ({}, 0))
        header = bytearray(64)
        struct.pack_into(">I", header, 8, 22)                      # an older format: not one the audit reads
        (project / "Assets/c.asset").write_bytes(bytes(header))
        with self.assertRaisesRegex(ValueError, "Assets/c.asset: not a format 29"):
            opaque_audit.audit(project)

    def test_symlink_refused(self):
        project = Path(tempfile.mkdtemp())
        (project / "Assets").mkdir()
        os.symlink(project / "elsewhere", project / "Assets/link.asset")
        with self.assertRaisesRegex(ValueError, "symlink"):
            opaque_audit.audit(project)


class SetupStageTests(unittest.TestCase):
    def plan(self, **config):
        import subprocess
        work = Path(tempfile.mkdtemp())
        (work / "config.json").write_text(json.dumps(dict(config, work=str(work))))
        env = dict(os.environ, BDSP_SETUP_CONFIG=str(work / "config.json"))
        return subprocess.run([sys.executable, "-I", str(ROOT / "setup/setup.py"), "--plan"], env=env, capture_output=True,
                              text=True)

    def test_stage_order_and_the_phones_switch(self):
        out = self.plan()
        self.assertEqual(out.returncode, 0, out.stderr)
        run = [l.split()[1] for l in out.stdout.splitlines() if l.startswith("RUN")]
        self.assertLess(run.index("wwise"), run.index("normalise"))
        self.assertEqual(run[run.index("gamecode"):run.index("gamecode") + 3], ["gamecode", "editor_mode", "atlases"])
        self.assertNotIn("wwise_settings", run)
        self.assertIn("skip base", out.stdout)
        self.assertIn("skip shaders", out.stdout)
        out = self.plan(phones=True)
        run = [l.split()[1] for l in out.stdout.splitlines() if l.startswith("RUN")]
        self.assertEqual(run[0], "base")
        self.assertIn("shaders", run)

    def test_another_pin_of_the_code_generator_runs_its_stage_again(self):
        import importlib.util
        import subprocess
        work = Path(tempfile.mkdtemp())
        (work / "config.json").write_text(json.dumps({"work": str(work)}))
        (work / "state.json").write_text(json.dumps({"generator": {"done": "before"}}))        # (done, but of what is not known)
        out = subprocess.run([sys.executable, "-I", str(ROOT / "setup/setup.py"), "--plan"], env=dict(os.environ, BDSP_SETUP_CONFIG=str(work / "config.json")), capture_output=True, text=True)
        self.assertRegex(out.stdout, r"AGAIN generator .*\nRUN  generator ")
        # what is installed against what is pinned
        spec = importlib.util.spec_from_file_location("setup_of_the_generator", ROOT / "setup/setup.py")
        setup = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(setup)
        pin = json.loads((ROOT / "setup/data/generator.json").read_text(encoding="utf-8"))
        plugins = work / "Assets/Plugins/Cpp2IL"
        plugins.mkdir(parents=True)
        for name in pin["assemblies"]:
            (plugins / name).write_bytes(name.encode())
        (work / "generator").mkdir(exist_ok=True)
        record = {"commit": pin["commit"], "build_flags": "pathmap1", "assemblies": {n: hashlib.sha256(n.encode()).hexdigest() for n in pin["assemblies"]}}
        with patch.object(setup.paths, "ASSETS", str(work / "Assets")), patch.object(setup.paths, "work", side_effect=lambda *a: str(work.joinpath(*a))):
            for made, changed in ((record, False), (dict(record, commit="0" * 40), True)):
                (work / "generator/installed.json").write_text(json.dumps(made))
                self.assertEqual(setup.generator_changed(), changed)

    def test_editlayer_false_is_refused_up_front(self):
        out = self.plan(editlayer=False)
        self.assertNotEqual(out.returncode, 0)
        self.assertIn("editlayer: false", out.stderr)
        self.assertNotIn("RUN", out.stdout)


if __name__ == "__main__":
    unittest.main()
