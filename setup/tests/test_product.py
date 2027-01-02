"""setup/stages/product.py: the game-free check of a product player and the project's own GUIDs for the base .meta files."""
import contextlib
import gzip
import hashlib
import importlib.util
import io
import json
import re
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest import mock
import zipfile
import zlib

STAGES = Path(__file__).resolve().parents[1] / "stages"
sys.path.insert(0, str(STAGES.parent / "lib"))


def load(name):
    spec = importlib.util.spec_from_file_location(name + "_under_test", STAGES / (name + ".py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


product = load("product")
release = load("release")


class DotweenNoticeTests(unittest.TestCase):
    def test_packages_use_the_notice_from_the_staged_project(self):
        with tempfile.TemporaryDirectory() as work:
            root = Path(work)
            staged = root / "staged/Assets/Plugins/Demigiant/DOTween"
            staged.mkdir(parents=True)
            (staged / "readme.txt").write_bytes(b"selected vendor notice\r\n")
            (staged / "DOTween.dll").write_bytes(b"made up")
            checkout = root / "checkout"
            docs = checkout / "docs/licenses"
            docs.mkdir(parents=True)
            for name in ("LICENSE", "THIRD_PARTY.md"):
                (checkout / name).write_bytes(b"project")
            (checkout / "native/shader_compiler/notices/llvm-mingw").mkdir(parents=True)
            (checkout / "native/shader_compiler/notices/llvm-mingw/LICENSE.llvm.txt").write_bytes(b"fixture")
            with mock.patch.object(product.paths, "PROJECT", str(checkout)), \
                    mock.patch.object(release, "shader_convert_stage") as shaders, \
                    mock.patch.dict(sys.modules, {"release": release}):
                shaders.return_value.notices.return_value = {}
                windows = root / "windows"
                product.keep_product_notice(str(root / "staged"), str(windows), "win64")
                source = product.product_notice(str(windows), "win64")
                release.add_licences(str(root / "package"), "win64", dotween_readme=source)
                self.assertEqual((root / "package/DOTween/readme.txt").read_bytes(), b"selected vendor notice\r\n")
                with mock.patch.object(product, "TARGET", "android"):
                    android = root / "android"
                    product.keep_product_notice(str(root / "staged"), str(android), "android")
                    notice = Path(product.product_notice(str(android), "android"))
                    product.phone_licences(str(notice.parents[2]), product.tween_route.FREE)
                    self.assertEqual(notice.read_bytes(), b"selected vendor notice\r\n")
                    notice.unlink()
                    with self.assertRaisesRegex(SystemExit, "lost its notice"):
                        product.phone_licences(str(notice.parents[2]), product.tween_route.FREE)
                # DOTween Pro's package brings a readme.txt too: what is made with it stays as it was
                pro = root / "staged/Assets/Plugins/Demigiant/DOTweenPro"
                pro.mkdir()
                product.keep_product_notice(str(root / "staged"), str(root / "released"), "win64")
                release.add_licences(str(root / "released package"), "win64")
                self.assertFalse((root / "released").exists())
                self.assertFalse((root / "released package/DOTween").exists())


class CheckPlayerTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.player = Path(self.temp.name) / "product_linux64_x"
        self.data = self.player / "Lustre_Data"
        (self.data / "Managed").mkdir(parents=True)
        (self.data / "StreamingAssets/Lustre/colours").mkdir(parents=True)
        (self.data / "StreamingAssets/Lustre/colours/home-fits.tsv").write_text("# fits\n")
        (self.data / "StreamingAssets/Lustre/bootstrap.txt").write_text("Lustre desktop game-free bootstrap v1\n")
        (self.data / "Managed/Lustre.Player.dll").write_bytes(b"owned")
        (self.data / "ScriptingAssemblies.json").write_text('{"names":["Lustre.Player.dll","AkWwise.dll"],"types":[16,16]}')
        (self.data / "RuntimeInitializeOnLoads.json").write_text(json.dumps({"root": [{"assemblyName": "Lustre.Player"}]}))
        (self.data / "level0").write_bytes(b"\0Suspend\0")

    def check(self):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            try:
                product.check_player(str(self.player))
                return True, out.getvalue()
            except SystemExit:
                return False, out.getvalue()

    def test_game_free_player_passes(self):
        ok, out = self.check()
        self.assertTrue(ok, out)

    def test_an_upscaler_lustre_does_not_use_fails(self):
        (self.player / "fsr4").mkdir()
        (self.player / "fsr4/amd_fidelityfx_loader_vk.dll").write_bytes(b"x")
        ok, out = self.check()
        self.assertTrue(ok, out)
        # (Unity's AMD module, Direct3D 12: Lustre 1 had it and closed itself on Windows)
        (self.player / "Lustre.exe").write_bytes(b"x")
        for unused in ("AMDUnityPlugin.dll", "amd_fidelityfx_loader_dx12.dll", "amd_fidelityfx_upscaler_dx12.dll"):
            path = self.player / unused
            path.write_bytes(b"x")
            self.assertEqual(product.unused_upscalers(str(self.player)), [unused])
            self.assertFalse(self.check()[0])
            path.unlink()
        self.assertTrue(self.check()[0])
        (self.player / "nvngx_dlss.dll").write_bytes(b"x")
        self.assertEqual(product.unused_upscalers(str(self.player)), [])

    def test_unitys_amd_module_is_not_in_the_project(self):
        packages = STAGES.parents[1] / "Packages"
        for name in ("manifest.json", "packages-lock.json"):
            self.assertNotIn("com.unity.modules.amd", json.loads((packages / name).read_text())["dependencies"])

    def test_game_assembly_in_managed_fails(self):
        (self.data / "Managed/Assembly-CSharp.dll").write_bytes(b"x")
        ok, out = self.check()
        self.assertFalse(ok)
        self.assertIn("game assembly file", out)

    def test_game_resources_fail(self):
        # (a stand-in name: the real ones are the game's and are kept only as hashes in product.GAME_WORD_HASHES)
        word = b"NotAGameTypeName"
        h = hashlib.sha256(word).hexdigest()[:24]
        (self.data / "resources.assets").write_bytes(b"\0" + word + b"\0 other_identifier \x01")
        with mock.patch.object(product, "GAME_WORD_HASHES", {h}):
            ok, out = self.check()
        self.assertFalse(ok)
        self.assertIn("resources.assets contains a game script name (sha256 %s...)" % h, out)
        self.assertEqual(product.game_words(b"xxNotAGameTypeNamexx", {h}), [])     # (whole identifiers only)

    def test_game_startup_callback_fails(self):
        (self.data / "RuntimeInitializeOnLoads.json").write_text(json.dumps({"root": [{"assemblyName": "Assembly-CSharp"}]}))
        ok, out = self.check()
        self.assertFalse(ok)
        self.assertIn("start-up callback of Assembly-CSharp", out)

    def test_missing_bootstrap_marker_fails(self):
        (self.data / "StreamingAssets/Lustre/bootstrap.txt").unlink()
        ok, _ = self.check()
        self.assertFalse(ok)

    def test_missing_colour_fits_fail(self):
        (self.data / "StreamingAssets/Lustre/colours/home-fits.tsv").unlink()
        ok, out = self.check()
        self.assertFalse(ok)
        self.assertIn("colours/home-fits.tsv", out)


class ProfileHashTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.player = Path(self.temp.name) / "product_linux64_x"
        sa = self.player / "Lustre_Data/StreamingAssets/Lustre"
        (sa / "editlayer").mkdir(parents=True)
        (sa / "generator").mkdir(parents=True)
        (sa / "generator/profiles.tsv").write_text("# id\tname\nbd130\tBD\nsp130\tSP\n")
        self.manifest = sa / "editlayer/manifest.tsv"

    def check(self, lines, without=()):
        self.manifest.write_text("".join(l + "\n" for l in lines))
        with contextlib.redirect_stdout(io.StringIO()):
            try:
                product.check_profiles(str(self.player), without)
                return True
            except SystemExit:
                return False

    def test_every_edition_needs_its_hash(self):
        plain, sp = "sha256:Assembly-CSharp.dll\t" + "a" * 64, "sha256:Assembly-CSharp.dll@sp130\t" + "b" * 64
        self.assertTrue(self.check([plain, sp]))
        self.assertTrue(self.check(["sha256:Assembly-CSharp.dll@bd130\t" + "a" * 64, sp]))
        self.assertFalse(self.check([plain]))         # an edit layer rebuilt after --record
        self.assertFalse(self.check([sp]))

    def test_a_release_can_leave_an_unrecorded_edition_out(self):
        plain = "sha256:Assembly-CSharp.dll\t" + "a" * 64
        self.assertTrue(self.check([plain], without=("sp130",)))
        release.leave_out_editions(str(self.player / "Lustre_Data/StreamingAssets/Lustre/generator"), ["sp130"])
        self.assertTrue(self.check([plain]))         # the package's own table no longer names it
        self.assertEqual((self.player / "Lustre_Data/StreamingAssets/Lustre/generator/profiles.tsv").read_text(), "# id\tname\nbd130\tBD\n")
        with contextlib.redirect_stdout(io.StringIO()), self.assertRaises(SystemExit):
            release.leave_out_editions(str(self.player / "Lustre_Data/StreamingAssets/Lustre/generator"), ["xx999"])

    def test_a_package_naming_the_build_machine_is_found(self):
        with tempfile.TemporaryDirectory() as t:
            root = Path(t)
            (root / "Managed").mkdir()
            (root / "Managed/Clean.dll").write_bytes(b"MZ /_/Library/obj/Clean.pdb\0")
            (root / "Managed/Utf8.dll").write_bytes(b"MZ /build/box/obj/Utf8.pdb\0")
            (root / "Managed/Utf16.dll").write_bytes(b"MZ " + "/build/box/Src/A.cs".encode("utf-16-le"))
            (root / "README.txt").write_text("Start: ./Lustre.sh")
            markers = [w.encode(e) for w in ("/build/box", "someone") for e in ("utf-8", "utf-16-le")]
            self.assertEqual(release.find_private_paths(str(root), markers),
                             [("Managed/Utf16.dll", "/build/box"), ("Managed/Utf8.dll", "/build/box")])
            self.assertTrue(release.private_markers())           # (this machine: the checkout, its drive, home, user name)

    def test_names_links_and_packed_files_are_looked_at_too(self):
        with tempfile.TemporaryDirectory() as t:
            root = Path(t)
            (root / "of someone").mkdir()
            (root / "packed.gz").write_bytes(gzip.compress(b"from /build/box/src"))
            (root / "scripts.pack").write_bytes(zlib.compress(b'{"path":"/build/box"}'))
            with zipfile.ZipFile(root / "files.zip", "w", zipfile.ZIP_DEFLATED) as z:
                z.writestr("a.txt", "built by someone")
            (root / "clean.gz").write_bytes(gzip.compress(b"nothing"))
            (root / "broken.gz").write_bytes(b"\x1f\x8bnot a stream")
            os.symlink("/build/box/lib.so", root / "lib.so")
            self.assertEqual([f for f, _ in release.find_private_paths(str(root), [b"/build/box", b"someone"])],
                             ["files.zip", "lib.so", "of someone", "packed.gz", "scripts.pack"])

    def test_a_drive_is_known_by_its_mount_folder_and_id(self):
        drive = os.sep.join(["", "drives", "of", "someone", "0a1b2c3d-1111-2222-3333-444455556666"])
        self.assertEqual(release.drive_words(drive), {drive, "0a1b2c3d-1111-2222-3333-444455556666"})
        self.assertEqual(release.drive_words(os.sep.join(["", "disk", "0A1B2C3D0A1B2C3D"])), {"0A1B2C3D0A1B2C3D"})
        for common in (os.sep, os.sep + "home", os.sep.join(["", "disk", "games"])):              # (other machines have these as well)
            self.assertEqual(release.drive_words(common), set())

    def test_a_package_shows_the_player_little(self):
        with tempfile.TemporaryDirectory() as t:
            def package(name, *files):
                for f in files:
                    p = Path(t) / name / f
                    p.parent.mkdir(parents=True, exist_ok=True)
                    p.write_text(f)
                return Path(t) / name
            tops = lambda p: sorted(x.name for x in p.iterdir())
            linux = package("linux", "Lustre.sh", "Lustre.x86_64", "UnityPlayer.so", "Lustre_Data/a", "LICENSE", release.README_NAME, release.LAUNCHER_FILE)
            release.arrange(str(linux), True, "linux64")
            self.assertEqual(tops(linux), ["Lustre", "Read me.txt", "program", "recomplauncher.json"])
            self.assertEqual(tops(linux / "program"), ["LICENSE", "Lustre.x86_64", "Lustre_Data", "UnityPlayer.so"])
            self.assertEqual(release.program_of(str(linux)), str(linux / "program"))
            for program in (True, False):
                win = package("win%d" % program, "Lustre.exe", "UnityPlayer.dll", "Lustre_Data/a", release.README_NAME, release.LAUNCHER_FILE)
                release.arrange(str(win), program, "win64")
                self.assertEqual(tops(win), ["Lustre.exe", "Read me.txt", "program", "recomplauncher.json"] if program else
                                 ["Lustre.exe", "Lustre_Data", "Read me.txt", "UnityPlayer.dll", "recomplauncher.json"])
                self.assertTrue(Path(release.program_of(str(win)), "Lustre.exe").exists())

    def test_the_launcher_file_offers_only_the_kept_editions(self):
        whole = json.loads(release.launcher_file([]))
        self.assertEqual([g["id"] for g in whole["games"]], ["brilliantdiamond", "shiningpearl"])
        one = json.loads(release.launcher_file(["sp130"]))
        self.assertEqual(([g["id"] for g in one["games"]], [i["id"] for i in one["inputs"]]), (["brilliantdiamond"], ["diamond"]))
        self.assertIn("--dump-diamond={input:diamond}", one["prepare"]["args"])
        self.assertNotIn("pearl", json.dumps(one["prepare"]))
        self.assertEqual({k: v for k, v in one.items() if k not in ("games", "inputs", "prepare")}, {k: v for k, v in whole.items() if k not in ("games", "inputs", "prepare")})

    def test_leaving_an_edition_out_never_writes_into_the_input_player(self):
        gen = self.player / "Lustre_Data/StreamingAssets/Lustre/generator"
        with tempfile.TemporaryDirectory() as t:
            package = Path(t) / "generator"
            package.mkdir()
            os.link(gen / "profiles.tsv", package / "profiles.tsv")       # (a shared file: leave_out_editions writes a new one)
            before = (gen / "profiles.tsv").read_text()
            with contextlib.redirect_stdout(io.StringIO()):
                release.leave_out_editions(str(package), ["sp130"])
            self.assertEqual((gen / "profiles.tsv").read_text(), before)
            self.assertNotIn("sp130", (package / "profiles.tsv").read_text())

    def test_the_package_readme_names_the_kept_editions_and_the_launcher(self):
        gen = self.player / "Lustre_Data/StreamingAssets/Lustre/generator"
        (gen / "profiles.tsv").write_text("# id\tname\nbd130\tBrilliant Diamond 1.3.0\nsp130\tShining Pearl 1.3.0\n")
        self.assertEqual(release.editions(str(gen)), ["Brilliant Diamond", "Shining Pearl"])
        with contextlib.redirect_stdout(io.StringIO()):
            release.leave_out_editions(str(gen), ["sp130"])
        names = release.editions(str(gen))
        text = release.README.format(titles=" / ".join(names), editions=" or ".join(names), launch="Lustre", licences="program/LICENSE",
                                     converter="  Lustre_Data/Managed/Lustre.ShaderXlate.dll")
        self.assertNotIn("Shining Pearl", text)
        self.assertIn("  Lustre_Data/Managed/Lustre.ShaderXlate.dll\n", text)
        self.assertIn("YOUR copy of Brilliant Diamond:", text)
        self.assertIn("Start: Lustre.", text)
        self.assertNotIn("Lustre.x86_64", text)


class WindowsEditLayerTests(unittest.TestCase):
    """wintest-1: a Windows player gets the Linux edit layer step's Managed/ facades; release.py compares the lists."""

    def player(self, root, target, managed, generator=b"bd130 profile"):
        p = Path(root) / target
        m = p / "Managed" if target == "win64" else p / "Lustre_Data" / "Managed"
        m.mkdir(parents=True)
        for f in managed:
            (m / f).write_bytes(b"MZ " + f.encode())
        (p / ("Lustre.exe" if target == "win64" else "Lustre.x86_64")).write_bytes(b"")
        g = p / "Lustre_Data" / "StreamingAssets" / "Lustre" / "generator" / "bd130"
        g.mkdir(parents=True)
        (g / "outputs.sha256").write_bytes(generator)
        return str(p)

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        common = ["Lustre.Player.dll", "System.Runtime.dll"]
        self.linux = self.player(self.tmp.name, "linux64", common + ["System.Core.dll", "UnityEngine.SwitchModule.dll"])
        e = Path(self.linux) / "Lustre_Data" / "StreamingAssets" / "Lustre" / "editlayer"
        e.mkdir(parents=True)
        (e / "manifest.tsv").write_text("label\tx\n")
        self.win = self.player(self.tmp.name, "win64", common + ["UnityEngine.NVIDIAModule.dll", "UnityEngine.AMDModule.dll"])

    def tearDown(self):
        self.tmp.cleanup()

    def test_the_lists_differ_by_the_edit_layers_facades_only(self):
        self.assertEqual([f for f, _ in product.managed_differences(self.win, self.linux)],
                         ["System.Core.dll", "UnityEngine.SwitchModule.dll"])

    def test_the_windows_player_gets_the_facades_and_the_bundle(self):
        with contextlib.redirect_stdout(io.StringIO()):
            product.editlayer_from(self.win, self.linux)
        self.assertEqual(product.managed_differences(self.win, self.linux), [])
        self.assertTrue((Path(self.win) / "Managed" / "System.Core.dll").is_file())
        self.assertTrue((Path(self.win) / "Lustre_Data/StreamingAssets/Lustre/editlayer/manifest.tsv").is_file())
        self.assertFalse((Path(self.win) / "Lustre_Data" / "Managed").exists())

    def test_another_commits_linux_player_is_refused(self):
        other = self.player(self.tmp.name + "/o", "linux64", ["System.Core.dll"], generator=b"other profile")
        e = Path(other) / "Lustre_Data/StreamingAssets/Lustre/editlayer"
        e.mkdir(parents=True)
        (e / "manifest.tsv").write_text("x")
        with self.assertRaises(SystemExit):
            product.editlayer_from(self.win, other)

    def test_a_windows_player_is_not_an_edit_layer_source(self):
        with self.assertRaises(SystemExit):
            product.editlayer_from(self.linux, self.win)


class OwnGuidTests(unittest.TestCase):
    def test_editor_modes_scope_definitions_are_never_copied(self):
        # after editor_mode the development project's DOTween modules sit in a switched-off assembly; a product copy of that
        # definition built no Assembly-CSharp-firstpass (fresh-clone acceptance, 2026-12-12)
        files = product.editor_mode_files()
        self.assertIn("Assets/Plugins/Demigiant/DOTween/Modules/Lustre.Tweening.Modules.Sources.asmdef", files)
        with tempfile.TemporaryDirectory() as t:
            src, dst = os.path.join(t, "src"), os.path.join(t, "dst")
            os.makedirs(src)
            for name in ("DOTweenModuleAudio.cs", "Lustre.Tweening.Modules.Sources.asmdef"):
                open(os.path.join(src, name), "w").write("x")
            os.makedirs(dst)
            open(os.path.join(dst, "Lustre.Tweening.Modules.Sources.asmdef"), "w").write("x")     # an earlier copy
            product.mirror(src, dst, skip_files={product.skip_key(os.path.join(src, "Lustre.Tweening.Modules.Sources.asmdef"))})
            self.assertEqual(os.listdir(dst), ["DOTweenModuleAudio.cs"])
        import ntpath                   # Windows: ROSTER's "/" and os.walk's "\\" (and letter case) give one key
        with mock.patch.object(product.os, "path", ntpath):
            self.assertEqual(product.skip_key("C:\\p\\Assets/Plugins/Demigiant\\DOTween\\Modules\\X.asmdef"),
                             product.skip_key("c:\\P\\Assets\\Plugins\\Demigiant/DOTween/Modules/X.asmdef"))

    def test_an_installed_folder_without_its_meta_gets_the_projects_own(self):
        with tempfile.TemporaryDirectory() as t:
            dst = os.path.join(t, "Assets/Plugins/Cpp2IL.meta")
            self.assertEqual(product.write_folder_meta(dst, "Assets/Plugins/Cpp2IL.meta"), 1)
            guid = hashlib.md5(b"lustre-product:Assets/Plugins/Cpp2IL.meta").hexdigest()
            self.assertIn("guid: %s\nfolderAsset: yes\n" % guid, open(dst).read())
            self.assertEqual(product.write_folder_meta(dst, "Assets/Plugins/Cpp2IL.meta"), 0)

    def test_untracked_wwise_meta_guids_and_their_references_are_replaced(self):
        with tempfile.TemporaryDirectory() as t:
            checkout, root = Path(t) / "checkout", Path(t) / "project"
            rel = "Assets/Wwise/Deployment/AkThing.cs.meta"
            tracked = "Assets/Wwise/Deployment/Plugins/Linux/Tracked.so.meta"
            settings = "Assets/Wwise/ScriptableObjects/Windows.asset.meta"
            kept = "fileFormatVersion: 2\nguid: %s\n" % ("1" * 32)
            (checkout / tracked).parent.mkdir(parents=True)
            (checkout / tracked).write_text(kept)
            git = ["git", "-C", str(checkout), "-c", "user.name=t", "-c", "user.email=t@t"]
            subprocess.run(git + ["init", "-q"], check=True)
            subprocess.run(git + ["add", tracked], check=True)
            old = "0123456789abcdef0123456789abcdef"
            for path in (rel, tracked, settings):
                (root / path).parent.mkdir(parents=True, exist_ok=True)
            (root / rel).write_text("fileFormatVersion: 2\nguid: %s\nMonoImporter:\n" % old)
            (root / tracked).write_text(kept)
            (root / settings).write_text("fileFormatVersion: 2\nguid: %s\n" % ("2" * 32))
            (root / "Assets/Wwise/Settings.asset").write_text("m_Script: {fileID: 11500000, guid: %s, type: 3}\n" % old)
            (root / "Assets/Wwise/Other.asset").write_text("m_Script: {fileID: 11500000, guid: ffffffffffffffffffffffffffffffff, type: 3}\n")
            with mock.patch.object(product.paths, "PROJECT", str(checkout)), contextlib.redirect_stdout(io.StringIO()):
                changed = product.own_wwise_guids(str(root))
                again = product.own_wwise_guids(str(root))
            new = hashlib.md5(("lustre-product:" + rel).encode()).hexdigest()
            self.assertEqual(changed, 2)
            self.assertEqual(again, 0)
            self.assertIn("guid: " + new + "\n", (root / rel).read_text())
            self.assertIn("guid: " + new + ",", (root / "Assets/Wwise/Settings.asset").read_text())
            self.assertIn("ffffffffffffffffffffffffffffffff", (root / "Assets/Wwise/Other.asset").read_text())
            self.assertEqual((root / tracked).read_text(), kept)
            self.assertIn("2" * 32, (root / settings).read_text())


class HostedFeatureTests(unittest.TestCase):
    def test_the_tracked_renderer_names_the_player_host_only(self):
        # both the development and the product project use the tracked renderer as it is: it names Lustre.Player's
        # PcGameRendererFeature (in every player, and outside editor_mode's scopes), never a script under Assets/Scripts
        # that editor_mode switches off, so no stage rewrites it and the checkout stays clean
        checkout = Path(__file__).resolve().parents[2]
        def guid(rel):
            return re.search(r"(?m)^guid: ([0-9a-f]{32})$", (checkout / rel).read_text()).group(1)
        host = guid("Assets/Scripts/_Ours/Player/PcPlatform/PcGameRendererFeature.cs.meta")
        renderer = (checkout / "Assets/RenderPipeline/BdspUrpRenderer.asset").read_text()
        self.assertIn("m_Script: {fileID: 11500000, guid: %s, type: 3}" % host, renderer)
        self.assertNotIn(guid("Assets/Scripts/_Ours/PcPlatform/PcUrpCameraFeature.cs.meta"), renderer)


class ScriptsPackTests(unittest.TestCase):
    def test_game_layouts_are_dropped(self):
        with tempfile.TemporaryDirectory() as t:
            pack = os.path.join(t, "scripts.pack")
            doc = {"scripts": {"Assembly-CSharp|Game|A": {}, "AssetAssistant|SmartPoint|B": {},
                               "UnityEngine.UI|UnityEngine.UI|Image": {}, "Unity.TextMeshPro|TMPro|TextMeshProUGUI": {}}}
            open(pack, "wb").write(zlib.compress(json.dumps(doc).encode()))
            with contextlib.redirect_stdout(io.StringIO()):
                release.drop_game_layouts(pack)
            kept = json.loads(zlib.decompress(open(pack, "rb").read()))["scripts"]
            self.assertEqual(sorted(kept), ["Unity.TextMeshPro|TMPro|TextMeshProUGUI", "UnityEngine.UI|UnityEngine.UI|Image"])


class PackageFixesTest(unittest.TestCase):
    """fix_packages: the product project's embedded com.unity.netcode gets [SerializeField] on the one field the player build's
    writer otherwise leaves out of NetcodeConfig (its preloaded asset then failed to load in the player)."""
    SOURCE = ("        [Tooltip(\"We multiply every chunks priority by this value.\")]\r\n        [Min(1)]\r\n"
              "        internal ushort m_ImportanceScalingMultiplier;\r\n\r\n        public ushort Other;\r\n")

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.pk = self.tmp.name
        self.file = os.path.join(self.pk, "com.unity.netcode", "Runtime", "Snapshot", "GhostSendSystem.cs")
        os.makedirs(os.path.dirname(self.file))

    def tearDown(self):
        self.tmp.cleanup()

    def write(self, text):
        with open(self.file, "w", encoding="utf-8", newline="") as f:
            f.write(text)
        os.utime(self.file, (1_700_000_000, 1_700_000_000))

    def read(self):
        with open(self.file, encoding="utf-8", newline="") as f:
            return f.read()

    def run_fix(self):
        with contextlib.redirect_stdout(io.StringIO()) as out:
            changed = product.fix_packages(self.pk)
        return changed, out.getvalue()

    def test_the_field_is_marked_once_keeping_line_ends(self):
        self.write(self.SOURCE)
        self.assertEqual(self.run_fix()[0], 1)
        self.assertEqual(self.read(), self.SOURCE.replace("internal ushort m_Importance",
                                                          "[SerializeField] internal ushort m_Importance"))
        self.assertEqual(self.run_fix()[0], 0)          # (again: already fixed, nothing written)
        self.assertEqual(self.read().count("[SerializeField]"), 1)

    def test_mtime_moves_once_and_is_the_same_every_run(self):
        # Unity kept the old compiled package when the fixed file kept the source's mtime; every run copies the source back
        # (mirror: the sizes differ) and fixes it again, which must leave the same mtime so the package is not recompiled
        fixed = []
        for _ in range(2):
            self.write(self.SOURCE)                     # (what mirror leaves: the source, with its mtime)
            self.assertEqual(self.run_fix()[0], 1)
            fixed.append((self.read(), os.stat(self.file).st_mtime))
        self.assertEqual(fixed[0], fixed[1])
        self.assertEqual(int(fixed[0][1]), 1_700_000_001)

    def test_a_changed_or_missing_package_is_reported_not_failed(self):
        self.write("        internal ushort SomethingElse;\n")
        changed, out = self.run_fix()
        self.assertEqual(changed, 0)
        self.assertIn("not there (0 matches)", out)
        os.remove(self.file)
        changed, out = self.run_fix()
        self.assertEqual(changed, 0)
        self.assertIn("not embedded", out)


class PackageFixesInPlaceTest(unittest.TestCase):
    """package_fix_problems: a set-up product project has every PACKAGE_FIXES fix, and the sources the checkout resolved still
    take it (a later com.unity.netcode bump cannot undo it quietly)."""
    REL = os.path.join("Runtime", "Snapshot", "GhostSendSystem.cs")
    OLD = "        internal ushort m_ImportanceScalingMultiplier;\n"
    NEW = "        [SerializeField] internal ushort m_ImportanceScalingMultiplier;\n"

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.project = os.path.join(self.tmp.name, "project")
        self.packages = os.path.join(self.tmp.name, "project.product", "Packages")

    def tearDown(self):
        self.tmp.cleanup()

    def put(self, root, text):
        path = os.path.join(root, "com.unity.netcode", self.REL)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8", newline="") as f:
            f.write(text)

    def test_a_fixed_copy_of_a_source_that_takes_the_fix_passes(self):
        path = os.path.join(self.project, "Library", "PackageCache", "com.unity.netcode@7dc6df4b4f24", self.REL)
        os.makedirs(os.path.dirname(path))
        with open(path, "w", encoding="utf-8") as f:
            f.write(self.OLD)
        self.put(self.packages, self.NEW)
        self.assertEqual(product.package_fix_problems(self.project, self.packages), [])

    def test_an_unfixed_copy_or_a_bumped_source_is_a_problem(self):
        self.put(self.packages, self.OLD)
        self.put(os.path.join(self.project, "Packages"), "        internal ushort m_ImportanceScale;\n")   # (a bump renamed it)
        problems = product.package_fix_problems(self.project, self.packages)
        self.assertEqual(len(problems), 2, problems)
        self.assertIn("does not have the fix", problems[0])
        self.assertIn("no longer applies", problems[1])

    def test_the_set_up_product_project_has_every_fix(self):
        root = product.paths.product_project()
        packages = os.path.join(root, "Packages")
        if not os.path.isdir(os.path.join(packages, "com.unity.netcode")):
            self.skipTest("no set-up product project at " + packages)
        try:
            with open(os.path.join(root, product.MARKER), encoding="utf-8") as f:
                handled = json.load(f).get("package_fixes")
        except (OSError, ValueError):
            handled = None
        if handled is None:     # (set up before PACKAGE_FIXES existed: it gets them the next time the product stage runs)
            self.skipTest("the product project at %s was set up before the package fixes - run the product stage again" % root)
        self.assertEqual(product.package_fix_problems(product.paths.PROJECT, packages), [])


if __name__ == "__main__":
    unittest.main()
