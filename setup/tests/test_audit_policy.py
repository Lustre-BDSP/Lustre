"""Authored audit reports and stage receipts; no game, SDK or Unity inputs."""
import copy
import importlib.util
import json
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest import mock

SOURCE = Path(__file__).resolve().parents[1] / "lib/audit_policy.py"
spec = importlib.util.spec_from_file_location("lustre_audit_policy_fixture", SOURCE)
audit = importlib.util.module_from_spec(spec)
spec.loader.exec_module(audit)

REPORT = """BDSP full audit authored fixture
PREFAB MISSING 2 Assets/With Space.prefab
SCENE MISSING 1 Assets/Old.unity
SO MISSING SCRIPT Assets/Config.asset (type null)
PINK Assets/Runtime.mat
TOTAL prefabs 3 (with missing scripts 1), scenes 2 (1), ScriptableObjects missing script 1, pink materials 1
BDSP_FULL_AUDIT_DONE
"""


def h(*paths):
    return [audit.path_hash(p) for p in paths]


def policy():
    return {"Format": 2, "AssetCounts": {"Prefabs": 3, "Scenes": 2}, "Rules": [
        {"Kind": "prefab_missing", "Count": 2, "Reason": "authored component fixture", "PathHashes": h("Assets/With Space.prefab")},
        {"Kind": "scene_missing", "Count": 1, "Reason": "authored scene fixture", "PathHashes": h("Assets/Old.unity")},
        {"Kind": "scriptable_missing", "Count": 1, "ReportedType": "null", "Reason": "authored type fixture", "PathHashes": h("Assets/Config.asset")},
        {"Kind": "pink_material", "Count": 1, "Reason": "authored material fixture", "PathHashes": h("Assets/Runtime.mat")}]}


