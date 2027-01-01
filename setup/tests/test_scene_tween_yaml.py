"""Editor cutover tests from authored Unity YAML and asset-side scene binding requirements."""
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "lib"))
import scene_tween_yaml as tween
import script_bindings
import script_types

OLD = "1" * 32
OLD_MANAGER = "2" * 32
NEW = "3" * 32
NEW_MANAGER = "4" * 32
SCRIPT = "  m_Script: {fileID: 11500000, guid: %s, type: 3}\n"
HEAD = "%YAML 1.1\n--- !u!114 &-70\nMonoBehaviour:\n"
ANIMATION = """  m_GameObject: {fileID: 10}
  m_Enabled: 1
  m_EditorClassIdentifier: Assembly-CSharp::DG.Tweening.DOTweenAnimation
  target: {fileID: 11, guid: 55555555555555555555555555555555, type: 2}
  targetGO: {fileID: 12}
  targetIsSelf: 0
  animationType: 6
  targetType: 3
  forcedTargetType: 0
  isActive: 1
  isValid: 1
  tweenTargetIsTargetGO: 1
  isSpeedBased: 0
  useTargetAsV3: 0
  updateType: 0
  optionalBool0: 1
  optionalInt0: 10
  optionalFloat0: 42
  optionalRotationMode: 0
  isFrom: 0
  isRelative: 0
  isIndependentUpdate: 1
  easeType: 37
  loopType: 1
  hasOnStart: 0
  hasOnPlay: 0
  hasOnUpdate: 0
  hasOnStepComplete: 0
  hasOnTweenCreated: 0
  endValueV3: {x: 2, y: 3, z: 0}
  endValueFloat: 0.6
  endValueColor: {r: 0.4, g: 0.2, b: 0.1, a: 0.7}
  duration: 0.35
  delay: 0.15
  autoPlay: 0
  autoKill: 0
  id: 'test: tween'
  loops: 4
  easeCurve:
    serializedVersion: 2
    m_Curve: []
  hasOnComplete: 1
  onComplete:
    m_PersistentCalls:
      m_Calls:
      - m_Target: {fileID: -9}
        m_TargetAssemblyTypeName: Game.Listener, Assembly-CSharp
        m_MethodName: Finished
        m_Mode: 2
        m_Arguments:
          m_ObjectArgument: {fileID: 15}
        m_CallState: 2
  hasOnRewind: 1
  onRewind:
    m_PersistentCalls:
      m_Calls:
      - m_Target: {fileID: 16}
        m_MethodName: ResetBadge
        m_CallState: 2
"""
LIFECYCLE = """--- !u!114 &33
MonoBehaviour:
  m_GameObject: {fileID: 10}
  m_Enabled: 0
""" + SCRIPT % OLD_MANAGER + """  preset: 0
  onEnableBehaviour: 0
  onDisableBehaviour: 0
"""


class EditorAnimationMigrationTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.asset = self.root / "Assets/Fixture.prefab"
        self.path = "Assets/Fixture.prefab"
        self.asset.parent.mkdir()
        self.sources = [{"Guid": guid, "Targets": [kind], "Migration": kind} for guid, kind in
                        ((OLD, tween.SCENE_TWEEN), (OLD_MANAGER, tween.SCENE_LIFECYCLE))]
        self.catalog = [{"Guid": guid, "Type": kind, "FileId": 11500000} for guid, kind in
                        ((NEW, tween.SCENE_TWEEN), (NEW_MANAGER, tween.SCENE_LIFECYCLE))]

    def plan(self, body):
        self.asset.write_bytes(body)
        return script_bindings.plan(self.root, self.sources, self.catalog, [self.path])

    def asset_with_guid(self, name, guid, data):
        path = self.asset.parent / name
        path.write_bytes(data)
        path.with_name(path.name + ".meta").write_text("fileFormatVersion: 2\nguid: " + guid + "\n")
        return "Assets/" + name

    def test_override_only_scene_resolves_a_nested_prefab_alias(self):
        base, variant, other = ("5" * 32, "6" * 32, "7" * 32)
        files = [self.asset_with_guid("Base.prefab", base, (HEAD + SCRIPT % OLD + ANIMATION).encode())]
        alias = (f"--- !u!114 &19 stripped\nMonoBehaviour:\n  m_CorrespondingSourceObject: "
                 f"{{fileID: -70, guid: {base}, type: 3}}\n")
        instance = ("--- !u!1001 &90\nPrefabInstance:\n  m_Modification:\n    m_Modifications:\n"
                    f"    - target: {{fileID: 19, guid: {variant}, type: 3}}\n"
                    "      propertyPath: duration\n      value: 2\n      objectReference: {fileID: 0}\n"
                    f"    - target: {{fileID: -70, guid: {base}, type: 3}}\n"
                    "      propertyPath: easeType\n      value: 1\n      objectReference: {fileID: 0}\n"
                    f"    - target: {{fileID: -70, guid: {other}, type: 3}}\n"
                    "      propertyPath: duration\n      value: 99\n      objectReference: {fileID: 0}\n")
        files.append(self.asset_with_guid("Variant.prefab", variant, alias.encode()))
        files.append(self.asset_with_guid("Scene.unity", "8" * 32, instance.encode()))
        record = script_bindings.plan(self.root, self.sources, self.catalog, files)
        self.assertEqual(record["References"], 1)
        self.assertEqual([r["Count"] for r in record["Changes"]], [1, 0])
        backup = self.root / "Backup"
        script_bindings.apply(record, self.root, backup)
        actual = (self.root / files[-1]).read_text()
        self.assertIn("propertyPath: seconds\n      value: 2", actual)
        self.assertIn("propertyPath: easing\n      value: 1", actual)
        self.assertIn("propertyPath: useEasingCurve\n      value: 0", actual)
        self.assertIn("propertyPath: duration\n      value: 99", actual)
        script_bindings.rollback(backup, self.root)
        self.assertEqual((self.root / files[-1]).read_text(), instance)
        replay = script_bindings.plan(self.root, self.sources, self.catalog, files)
        (self.root / (files[1] + ".meta")).write_text("guid: " + "9" * 32)
        with self.assertRaisesRegex(ValueError, "input changed since planning"):
            script_bindings.apply(replay, self.root, self.root / "Rejected")
        self.assertFalse((self.root / "Rejected").exists())
        self.assertEqual((self.root / files[0]).read_bytes(), (HEAD + SCRIPT % OLD + ANIMATION).encode())

    def test_prefab_override_preflight_rejects_an_unverified_animation_kind_change(self):
        base = "5" * 32
        first = self.asset_with_guid("Base.prefab", base, (HEAD + SCRIPT % OLD + ANIMATION).encode())
        overrides = ("--- !u!1001 &90\nPrefabInstance:\n  m_Modification:\n    m_Modifications:\n"
                     f"    - target: {{fileID: -70, guid: {base}, type: 3}}\n"
                     "      propertyPath: animationType\n      value: 12\n      objectReference: {fileID: 0}\n")
        second = self.asset_with_guid("Scene.unity", "8" * 32, overrides.encode())
        with self.assertRaisesRegex(ValueError, "unsupported scene animation override animationType"):
            script_bindings.plan(self.root, self.sources, self.catalog, [first, second])
        self.assertEqual((self.root / second).read_text(), overrides)
        self.assertIn((SCRIPT % OLD).encode(), (self.root / first).read_bytes())

    def test_completion_and_rewind_retarget_only_the_migrated_component(self):
        other = "5" * 32
        target = self.asset_with_guid("Target.prefab", other, (HEAD + SCRIPT % OLD + ANIMATION).encode())
        call = ANIMATION.replace("m_Target: {fileID: -9}", f"m_Target: {{fileID: -70, guid: {other}, type: 3}}")
        call = call.replace("m_MethodName: Finished", "m_MethodName: DOPlayForward").replace("m_Mode: 2", "m_Mode: 1")
        call = call.replace("m_TargetAssemblyTypeName: Game.Listener, Assembly-CSharp",
                            "m_TargetAssemblyTypeName: DG.Tweening.DOTweenAnimation, Assembly-CSharp")
        call = call.replace("m_Target: {fileID: 16}\n        m_MethodName: ResetBadge",
                            "m_Target: {fileID: -70}\n        m_MethodName: DORewind\n        m_Mode: 0")
        caller = self.asset_with_guid("Caller.prefab", "6" * 32, (HEAD + SCRIPT % OLD + call).encode())
        record = script_bindings.plan(self.root, self.sources, self.catalog, [caller, target])
        script_bindings.apply(record, self.root, self.root / "Backup")
        result = (self.root / caller).read_text()
        self.assertIn("m_MethodName: Play", result)
        self.assertIn("m_MethodName: Rewind", result)
        self.assertEqual(result.count("m_TargetAssemblyTypeName: Lustre.Animation.SceneTween, Lustre.Player"), 2)
        unchanged = (self.root / target).read_text()
        self.assertIn("m_TargetAssemblyTypeName: Game.Listener, Assembly-CSharp", unchanged)
        self.assertIn("m_MethodName: Finished", unchanged)
        self.assertIn("m_ObjectArgument: {fileID: 15}", result)

    def test_unsupported_callback_on_a_migrated_component_fails_preflight(self):
        body = ANIMATION.replace("m_Target: {fileID: -9}", "m_Target: {fileID: -70}")
        body = body.replace("m_MethodName: Finished", "m_MethodName: DOPlayForward")
        with self.assertRaisesRegex(ValueError, "unsupported persistent callback"):
            self.plan((HEAD + SCRIPT % OLD + body).encode())

    def test_callback_recovers_type_when_stripped_source_is_missing(self):
        source = ANIMATION.replace("m_MethodName: Finished", "m_MethodName: DOPlayForward")
        source = source.replace("Game.Listener, Assembly-CSharp", "DG.Tweening.DOTweenAnimation, DOTweenPro")
        source = source.replace("m_Mode: 2", "m_Mode: 1")
        proxy = (f"--- !u!114 &-9 stripped\nMonoBehaviour:\n"
                 f"  m_CorrespondingSourceObject: {{fileID: 8, guid: {'7' * 32}, type: 3}}\n")
        plan = self.plan((HEAD + SCRIPT % OLD + source + proxy).encode())
        script_bindings.apply(plan, self.root, self.root / "Backup")
        self.assertIn("m_MethodName: Play\n", self.asset.read_text())

    def test_nested_prefab_derives_unserialized_inherited_file_ids(self):
        self.asset.write_bytes((HEAD + SCRIPT % OLD + ANIMATION).encode())
        base_guid, variant_guid, nested_guid = (str(i) * 32 for i in (6, 7, 8))
        self.asset.with_suffix(".prefab.meta").write_text(f"guid: {base_guid}\n")
        variant, nested = (self.asset.with_name(name + ".prefab") for name in ("Variant", "Nested"))
        for path, guid in ((variant, variant_guid), (nested, nested_guid)):
            path.with_suffix(".prefab.meta").write_text(f"guid: {guid}\n")
        variant.write_text(
            f"--- !u!1001 &25\nPrefabInstance:\n  m_SourcePrefab: {{fileID: 100100000, guid: {base_guid}, type: 3}}\n"
        )
        nested.write_text(
            f"--- !u!1001 &93\nPrefabInstance:\n  m_SourcePrefab: {{fileID: 100100000, guid: {variant_guid}, type: 3}}\n"
        )
        scene = self.asset.with_name("Scene.unity")
        target = -70 ^ 25 ^ 93
        scene.write_text(
            f"--- !u!1001 &38\nPrefabInstance:\n  m_Modification:\n    m_Modifications:\n"
            f"    - target: {{fileID: {target}, guid: {nested_guid}, type: 3}}\n"
            f"      propertyPath: endValueColor.r\n      value: 0.625\n      objectReference: {{fileID: 0}}\n"
            f"  m_SourcePrefab: {{fileID: 100100000, guid: {nested_guid}, type: 3}}\n"
        )
        record = script_bindings.plan(self.root, self.sources, self.catalog,
                                      [self.path, "Assets/Variant.prefab", "Assets/Nested.prefab", "Assets/Scene.unity"])
        self.assertEqual([(row["Path"], row["Count"]) for row in record["Changes"]],
                         [(self.path, 1), ("Assets/Scene.unity", 0)])
        script_bindings.apply(record, self.root, self.root / "Backup")
        self.assertIn("propertyPath: colorDestination.r\n      value: 0.625", scene.read_text())

    def test_animation_folder_and_components_have_distinct_valid_guids(self):
        folder = Path(__file__).resolve().parents[2] / "Assets/Scripts/_Ours/Player/Animation"
        paths = (folder.with_suffix(".meta"), folder / "SceneTween.cs.meta", folder / "SceneTweenLifecycle.cs.meta")
        guids = [next(line[6:] for line in path.read_text().splitlines() if line.startswith("guid: ")) for path in paths]
        for guid in guids:
            self.assertRegex(guid, r"^[0-9a-f]{32}$")
        self.assertEqual(len(set(guids)), 3)
        self.assertEqual(guids[1:], ["45240091b2cf4483bd052442e4f08897", "6cc46279aa154419ad18a68c30acdf1d"])

    def test_prefab_migration_preserves_references_callbacks_and_rollback(self):
        unrelated = "--- !u!114 &400\nMonoBehaviour:\n  m_Script: {fileID: 0}\n  duration: 991\n"
        raw = (HEAD + SCRIPT % OLD + ANIMATION + LIFECYCLE + unrelated).replace("\n", "\r\n").encode()
        record = self.plan(raw)
        self.assertEqual((record["Missing"], record["References"]), ([], 2))
        backup = self.root / "Backup"
        script_bindings.apply(record, self.root, backup)
        actual = self.asset.read_bytes()
        self.assertNotIn(b"\n", actual.replace(b"\r\n", b""))
        migrated = actual.decode().replace("\r\n", "\n")
        self.assertTrue(migrated.endswith(unrelated))
        self.assertIn(HEAD + SCRIPT % NEW, migrated)
        for field in ("m_GameObject: {fileID: 10}", "subject: {fileID: 11, guid: " + "5" * 32 + ", type: 2}",
                      "property: 3", "colorDestination: {r: 0.4, g: 0.2, b: 0.1, a: 0.7}",
                      "seconds: 0.35", "wait: 0.15", "loops: 4", "loopType: 1", "easing: 37", "useEasingCurve: 1",
                      "playOnStart: 0", "unscaledTime: 1", "autoKill: 0", "tweenId: 'test: tween'"):
            self.assertIn("  " + field + "\n", migrated)
        start = ANIMATION.index("  onComplete:")
        end = ANIMATION.index("  hasOnRewind:")
        self.assertIn(ANIMATION[start:end].replace("  onComplete:", "  completed:"), migrated)
        self.assertIn(ANIMATION[ANIMATION.index("  onRewind:"):].replace("  onRewind:", "  rewound:"), migrated)
        self.assertIn("--- !u!114 &33\nMonoBehaviour:\n  m_GameObject: {fileID: 10}\n  m_Enabled: 0\n"
                      + SCRIPT % NEW_MANAGER, migrated)
        self.assertNotRegex(migrated, "(animationType|hasOnComplete|onEnableBehaviour|DOTweenAnimation)")
        self.assertEqual(script_bindings.plan(self.root, self.sources, self.catalog, [self.path])["Changes"], [])
        script_bindings.rollback(backup, self.root)
        self.assertEqual(self.asset.read_bytes(), raw)

    def test_shake_and_uniform_scale_values(self):
        shake = ANIMATION.replace("animationType: 6", "animationType: 12").replace("targetType: 3", "targetType: 5")
        scale = ANIMATION.replace("animationType: 6", "animationType: 5").replace("targetType: 3", "targetType: 11")
        for payload, expected in ((shake, (b"property: 8", b"shakeVibrato: 10", b"shakeRandomness: 42",
                                          b"shakeSnapping: 1")),
                                  (scale, (b"property: 1", b"vectorDestination: {x: 0.6, y: 0.6, z: 0.6}"))):
            raw = (HEAD + SCRIPT % OLD + payload).encode()
            record = self.plan(raw)
            after, count = script_bindings.rewrite(raw, record["Changes"][0]["Map"])
            self.assertEqual(count, 1)
            for value in expected:
                self.assertIn(b"  " + value + b"\n", after)

    def test_unknown_bindings_and_missing_target_prevent_any_write(self):
        for body, message in ((ANIMATION.replace("targetType: 3", "targetType: 99"), "unverified animation kind"),
                              (ANIMATION.replace("hasOnStart: 0", "hasOnStart: 1"), "unsupported UnityEvent"),
                              (ANIMATION.replace("targetGO: {fileID: 12}", "targetGO: {fileID: 0}"), "missing animation target"),
                              (ANIMATION + LIFECYCLE.replace("onDisableBehaviour: 0", "onDisableBehaviour: 2"),
                               "unverified activation settings")):
            raw = (HEAD + SCRIPT % OLD + body).encode()
            with self.assertRaisesRegex(ValueError, "Fixture.prefab: object .*" + message):
                self.plan(raw)
            self.assertEqual(self.asset.read_bytes(), raw)

    def test_unavailable_destination_cannot_bind(self):
        self.catalog.clear()
        record = self.plan((HEAD + SCRIPT % OLD + ANIMATION).encode())
        self.assertEqual(record["Missing"], [{"Path": self.path, "SourceGuid": OLD, "Types": [tween.SCENE_TWEEN]}])
        with self.assertRaisesRegex(ValueError, "Incomplete plan"):
            script_bindings.apply(record, self.root, self.root / "Backup")

    def test_stripped_instance_rebinds_without_synthesizing_fields(self):
        raw = (HEAD.replace("&-70", "&-70 stripped") + SCRIPT % OLD +
               "  m_CorrespondingSourceObject: {fileID: 115, guid: " + "7" * 32 + ", type: 3}\n").encode()
        record = self.plan(raw)
        self.assertEqual(script_bindings.rewrite(raw, record["Changes"][0]["Map"]), (raw.replace(OLD.encode(), NEW.encode()), 1))

    def test_asset_export_recovers_legacy_vendor_identity_without_reading_source(self):
        scripts = self.root / "ExportedProject/Assets/Scripts"
        for assembly in (*script_types.GAME_ASSEMBLIES, "DOTweenPro"):
            (scripts / assembly).mkdir(parents=True)
        for assembly, name, guid in (("Assembly-CSharp", "DOTweenAnimation", OLD),
                                     ("DOTweenPro", "DOTweenVisualManager", OLD_MANAGER)):
            meta = scripts / assembly / "DG/Tweening" / (name + ".cs.meta")
            meta.parent.mkdir(parents=True)
            # Neither C# export file is needed to bind the assets.
            meta.write_text("guid: " + guid + "\n", encoding="utf-8")
        blocked = scripts / "DOTweenPro/Unverified.cs.meta"
        blocked.write_text("guid: " + "6" * 32 + "\n", encoding="utf-8")
        rows = script_types.read(scripts, free=True)
        self.assertEqual([(r["Guid"], r["Migration"]) for r in rows if "Migration" in r],
                         [(OLD, tween.SCENE_TWEEN), (OLD_MANAGER, tween.SCENE_LIFECYCLE)])
        self.assertEqual(next(row["Targets"] for row in rows if row["Guid"] == "6" * 32), [])


if __name__ == "__main__":
    unittest.main()
