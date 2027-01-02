"""The choice between DOTween Pro and the free DOTween (setup/lib/tween_route.py), with made-up files only: who decides, what is kept,
and that parts of both never meet in a checkout, a player or a package."""
import contextlib
import importlib.util
import io
import json
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import types
import unittest
from unittest import mock
import zlib

ROOT = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT / "setup/lib"), str(ROOT / "setup/stages")]
import android_app
import paths
import script_types
import tween_route as route


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, ROOT / path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


setup = load("lustre_setup_for_routes", "setup/setup.py")
product = load("product_for_routes", "setup/stages/product.py")
release = load("release_for_routes", "setup/stages/release.py")


class Case(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        nothing = mock.patch.object(route, "purchase_candidates", return_value=[(self.root / "store", ["DOTween Pro.unitypackage"])])
        nothing.start()
        self.addCleanup(nothing.stop)

    def put(self, name, data=b"made up"):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
        return path

    def player(self, name, free, manifest=""):
        self.put(name + "/Lustre.x86_64")
        self.put(name + "/Lustre_Data/Managed/DOTween.dll")
        if not free:
            self.put(name + "/Lustre_Data/Managed/DOTweenPro.dll")
        self.put(name + "/Lustre_Data/StreamingAssets/Lustre/editlayer/manifest.tsv", ("# made up\nlabel\tlustre-1\n" + manifest).encode())
        return self.root / name

    def pack(self, name, *keys):
        return self.put(name, zlib.compress(json.dumps({"scripts": dict.fromkeys(keys, {})}).encode()))


class DecisionTests(Case):
    def decide(self, config=None, state=None, wanted=None):
        return route.decide(self.root / "project", config or {}, state, wanted)

    def test_a_purchase_means_pro_and_none_means_free(self):
        self.assertEqual(self.decide(), route.FREE)
        self.put("store/DOTween Pro.unitypackage")
        self.assertEqual(self.decide(), route.PRO)
        self.assertEqual(self.decide({"dotween_pro": "/my/DOTween Pro.unitypackage"}), route.PRO)
        self.assertEqual(self.decide(wanted=route.FREE), route.FREE)

    def test_the_written_answer_stays_when_a_purchase_turns_up(self):
        config = {route.KEY: self.decide()}
        self.put("store/DOTween Pro.unitypackage")
        self.assertEqual(self.decide(config), route.FREE)
        self.assertEqual(self.decide(config, wanted=route.PRO), route.PRO)        # nothing is made yet: still free to choose

    def test_a_checkout_that_is_set_up_does_not_change_over(self):
        self.put("project/" + route.FREE_LIBRARY)
        with self.assertRaisesRegex(ValueError, "set up with the free DOTween and cannot change to DOTween Pro: use a new clone"):
            self.decide(wanted=route.PRO)
        self.put("project/Assets/DOTweenProSources/Made.cs")                      # (Pro's package brings DOTween.dll too)
        self.assertEqual(self.decide(), route.PRO)
        with self.assertRaisesRegex(ValueError, "cannot change to the free DOTween"):
            self.decide({route.KEY: route.FREE})

    def test_finished_stages_count_before_the_package_is_installed(self):
        self.assertEqual(self.decide(state={"normalise": {}}), route.PRO)         # a checkout from before there was a choice
        self.assertEqual(self.decide(state={"normalise": {}, "dotween_standard": {}}), route.FREE)
        self.put("project/Assets/DOTweenProSources/Made.cs")
        with self.assertRaisesRegex(ValueError, "parts of both"):
            self.decide(state={"dotween_standard": {}})

    def test_an_unknown_answer_is_refused(self):
        with self.assertRaisesRegex(ValueError, "dotween_route is 'both'"):
            self.decide({route.KEY: "both"})


class SetupTests(Case):
    def test_each_route_has_its_own_stage_in_its_own_place(self):
        pro, free = setup.names_of(route.PRO), setup.names_of(route.FREE)
        self.assertEqual(pro[pro.index("wwise"):][:5], ["wwise", "normalise", "merge", "dotween_pro", "startup"])
        self.assertEqual(free[free.index("wwise"):][:5], ["wwise", "dotween_standard", "normalise", "merge", "startup"])
        for which, names in ((route.PRO, pro), (route.FREE, free)):
            self.assertEqual([s[0] for s in setup.build_stages(which)], names)

    def test_the_archive_is_fetched_only_when_asked_for(self):
        def command(*options):
            return next(s[2][0] for s in setup.build_stages(route.FREE, *options) if s[0] == "dotween_standard")
        self.assertNotIn("--download", command())
        self.assertIn("--download", command(True))

    def test_setup_says_and_writes_its_answer(self):
        config = self.root / "config.json"
        for argument, answer, said in (("--dotween", "free", "No release can be made"), ("--dotween-pro", "pro", "as in the released Lustre")):
            with self.subTest(argument), mock.patch.object(paths, "PROJECT", str(self.root / "project")), \
                    mock.patch.object(paths, "CONFIG_PATH", str(config)), mock.patch.object(paths, "CFG", {}), \
                    mock.patch.object(sys, "argv", ["setup.py", argument, str(self.put("package")), "--work", str(self.root / "work"), "--plan"]), \
                    contextlib.redirect_stdout(io.StringIO()) as out:
                config.unlink(missing_ok=True)
                with contextlib.suppress(SystemExit):
                    setup.main()
                self.assertIn(said, out.getvalue())
                self.assertEqual(json.loads(config.read_text())[route.KEY], answer)

    def test_a_stage_does_not_run_in_the_other_routes_checkout(self):
        with mock.patch.object(route, "current", return_value=route.PRO):
            route.need(route.PRO, "dotween_pro")
            with self.assertRaisesRegex(SystemExit, "set up with DOTween Pro"):
                route.need(route.FREE, "dotween_standard")

    def test_neither_route_writes_a_tracked_file(self):
        """Unity's defines are the same for both: no source asks for DOTWEENPRO, and both settings files stay as they are in git."""
        found = subprocess.run(["git", "-C", str(ROOT), "grep", "-l", "-w", "DOTWEENPRO", "--", "*.cs", "*.asmdef", "*.rsp", "*defines.txt"],
                               capture_output=True, text=True)
        self.assertEqual(found.stdout.split(), [])
        for name in (*route.PRO_FOLDERS, route.FREE_LIBRARY):
            ignored = subprocess.run(["git", "-C", str(ROOT), "check-ignore", "-q", "--no-index", name + "/x" if name in route.PRO_FOLDERS else name])
            self.assertEqual(ignored.returncode, 0, name)

    def test_the_games_components_keep_their_names_with_pro(self):
        scripts = self.root / "Scripts"
        for index, assembly in enumerate(script_types.GAME_ASSEMBLIES):
            self.put("Scripts/%s/Made%d.cs" % (assembly, index), b"public class Made%d : MonoBehaviour { }" % index)
            self.put("Scripts/%s/Made%d.cs.meta" % (assembly, index), b"fileFormatVersion: 2\nguid: %032x\n" % (index + 1))
        self.put("Scripts/Assembly-CSharp/DG/Tweening/DOTweenAnimation.cs", b"namespace DG.Tweening { public class DOTweenAnimation : ABSAnimationComponent { } }")
        self.put("Scripts/Assembly-CSharp/DG/Tweening/DOTweenAnimation.cs.meta", b"fileFormatVersion: 2\nguid: " + b"f" * 32 + b"\n")
        rows = {free: next(r for r in script_types.read(scripts, free) if r["Guid"] == "f" * 32) for free in (False, True)}
        self.assertEqual(rows[False], {"Guid": "f" * 32, "Assembly": "Assembly-CSharp", "Targets": ["DG.Tweening.DOTweenAnimation"]})
        self.assertEqual(rows[True]["Migration"], "Lustre.Animation.SceneTween")


class PlayerTests(Case):
    def of(self, player):
        return release.route_of_player(str(player))

    def test_a_player_says_what_it_was_built_with(self):
        self.assertEqual(self.of(self.player("released", False)), route.PRO)
        self.assertEqual(self.of(self.player("own", True, "dotween\tfree\n")), route.FREE)

    def test_parts_of_both_are_refused(self):
        with self.assertRaisesRegex(ValueError, "assemblies of DOTween Pro and the edit layer of the free DOTween"):
            self.of(self.player("one", False, "dotween\tfree\n"))
        with self.assertRaisesRegex(ValueError, "assemblies of the free DOTween and the edit layer of DOTween Pro"):
            self.of(self.player("other", True))
        mixed = self.player("third", True, "dotween\tfree\n")
        self.put("third/Lustre_Data/StreamingAssets/Lustre/editlayer/DOTweenPro.Scripts.dll")
        with self.assertRaisesRegex(ValueError, "a file of DOTween Pro"):
            self.of(mixed)

    def test_a_pack_has_both_of_lustres_layouts_or_neither(self):
        self.assertEqual(route.pack_route(self.pack("a", "Assembly-CSharp||Made")), route.PRO)
        self.assertEqual(route.pack_route(self.pack("b", *route.MIGRATION)), route.FREE)
        with self.assertRaisesRegex(ValueError, "only one"):
            route.pack_route(self.pack("c", route.MIGRATION[0]))

    def test_the_release_refuses_the_free_route(self):
        player = self.player("own", True, "dotween\tfree\n")
        self.put("own/Lustre_Data/StreamingAssets/AssetAssistant/Dpr.bin")
        def run(*options):
            with mock.patch.object(sys, "argv", ["release.py", "--dev", "--player", str(player), *options]), mock.patch.object(release, "TARGET", "linux64"), \
                    mock.patch.object(release, "new_staging", return_value=str(self.root / "staging")), \
                    mock.patch.object(release, "make_package", side_effect=RuntimeError("the package is made")), \
                    contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()):
                release.main()
        with self.assertRaisesRegex(SystemExit, "a released Lustre is built with DOTween Pro"):
            run()
        with self.assertRaisesRegex(RuntimeError, "the package is made"):
            run("--free-dotween")
        self.assertEqual(release.free_note(route.PRO), [])
        self.assertIn("free DOTween", release.free_note(route.FREE)[0])

    def test_a_phone_app_refuses_the_free_route_and_mixed_sources(self):
        desktop = self.player("own", True, "dotween\tfree\n")
        converter = "own/Lustre_Data/StreamingAssets/Lustre/converter/scripts.pack"
        def run(free, *keys):
            self.pack(converter, *keys)
            self.put("own/Lustre_Data/StreamingAssets/Lustre/converter/shaders.pack")
            with mock.patch.object(product, "references", types.SimpleNamespace(make=mock.Mock()), create=True):
                return product.phone_converter(str(self.root / "phone"), str(desktop), str(desktop), free_dotween=free)
        with self.assertRaisesRegex(SystemExit, "one was built with the free DOTween, the other with DOTween Pro"):
            run(True, "Assembly-CSharp||Made")
        with self.assertRaisesRegex(SystemExit, "a released Lustre is built with DOTween Pro"):
            run(False, *route.MIGRATION)
        self.assertFalse((self.root / "phone").exists())

    def test_the_finished_app_is_read_for_its_route(self):
        import zipfile
        for said, free in (("label\tx\n", False), ("label\tx\ndotween\tfree\n", True)):
            app = self.root / "app.apk"
            with zipfile.ZipFile(app, "w") as z:
                z.writestr(android_app.MANIFEST, said)
            with zipfile.ZipFile(app) as z:
                self.assertEqual(android_app.free_tweens(z), free)
        self.assertFalse(android_app.foreign("assets/Lustre/editlayer/DOTweenPro.Scripts.dll"))


if __name__ == "__main__":
    unittest.main()
