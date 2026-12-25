"""Adversarial authored exporter/provenance boundaries; exporter/API/processes are never actually launched."""
import contextlib
import hashlib
import importlib.util
import io
import json
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest import mock
import warnings

LIB = Path(__file__).resolve().parents[1] / "lib"
STAGE = LIB.parent / "stages/ar_export.py"
sys.path.insert(0, str(LIB))
import export_provenance as provenance


class Fixture:
    def __init__(self, base):
        self.base = Path(base)
        self.dump, self.export, self.tool = self.base / "dump", self.base / "export", self.base / "tool/Exporter"
        self.assets = self.export / "ExportedProject/Assets"
        self.html = self.base / "used.html"
        self.recipe = {"ImageExportFormat": "Png", "IgnoreStreamingAssets": False}
        self.page = ('<select name="ImageExportFormat"><option value="Png" selected>Png</option></select>'
                     '<input name="IgnoreStreamingAssets" type="checkbox">')
        self.write(self.dump / "exefs/main", b"authored executable")
        self.write(self.dump / "romfs/Data/globalgamemanagers", b"authored metadata")
        self.write(self.tool, b"authored exporter apphost")
        self.write(self.tool.parent / "Exporter.dll", b"authored managed code")
        self.write(self.html, self.page.encode())
        self.write(self.assets / "Toy.prefab", b"%YAML 1.1\nfixture: raw\n")
        self.fingerprints = [(p.relative_to(self.dump).as_posix(), hashlib.sha1(p.read_bytes()).hexdigest(), p.stat().st_size)
                             for p in (self.dump / "exefs/main", self.dump / "romfs/Data/globalgamemanagers")]

    @staticmethod
    def write(path, value):
        path.parent.mkdir(parents=True, exist_ok=True); path.write_bytes(value)

    def state(self, **kwargs):
        values = dict(dump=self.dump, tool=self.tool, settings_file=self.html, recipe=self.recipe,
                      fingerprints=self.fingerprints)
        values.update(kwargs); return provenance.input_state(**values)

    def finish(self):
        record = provenance.complete(self.export, self.state())
        self.write(self.export / "EXPORT_DONE", b"authored completion\n")
        return record

    def validate(self, **kwargs):
        values = dict(export=self.export, assets=self.assets, recipe=self.recipe, dump=self.dump)
        values.update(kwargs); return provenance.validate(**values)