class AuditPolicyTests(unittest.TestCase):
    def test_exact_findings_accept_reordered_rows_and_crlf(self):
        rows = REPORT.splitlines()
        report = "\r\n".join(rows[:1] + list(reversed(rows[1:5])) + rows[5:]) + "\r\n"
        self.assertEqual(audit.check_report(report, policy()), {"Findings": 4, "Prefabs": 3, "Scenes": 2})

    def test_new_gone_changed_count_and_changed_type_each_fail(self):
        cases = [
            (REPORT.replace("Assets/With Space.prefab", "Assets/Other.prefab"), "NEW"),
            (REPORT.replace("PINK Assets/Runtime.mat\n", "").replace("pink materials 1", "pink materials 0"), "GONE"),
            (REPORT.replace("PREFAB MISSING 2", "PREFAB MISSING 3"), "NEW"),
            (REPORT.replace("(type null)", "(type MonoBehaviour)"), "NEW"),
            (REPORT.replace("PINK Assets/Runtime.mat", "PINK Assets/Runtime.mat\nPINK Assets/Extra.mat").replace("pink materials 1", "pink materials 2"), "NEW")]
        for report, message in cases:
            with self.subTest(message=message, report=report), self.assertRaisesRegex(ValueError, message):
                audit.check_report(report, policy())

    def test_new_finding_names_its_path_and_gone_one_only_its_hash(self):
        report = REPORT.replace("Assets/With Space.prefab", "Assets/Other.prefab")
        with self.assertRaises(ValueError) as e:
            audit.check_report(report, policy())
        self.assertIn("Assets/Other.prefab", str(e.exception))
        self.assertNotIn("Assets/With Space.prefab", str(e.exception))
        self.assertIn(audit.path_hash("Assets/With Space.prefab"), str(e.exception))

    def test_mod_layers_vary_only_total_prefab_count(self):
        report = REPORT.replace("TOTAL prefabs 3", "TOTAL prefabs 13")
        with self.assertRaisesRegex(ValueError, "asset counts"):
            audit.check_report(report, policy())
        self.assertEqual(audit.check_report(report, policy(), allow_variable_prefabs=True)["Prefabs"], 13)
        with self.assertRaisesRegex(ValueError, "asset counts"):
            audit.check_report(report.replace("scenes 2", "scenes 3"), policy(), allow_variable_prefabs=True)
        with self.assertRaisesRegex(ValueError, "NEW"):
            audit.check_report(report.replace("PREFAB MISSING 2", "PREFAB MISSING 3"), policy(), allow_variable_prefabs=True)

    def test_incomplete_unknown_duplicate_and_inconsistent_reports_fail(self):
        reports = [REPORT.replace("BDSP_FULL_AUDIT_DONE", ""), REPORT.replace("BDSP full audit authored fixture\n", ""),
                   REPORT.replace("PINK Assets/Runtime.mat", "UNREVIEWED ROW"),
                   REPORT.replace("PINK Assets/Runtime.mat", "PINK Assets/Runtime.mat\nPINK Assets/Runtime.mat"),
                   REPORT.replace("with missing scripts 1", "with missing scripts 2"),
                   REPORT.replace("TOTAL prefabs 3", "TOTAL prefabs 0"),
                   REPORT.replace("Assets/Config.asset", "Assets/../Config.asset")]
        for report in reports:
            with self.subTest(report=report), self.assertRaises(ValueError):
                audit.check_report(report, policy())

    def test_policy_requires_review_reasons_unique_rules_and_valid_counts(self):
        cases = []
        p = policy(); p["Rules"].append(copy.deepcopy(p["Rules"][0])); cases.append(p)
        p = policy(); p["Rules"][0]["Reason"] = ""; cases.append(p)
        p = policy(); p["Rules"][0]["Count"] = True; cases.append(p)
        p = policy(); p["Rules"][0]["PathHashes"] = ["Assets/With Space.prefab"]; cases.append(p)
        p = policy(); p["Format"] = 1; cases.append(p)
        p = policy(); p["AssetCounts"]["Scenes"] = 0; cases.append(p)
        for p in cases:
            with self.subTest(policy=p), self.assertRaises(ValueError):
                audit.check_report(REPORT, p)

    def run_stage(self, folder, stale_import=False, stale_audit=False, incomplete=False):
        folder = Path(folder)
        audit_dir = folder / "audit"; audit_dir.mkdir()
        data = folder / "data"; data.mkdir()
        (data / "audit_allowances.json").write_text(json.dumps(policy()))
        import_report = "scriptCompilationFailed False\nSHADERS 85 loaded, 0 with errors\nBDSP_IMPORT_REPORT_DONE\n"
        (audit_dir / "import_report.txt").write_text(import_report)
        output = audit_dir / "audit_fixture.txt"
        output.write_text(REPORT.replace("authored fixture", "previous receipt"))

        def run(method, marker=None, **options):
            self.assertIsNone(marker)
            self.assertTrue(options["quit_after"])
            if method == "BdspAudit.ImportReport":
                if not stale_import:
                    (audit_dir / "import_report.txt").write_text("BDSP import report authored\n" + import_report)
            elif method == "BdspAudit.FullAudit":
                if not stale_audit:
                    output.write_text(REPORT.replace("BDSP_FULL_AUDIT_DONE", "") if incomplete else REPORT)
            else:
                self.fail("Unexpected Unity invocation " + method)
            return True

        fake_paths = SimpleNamespace(SETUP_DATA=str(data), CFG={}, work=lambda *parts: str(folder.joinpath(*parts)))
        spec = importlib.util.spec_from_file_location("verify_stage_fixture", SOURCE.parents[1] / "stages/verify.py")
        stage = importlib.util.module_from_spec(spec)
        with mock.patch.dict(sys.modules, {"paths": fake_paths, "unity": SimpleNamespace(run=run), "audit_policy": audit}), \
                mock.patch.object(sys, "path", list(sys.path)), mock.patch.object(sys, "argv", ["verify.py", "--no-play"]):
            spec.loader.exec_module(stage)
            stage.main()

    def test_stage_accepts_fresh_overwritten_receipts_without_log_markers(self):
        with tempfile.TemporaryDirectory() as folder:
            self.run_stage(folder)

    def test_stage_refuses_stale_import_stale_audit_and_incomplete_audit(self):
        for options, message in (({"stale_import": True}, "ImportReport failed"),
                                 ({"stale_audit": True}, "fresh report"),
                                 ({"incomplete": True}, "Incomplete native")):
            with tempfile.TemporaryDirectory() as folder, self.subTest(options=options), self.assertRaisesRegex(SystemExit, message):
                self.run_stage(folder, **options)


if __name__ == "__main__":
    unittest.main()