class ExportProvenanceAdversarialTests(unittest.TestCase):
    def setUp(self):
        quiet = warnings.catch_warnings(); quiet.__enter__()
        self.addCleanup(quiet.__exit__, None, None, None)
        # The existing HTML parser's unclosed-read warnings are outside these provenance boundary assertions.
        warnings.simplefilter("ignore", ResourceWarning)

    def fixture(self):
        temporary = tempfile.TemporaryDirectory(); self.addCleanup(temporary.cleanup)
        return Fixture(temporary.name)

    def test_native_and_nested_tool_implementation_changes_are_bound(self):
        for relative in ("libcapstone.so", "runtimes/linux-x64/native/libcodec.so", "modules/Decoder.dll", "modules/Decoder.json"):
            with self.subTest(relative=relative):
                f = self.fixture(); path = f.tool.parent / relative; f.write(path, b"original implementation")
                state = f.state(); path.write_bytes(b"changed implementation")
                with self.assertRaisesRegex(ValueError, "input|tool|roster|distribution"):
                    provenance.verify_inputs(state)

    def test_native_and_nested_tool_roster_additions_and_removals_are_bound(self):
        for operation in ("added-native", "removed-native", "added-nested", "removed-nested"):
            with self.subTest(operation=operation):
                f = self.fixture(); path = f.tool.parent / ("libcodec.so" if "native" in operation else "modules/Decoder.dll")
                if operation.startswith("removed"): f.write(path, b"original implementation")
                state = f.state()
                if operation.startswith("removed"): path.unlink()
                else: f.write(path, b"new implementation")
                with self.assertRaisesRegex(ValueError, "input|tool|roster|distribution"):
                    provenance.verify_inputs(state)

    def test_checked_input_changed_during_output_snapshot_cannot_be_certified(self):
        f = self.fixture(); state = f.state(); actual = provenance.output_state
        def changing_snapshot(assets):
            value = actual(assets)
            (f.tool.parent / "Exporter.dll").write_bytes(b"updated during large output snapshot")
            return value
        with mock.patch.object(provenance, "output_state", side_effect=changing_snapshot):
            with self.assertRaisesRegex(ValueError, "input|tool|changed"):
                provenance.complete(f.export, state)
        self.assertFalse((f.export / provenance.RECEIPT).exists())
        self.assertFalse((f.export / "EXPORT_DONE").exists())

    def test_input_changed_during_validation_snapshot_is_not_accepted(self):
        f = self.fixture(); f.finish(); actual = provenance.output_state
        def changing_snapshot(assets):
            value = actual(assets)
            (f.tool.parent / "Exporter.dll").write_bytes(b"implementation replaced during receipt validation")
            return value
        with mock.patch.object(provenance, "output_state", side_effect=changing_snapshot):
            with self.assertRaisesRegex(ValueError, "input|tool|changed"):
                f.validate()

    def test_layer_replacement_does_not_waive_other_base_fingerprints(self):
        f = self.fixture(); replacement = b"authored layered executable"; (f.dump / "exefs/main").write_bytes(replacement)
        listing = f.base / "layer.json"
        listing.write_text(json.dumps({"main": [len(replacement), hashlib.sha1(replacement).hexdigest()]}))
        (f.dump / "romfs/Data/globalgamemanagers").write_bytes(b"wrong other base file")
        with self.assertRaisesRegex(ValueError, "dump"):
            f.state(layers=[{"name": "authored", "root": "exefs/", "list": str(listing)}])
        self.assertFalse((f.export / provenance.RECEIPT).exists())

    def test_missing_and_locked_free_edition_keys_keep_existing_recipe_contract(self):
        f = self.fixture()
        f.html.write_text(f.page + '<input name="PremiumOnly" type="checkbox" disabled>')
        recipe = dict(f.recipe, MissingInFreeEdition="Wanted", PremiumOnly=True)
        state = f.state(recipe=recipe)
        record = provenance.complete(f.export, state); f.write(f.export / "EXPORT_DONE", b"done")
        self.assertEqual(f.validate(recipe=recipe), record)

    def test_driver_recipe_and_effective_settings_changes_invalidate_receipt(self):
        for which in ("driver", "settings", "recipe"):
            with self.subTest(which=which):
                f = self.fixture(); driver = f.base / "driver.py"; driver.write_bytes(b"# authored recipe driver\n")
                record = provenance.complete(f.export, f.state(driver=driver)); f.write(f.export / "EXPORT_DONE", b"done")
                if which == "driver": driver.write_bytes(b"# changed recipe implementation\n")
                elif which == "settings": f.html.write_text(f.page.replace('value="Png"', 'value="Other"'))
                kwargs = {"driver": driver}
                if which == "recipe": kwargs["recipe"] = dict(f.recipe, ImageExportFormat="Other")
                with self.assertRaisesRegex(ValueError, "input|configured|recipe|changed"):
                    f.validate(**kwargs)
                self.assertEqual(record["output"]["files"], 1)

    def test_tampered_valid_json_receipt_is_not_raw_origin_evidence(self):
        f = self.fixture(); record = f.finish()
        record["source"]["inputs"][str(f.tool)] = "0" * 64
        (f.export / provenance.RECEIPT).write_text(json.dumps(record))
        with self.assertRaisesRegex(ValueError, "corrupt|checksum|receipt"):
            f.validate()

    def test_post_normalise_tree_cannot_reuse_its_raw_receipt(self):
        f = self.fixture(); f.finish()
        f.write(f.assets / "Toy.prefab.meta", b"guid: " + b"c" * 32 + b"\n")
        with self.assertRaisesRegex(ValueError, "contents|roster|raw"):
            f.validate()

    @unittest.skipUnless(hasattr(Path, "symlink_to"), "symbolic links unavailable")
    def test_completion_and_provenance_symlinks_are_not_owned_receipts(self):
        for name in ("EXPORT_DONE", provenance.RECEIPT):
            with self.subTest(name=name):
                f = self.fixture(); f.finish(); path = f.export / name
                outside = f.base / ("external-" + name); path.rename(outside)
                try: path.symlink_to(outside)
                except OSError as error: self.skipTest("symbolic link unavailable: " + str(error))
                with self.assertRaisesRegex(ValueError, "symbolic|symlink|receipt|marker"):
                    f.validate()
                self.assertTrue(path.is_symlink())

    def test_exporter_scratch_is_not_part_of_immutable_distribution(self):
        f = self.fixture(); scratch = f.tool.parent / "temp/session/raw-output.bin"
        f.write(scratch, b"previous exporter scratch")
        state = f.state(); scratch.write_bytes(b"scratch legitimately changed while exporting")
        f.write(scratch.parent / "more-output.bin", b"new generated scratch")
        provenance.verify_inputs(state)

    def test_implementation_named_temp_is_still_an_input(self):
        f = self.fixture(); implementation = f.tool.parent / "temp.dll"
        f.write(implementation, b"authored implementation, not a scratch directory")
        state = f.state(); implementation.write_bytes(b"changed implementation")
        with self.assertRaisesRegex(ValueError, "input|tool|roster|distribution"):
            provenance.verify_inputs(state)

    def stage_run(self, f, *, fresh_after=1, request_status=0, stale=True, load_log=None, synchronous_load=False,
                  export_timeout=None, broken_stop=False, min_disk="0", free_gb=64):
        """Drive the actual stage main with authored API/log/process stand-ins, including an async export request."""
        spec = importlib.util.spec_from_file_location("export_provenance_adversarial_stage", STAGE)
        stage = importlib.util.module_from_spec(spec); spec.loader.exec_module(stage)
        log = f.base / "export_assetripper.log"
        if stale: f.write(log, b"previous process: Finished post-export\n")
        else: f.write(log, b"fresh process start\n")
        events = {"monitor_iterations": 0, "completed_at": None, "stop_calls": 0, "server_started": False,
                  "completion_logged": False}
        server = SimpleNamespace(pid=42424242, returncode=None)
        server.poll = lambda: server.returncode
        request = SimpleNamespace(returncode=request_status)
        request.poll = lambda: request.returncode
        request.wait = lambda timeout=None: request.returncode
        partial = b"authored partial output"
        final = b"authored finished output with final asset\n"
        def start(command, **kwargs):
            if command[0] == str(f.tool):
                # No actual child owns the handed-in log stream in this authored mock.
                if hasattr(kwargs.get("stdout"), "close"): kwargs["stdout"].close()
                events["server_started"] = True
                return server
            self.assertEqual(command[0], sys.executable)
            f.write(f.assets / "Toy.prefab", partial)
            return request
        def http(_port, path, form=None, timeout=None):
            if path == "/Settings/Edit": return 200, f.page
            if path == "/LoadFolder":
                if load_log:
                    with log.open("ab") as output: output.write(load_log)
                return 200, ""
            if path in ("/", "/Settings/Update"): return 200, ""
            self.fail("unexpected network/API request in mock: " + path)
        def sleep(seconds):
            if seconds == 20:
                events["monitor_iterations"] += 1
                if fresh_after is not None and events["monitor_iterations"] == fresh_after:
                    f.write(f.assets / "Toy.prefab", final)
                    with log.open("ab") as output: output.write(b"current process: Finished post-export\n")
                    events["completion_logged"] = True
                if events["monitor_iterations"] > 6:
                    raise AssertionError("stage waited indefinitely after authored request completion")
        input_state = provenance.input_state
        def capture(*args, **kwargs):
            kwargs["fingerprints"] = f.fingerprints
            return input_state(*args, **kwargs)
        complete = provenance.complete
        def certify(*args, **kwargs):
            events["completed_at"] = events["monitor_iterations"]
            self.assertFalse((f.export / "EXPORT_DONE").exists(), "completion marker precedes provenance snapshot")
            result = complete(*args, **kwargs)
            self.assertTrue((f.export / provenance.RECEIPT).is_file())
            return result
        def kill(_server):
            events["stop_calls"] += 1; server.returncode = 0
        args = [str(STAGE), "--exe", str(f.tool), "--game", str(f.dump), "--out", str(f.export),
                "--min-disk", min_disk, "--min-commit", "0", "--heap-limit-gb", "0"]
        real_print = print
        def printer(*values, **kwargs):
            if broken_stop and values and "STOP server" in str(values[0]): raise BrokenPipeError("authored closed stdout")
            return real_print(*values, **kwargs)
        class SynchronousThread:
            def __init__(self, target, **_kwargs): self.target = target
            def start(self): self.target()
            def is_alive(self): return False
            def join(self, _timeout=None): pass
        with contextlib.ExitStack() as stack:
            if synchronous_load: stack.enter_context(mock.patch.object(stage.threading, "Thread", SynchronousThread))
            if export_timeout is not None: stack.enter_context(mock.patch.object(stage, "EXPORT_TIMEOUT_S", export_timeout))
            for patch in (mock.patch.object(stage.subprocess, "Popen", side_effect=start),
                          mock.patch.object(stage, "http", side_effect=http),
                          mock.patch.object(stage.time, "sleep", side_effect=sleep),
                          mock.patch.object(stage, "memory_gb", return_value=(64, 64)),
                          mock.patch.object(stage, "mem_text", return_value="authored process"),
                          mock.patch.object(stage.osutil, "kill_tree", side_effect=kill),
                          mock.patch.object(stage.export_provenance, "input_state", side_effect=capture),
                          mock.patch.object(stage.export_provenance, "complete", side_effect=certify),
                          mock.patch.object(stage.paths, "CFG", {}), mock.patch.object(sys, "argv", args),
                          mock.patch.object(stage.shutil, "disk_usage", return_value=SimpleNamespace(free=free_gb * 2 ** 30)),
                          mock.patch("builtins.print", side_effect=printer),
                          contextlib.redirect_stdout(io.StringIO()), warnings.catch_warnings()): stack.enter_context(patch)
            warnings.simplefilter("ignore", ResourceWarning)
            error = None
            try: stage.main()
            except (SystemExit, BrokenPipeError) as failure: error = failure
        return events, error, final

    def test_failed_export_request_cannot_finish_even_with_completion_log(self):
        f = self.fixture()
        events, error, _final = self.stage_run(f, fresh_after=1, request_status=1)
        # The request reports failure from its start, so the fresh completion line is logged while it has failed.
        self.assertTrue(events["completion_logged"], "fixture did not reach the overlapping failure/completion state")
        self.assertIsNotNone(error, "nonzero export request status was ignored")
        self.assertIsNone(events["completed_at"], "failed request was given a provenance receipt")
        self.assertFalse((f.export / "EXPORT_DONE").exists())
        self.assertFalse((f.export / provenance.RECEIPT).exists())

    def test_stale_completion_signal_does_not_certify_partial_async_export(self):
        f = self.fixture()
        events, error, final = self.stage_run(f, fresh_after=3, request_status=0)
        self.assertIsNone(error)
        self.assertEqual(events["completed_at"], 3, "old log line certified an incomplete current export")
        self.assertEqual((f.assets / "Toy.prefab").read_bytes(), final)
        self.assertTrue((f.export / provenance.RECEIPT).is_file())
        self.assertTrue((f.export / "EXPORT_DONE").is_file())

    def test_request_success_without_fresh_completion_cannot_certify_old_log(self):
        f = self.fixture()
        # A successful HTTP helper can return before the async server export finishes. If no new completion ever arrives,
        # make the server fail after a bounded number of authored polls rather than let the fixture hang.
        with self.assertRaisesRegex(AssertionError, "waited indefinitely"):
            self.stage_run(f, fresh_after=None, request_status=0)
        self.assertFalse((f.export / "EXPORT_DONE").exists())
        self.assertFalse((f.export / provenance.RECEIPT).exists())

    def test_missing_completion_log_stops_at_the_export_deadline_without_receipt(self):
        f = self.fixture()
        events, error, _final = self.stage_run(f, fresh_after=None, request_status=0, export_timeout=0)
        self.assertRegex(str(error), "did not log the end of the export")
        self.assertEqual(events["stop_calls"], 1)
        self.assertFalse((f.export / "EXPORT_DONE").exists())
        self.assertFalse((f.export / provenance.RECEIPT).exists())

    def test_server_is_stopped_even_when_the_status_line_cannot_be_written(self):
        f = self.fixture()
        events, error, _final = self.stage_run(f, fresh_after=None, request_status=0, export_timeout=0, broken_stop=True)
        self.assertIsInstance(error, BrokenPipeError)
        self.assertEqual(events["stop_calls"], 1)
        self.assertFalse((f.export / provenance.RECEIPT).exists())

    def test_disk_below_the_floor_refuses_before_starting_the_exporter(self):
        f = self.fixture()
        events, error, _final = self.stage_run(f, min_disk="2", free_gb=1)
        self.assertRegex(str(error), "AssetRipper was not started")
        self.assertFalse(events["server_started"])
        self.assertFalse((f.export / provenance.RECEIPT).exists())

    def test_fast_load_out_of_memory_is_not_lost_at_fresh_export_boundary(self):
        f = self.fixture()
        events, error, _final = self.stage_run(f, fresh_after=1, request_status=0,
                                             load_log=b"current load: OutOfMemoryException in asset decoding\n",
                                             synchronous_load=True)
        self.assertIsNotNone(error, "a fast completed load's OOM line was not checked")
        self.assertIsNone(events["completed_at"])
        self.assertFalse((f.export / "EXPORT_DONE").exists())
        self.assertFalse((f.export / provenance.RECEIPT).exists())


if __name__ == "__main__":
    unittest.main()
