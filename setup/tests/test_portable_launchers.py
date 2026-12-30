"""Everything beside the game: the launchers that place Unity's own files (setup/stages/product.py check_launcher,
Assets/Editor/LustreProduct/LustreProductBuild.cs LinuxLauncher, native/windows_launcher)."""
import contextlib
import hashlib
import importlib.util
import io
import base64
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import time
import unittest

ROOT = Path(__file__).resolve().parents[2]
STAGES = ROOT / "setup" / "stages"
sys.path.insert(0, str(STAGES.parent / "lib"))
spec = importlib.util.spec_from_file_location("product_under_test_launchers", STAGES / "product.py")
product = importlib.util.module_from_spec(spec)
spec.loader.exec_module(product)
BUILDER = ROOT / "Assets" / "Editor" / "LustreProduct" / "LustreProductBuild.cs"
LAUNCHER = ROOT / "native" / "windows_launcher"
LINUX = sys.platform.startswith("linux")
MINGW = os.environ.get("CC_WIN") or "/opt/llvm-mingw/bin/x86_64-w64-mingw32-clang"


def linux_launcher_text(company="Lustre", product_name="Lustre"):
    """LinuxLauncher(company, product_name, true)'s script, from the C# string literals of its return statement (the
    keepPrefs branches are literals, "" or the LinuxPrefs constant, so all of them together are the product players' script)."""
    src = BUILDER.read_text(encoding="utf-8")
    body = src[src.index("internal static string LinuxLauncher("):]
    body = body[body.index('return "#!/bin/sh'):body.index("\n        }\n")]
    body = (body.replace('" + company + "', company).replace('" + product + "', product_name)
            .replace('LinuxPrefs.Replace("<company>", company).Replace("<product>", product)', '"@@PREFS@@"'))
    parts = re.findall(r'"((?:[^"\\]|\\.)*)"', body)
    text = "".join(p.encode().decode("unicode_escape") for p in parts)
    prefs = src[src.index('const string LinuxPrefs =\n@"') + len('const string LinuxPrefs =\n@"'):]
    end = 0
    while True:                                   # a verbatim string: "" is a quote, a lone " ends it
        end = prefs.index('"', end)
        if prefs[end + 1:end + 2] == '"':
            end += 2
            continue
        break
    prefs = prefs[:end].replace('""', '"').replace("<company>", company).replace("<product>", product_name)
    return text.replace("@@PREFS@@", prefs)


# A stand-in for this Unity's player: like Unity it reads the engine prefs at start from unity3d/unknown/unknown and writes
# them when it quits (a number here, one more each run). It records what it saw and its arguments in $STANDIN_OUT (default
# the user folder, TMPDIR's parent); STANDIN_RESTART: it first execs itself once (the same process, as the game's restarts);
# STANDIN_CRASH: it ends without writing; STANDIN_HOLD: it quits only once that file exists.
STANDIN = r"""#!/bin/sh
out=${STANDIN_OUT:-$TMPDIR/..}
printf '%s\n' "$@" > "$out/args"
echo "${TMPDIR:-}" > "$out/tmpdir"
if [ -n "${STANDIN_RESTART:-}" ] && [ -z "${STANDIN_RESTARTED:-}" ]; then STANDIN_RESTARTED=1 exec "$0" "$@"; fi
f="$HOME/.config/unity3d/unknown/unknown/prefs"
seen=0
[ -f "$f" ] && seen=$(cat "$f")
echo "$seen" > "$out/seen"
[ -n "${STANDIN_RESTARTED:-}" ] && echo yes > "$out/restarted"
[ -n "${STANDIN_CRASH:-}" ] && exit 9
if [ -n "${STANDIN_HOLD:-}" ]; then while [ ! -e "$STANDIN_HOLD" ]; do sleep 0.05; done; fi
mkdir -p "${f%/*}"
echo $((seen + 1)) > "$f"
exit 7
"""


class Kept:
    """the engine prefs kept in a folder's settings.ini"""
    def __init__(self, folder):
        self.ini = Path(folder) / "settings.ini"

    def read_text(self):
        lines = [x for x in self.ini.read_text().split("\n") if x.startswith("engine_prefs=")]
        assert len(lines) == 1, lines
        return base64.b64decode(lines[0].split("=", 1)[1]).decode()


class LinuxLauncherTests(unittest.TestCase):
    def test_the_builder_writes_what_the_release_check_looks_for(self):
        text = linux_launcher_text()
        self.assertIn('export TMPDIR="$user/cache"', text)
        self.assertIn('-logFile "$user/logs/Lustre.log"', text)
        self.assertIn("DOTNET_EnableDiagnostics_Debugger=0", text)
        self.assertIn("application.id=Lustre", text)
        self.assertIn('ini="$1/settings.ini"', text)
        self.assertIn('state="$cfg/lustre_prefs.state"', text)
        self.assertIn('p1="$cfg/Lustre/Lustre"', text)
        self.assertIn('exec "$exe" "$@"', text)   # (signals reach the game; a watcher takes the prefs back after)
        self.assertNotIn(".cache", text)
        self.assertNotIn("<company>", text)

    def player(self, root, script):
        p = Path(root) / "product_linux64_x"
        p.mkdir()
        (p / "Lustre.x86_64").write_bytes(b"")
        if script is not None:
            (p / "Lustre.sh").write_text(script)
        return str(p)

    def test_check_launcher_takes_the_new_script_and_refuses_the_old(self):
        with tempfile.TemporaryDirectory() as t:
            product.check_launcher(self.player(t, linux_launcher_text()))
        old = ('#!/bin/sh\nexport TMPDIR="${XDG_CACHE_HOME:-$HOME/.cache}/Lustre"\nmkdir -p "$TMPDIR"\n'
               'exec "$(dirname "$0")/Lustre.x86_64" "$@"\n')
        for script in (old, None):
            with tempfile.TemporaryDirectory() as t, self.assertRaises(SystemExit):
                product.check_launcher(self.player(t, script))

    def standin(self, t):
        game, home = Path(t) / "game", Path(t) / "home"
        game.mkdir()
        (game / "Lustre.sh").write_text(linux_launcher_text())
        (game / "Lustre.x86_64").write_text(STANDIN)
        os.chmod(game / "Lustre.x86_64", 0o755)
        env = {"PATH": os.environ.get("PATH", "/usr/bin:/bin"), "HOME": str(home)}

        def run(*args, **extra):
            r = subprocess.run(["sh", str(game / "Lustre.sh"), *args], env=dict(env, **extra), cwd=t, stderr=subprocess.PIPE,
                               text=True)
            if r.returncode != 1:                     # (1: the start was refused - nothing to take back)
                self.settle(home)
            return r
        return game, home, run

    def settle(self, home):
        """waits for the watcher: it takes the prefs back within a second of the end, removes the state, then the empty folder, and lets go of the lock"""
        state = home / ".config/unity3d/lustre_prefs.state"
        for _ in range(80):
            if not state.exists():
                import fcntl  # (not on Windows, where these tests are skipped)
                with open("/tmp/lustre-unity-prefs-%d.lock" % os.getuid(), "a") as lock:       # (the tests' runs have no XDG_RUNTIME_DIR)
                    fcntl.flock(lock, fcntl.LOCK_EX)
                return
            time.sleep(0.1)
        self.fail("the prefs were never taken back")

    def start(self, game, home, out, **extra):
        """starts the game without waiting; its stand-in writes to `out`"""
        out.mkdir()
        env = {"PATH": os.environ.get("PATH", "/usr/bin:/bin"), "HOME": str(home), "STANDIN_OUT": str(out)}
        proc = subprocess.Popen(["sh", str(game / "Lustre.sh")], env=dict(env, **extra), cwd=out.parent)
        self.addCleanup(lambda: proc.poll() is not None or (proc.kill(), proc.wait()))   # (a held one, when a test fails)
        return proc

    def wait_for(self, path):
        for _ in range(200):
            if path.exists():
                return
            time.sleep(0.05)
        self.fail("no " + str(path))

    @unittest.skipUnless(LINUX and shutil.which("sh"), "the Linux player's script")
    def test_the_script_puts_log_and_cache_in_the_user_folder(self):
        with tempfile.TemporaryDirectory() as t:
            game, home, run = self.standin(t)
            self.assertEqual(run("--windowed").returncode, 7)
            self.assertEqual((game / "args").read_text().split("\n")[:3],
                             ["-logFile", str(game / "logs/Lustre.log"), "--windowed"])
            self.assertEqual((game / "tmpdir").read_text().strip(), str(game / "cache"))
            self.assertFalse((home / ".config/unity3d").exists())
            # --user-dir (relative, PcArgs spellings) moves both; a -logFile of the caller's own is kept
            run("---User-Dir", "elsewhere", "-LogFile", "x.log")
            other = Path(t) / "elsewhere"
            self.assertEqual((other / "args").read_text().split("\n")[:4], ["---User-Dir", "elsewhere", "-LogFile", "x.log"])
            self.assertEqual((other / "tmpdir").read_text().strip(), str(other / "cache"))
            run("--user-dir=" + str(Path(t) / "third"))
            self.assertEqual((Path(t) / "third/tmpdir").read_text().strip(), str(Path(t) / "third/cache"))
            # a last --user-dir with no folder: the default one, as PcPaths takes it
            (game / "args").unlink()
            run("--user-dir", str(Path(t) / "fourth"), "--user-dir")
            self.assertTrue((game / "args").exists())
            self.assertFalse((Path(t) / "fourth").exists())
            run("--user-dir=" + str(Path(t) / "third"))
            self.assertEqual((Path(t) / "third/tmpdir").read_text().strip(), str(Path(t) / "third/cache"))
            # BDSP_USER_DIR comes first, as in PcPaths
            run("--user-dir", str(Path(t) / "ignored"), BDSP_USER_DIR=str(Path(t) / "fromenv"))
            self.assertTrue((Path(t) / "fromenv/args").exists())
            self.assertFalse((Path(t) / "ignored").exists())
            # RecompLauncher's folder: in place of the default one only
            launcher = dict(RECOMPLAUNCHER="1", RECOMPLAUNCHER_DATA=str(Path(t) / "recompdata"))
            run("--user-dir", str(Path(t) / "chosen"), **launcher)
            self.assertTrue((Path(t) / "chosen/args").exists())
            self.assertFalse((Path(t) / "recompdata").exists())
            (game / "args").unlink()
            run(**launcher)
            self.assertEqual((Path(t) / "recompdata/tmpdir").read_text().strip(), str(Path(t) / "recompdata/cache"))
            self.assertFalse((game / "args").exists())

    @unittest.skipUnless(LINUX and shutil.which("sh"), "the Linux player's script")
    def test_what_a_run_without_a_window_tells_reaches_who_started_it(self):
        with tempfile.TemporaryDirectory() as t:
            game, home, run = self.standin(t)
            (game / "Lustre.x86_64").write_text('#!/bin/sh\nexec >/dev/null\n[ -z "${LUSTRE_STDOUT:-}" ] || echo "progress 1 told" >&"$LUSTRE_STDOUT"\n')
            start = lambda *args: subprocess.run(["sh", str(game / "Lustre.sh"), *args], env=dict(os.environ, HOME=str(home)), capture_output=True, text=True, timeout=30)
            self.assertEqual(start("-batchmode", "--prepare", "--progress").stdout, "progress 1 told\n")
            self.assertEqual(start("--help").stdout, "progress 1 told\n")
            self.assertEqual(start().stdout, "")

    @unittest.skipUnless(LINUX and shutil.which("sh"), "the Linux player's script")
    def test_the_engine_prefs_are_kept_in_the_user_folder(self):
        with tempfile.TemporaryDirectory() as t:
            game, home, run = self.standin(t)
            user, unity = game, home / ".config/unity3d"
            kept = Kept(user)
            (user / "settings.ini").write_text("# mine\nvsync=0")      # (a last line without its end)

            def seen():
                return (user / "seen").read_text().strip()

            run()                                         # the first run: nothing kept yet
            self.assertEqual(seen(), "0")
            self.assertEqual(kept.read_text().strip(), "1")
            self.assertFalse(unity.exists())
            run()                                         # a quit and a start: Unity reads what it wrote last time
            self.assertEqual(seen(), "1")
            self.assertEqual(kept.read_text().strip(), "2")
            self.assertFalse(unity.exists())
            # the game's restart (an exec in the same process): the prefs stay in place until the restarted game ends
            run(STANDIN_RESTART="1")
            self.assertEqual((user / "restarted").read_text().strip(), "yes")
            self.assertEqual(seen(), "2")
            self.assertEqual(kept.read_text().strip(), "3")
            self.assertFalse(unity.exists())
            # a run that ends without Unity writing them: what was kept stays
            run(STANDIN_CRASH="1")
            self.assertEqual(seen(), "3")
            self.assertEqual(kept.read_text().strip(), "3")
            self.assertFalse(unity.exists())
            # another program's file in unknown/unknown: set aside for the run, then back as it was
            stray = unity / "unknown/unknown/prefs"
            stray.parent.mkdir(parents=True)
            stray.write_text("another program's\n")
            run()
            self.assertEqual(seen(), "3")
            self.assertEqual(kept.read_text().strip(), "4")
            self.assertEqual(stray.read_text(), "another program's\n")
            self.assertFalse((unity / "Lustre").exists())
            self.assertEqual(sorted(p.name for p in (user / "cache").iterdir()), [])
            stray.unlink()
            # a run whose clean-up never ran (its state left, its prefs still in place): finished at the next start, from the
            # step it stopped at. run: Unity's copy taken back
            state = unity / "lustre_prefs.state"

            def left(phase):
                unity.mkdir(parents=True, exist_ok=True)
                state.write_text("%s\n%s\n\n%d\n" % (user, phase, 2 ** 22 + 1))   # (a process id no run has)

            left("run")
            stray.write_text("9\n")
            run()
            self.assertEqual(seen(), "9")
            self.assertEqual(kept.read_text().strip(), "10")
            self.assertFalse(unity.exists())
            # setup and back: another program's file set aside comes back, and is not taken as the game's
            for phase in ("setup", "back"):
                left(phase)
                (unity / "lustre_prefs.other2").write_text("another program's\n")
                before = int(kept.read_text())
                run()
                self.assertEqual(seen(), str(before))
                self.assertEqual(kept.read_text().strip(), str(before + 1))
                self.assertEqual(stray.read_text(), "another program's\n")
                self.assertEqual(sorted(p.name for p in (user / "cache").iterdir()), [])
                stray.unlink()
            # install: the kept copy half put in place goes, and is not taken back
            left("install")
            stray.write_text("12345\n")
            before = int(kept.read_text())
            run()
            self.assertEqual((seen(), kept.read_text().strip()), (str(before), str(before + 1)))
            self.assertFalse(unity.exists())
            # the player's own settings are as they were, and the working files can go at any time between runs
            self.assertEqual((user / "settings.ini").read_text().split("\n")[:2], ["# mine", "vsync=0"])
            shutil.rmtree(user / "cache")
            run()
            self.assertEqual(seen(), str(before + 1))

    @unittest.skipUnless(LINUX and shutil.which("sh"), "the Linux player's script")
    def test_the_program_may_lie_in_its_own_folder(self):
        with tempfile.TemporaryDirectory() as t:
            game, home, run = self.standin(t)
            (game / "program").mkdir()
            (game / "Lustre.x86_64").rename(game / "program/Lustre.x86_64")
            self.assertEqual(run().returncode, 7)
            self.assertEqual((game / "tmpdir").read_text().strip(), str(game / "cache"))
            self.assertEqual(sorted(p.name for p in (game / "program").iterdir()), ["Lustre.x86_64"])

    @unittest.skipUnless(LINUX and shutil.which("sh"), "the Linux player's script")
    def test_a_quick_restart_and_two_runs_at_once_keep_the_prefs_and_another_programs_file(self):
        with tempfile.TemporaryDirectory() as t:
            game, home, run = self.standin(t)
            user, unity = game, home / ".config/unity3d"
            kept, stray, state = Kept(user), unity / "unknown/unknown/prefs", unity / "lustre_prefs.state"
            stray.parent.mkdir(parents=True)
            stray.write_text("another program's\n")

            def seen(name):
                return (Path(t) / name / "seen").read_text().strip()

            # a restart before the earlier run's watcher has looked: the new start takes them back itself, the old watcher
            # then leaves the new run alone
            self.start(game, home, Path(t) / "a").wait()
            self.start(game, home, Path(t) / "b").wait()
            self.settle(home)
            self.assertEqual((seen("a"), seen("b")), ("0", "1"))
            self.assertEqual(kept.read_text().strip(), "2")
            self.assertEqual(stray.read_text(), "another program's\n")
            # two runs at once: the second joins the first; the last to end takes them back
            first = self.start(game, home, Path(t) / "c", STANDIN_HOLD=str(Path(t) / "end_c"))
            self.wait_for(Path(t) / "c/seen")
            second = self.start(game, home, Path(t) / "d", STANDIN_HOLD=str(Path(t) / "end_d"))
            self.wait_for(Path(t) / "d/seen")
            (Path(t) / "end_c").touch()
            first.wait()
            for _ in range(80):                        # (the first run's watcher has looked: only the second is listed)
                if state.read_text().split("\n")[3:] == [str(second.pid), ""]:
                    break
                time.sleep(0.1)
            else:
                self.fail("the first run's watcher never let go: " + state.read_text())
            self.assertNotEqual(stray.read_text(), "another program's\n")   # (the second run still has the game's in place)
            (Path(t) / "end_d").touch()
            second.wait()
            self.settle(home)
            self.assertEqual((seen("c"), seen("d")), ("2", "2"))
            self.assertEqual(kept.read_text().strip(), "3")
            self.assertEqual(stray.read_text(), "another program's\n")
            self.assertFalse((unity / "Lustre").exists())
            self.assertEqual(sorted(p.name for p in (user / "cache").iterdir()), [])

    @unittest.skipUnless(LINUX and shutil.which("sh"), "the Linux player's script")
    def test_another_user_folder_is_refused_while_one_runs(self):
        with tempfile.TemporaryDirectory() as t:
            game, home, run = self.standin(t)
            first = self.start(game, home, Path(t) / "a", STANDIN_HOLD=str(Path(t) / "end_a"))
            self.wait_for(Path(t) / "a/seen")
            r = run("--user-dir", str(Path(t) / "other"))
            self.assertEqual(r.returncode, 1)
            self.assertIn("Another copy of Lustre is running", r.stderr)
            self.assertFalse((Path(t) / "other/args").exists())
            # a run without a window goes on beside it, and neither touches the other's prefs nor keeps its own
            env = {"PATH": os.environ.get("PATH", "/usr/bin:/bin"), "HOME": str(home), "STANDIN_OUT": str(Path(t))}
            quiet = subprocess.run(["sh", str(game / "Lustre.sh"), "-batchmode", "--prepare", "--user-dir", str(Path(t) / "third")], env=env, cwd=t)
            self.assertEqual(quiet.returncode, 7)
            self.assertFalse((Path(t) / "third/settings.ini").exists())
            (Path(t) / "end_a").touch()
            first.wait()
            self.settle(home)
            self.assertEqual(Kept(game).read_text().strip(), "1")
            self.assertEqual(run("--user-dir", str(Path(t) / "other")).returncode, 7)   # (once it has ended)
            self.assertFalse((home / ".config/unity3d").exists())

    @unittest.skipUnless(LINUX and shutil.which("sh") and os.geteuid() != 0, "no POSIX shell, or root (writes anywhere)")
    def test_prefs_that_cannot_be_taken_back_stay_until_they_can(self):
        with tempfile.TemporaryDirectory() as t:
            game, home, run = self.standin(t)
            user, unity = game, home / ".config/unity3d"
            run()
            proc = self.start(game, home, Path(t) / "a", STANDIN_HOLD=str(Path(t) / "end_a"))
            self.wait_for(Path(t) / "a/seen")
            os.chmod(user, 0o555)                      # (the folder can no longer take them: say a full disk)
            try:
                (Path(t) / "end_a").touch()
                proc.wait()
                time.sleep(2)
                self.assertTrue((unity / "lustre_prefs.state").exists())
                self.assertEqual((unity / "unknown/unknown/prefs").read_text().strip(), "2")
                self.assertEqual(Kept(user).read_text().strip(), "1")
                r = run("--user-dir", str(Path(t) / "other"))   # (no start while they wait to be taken back)
                self.assertEqual(r.returncode, 1)
                self.assertIn("could not take back", r.stderr)
            finally:
                os.chmod(user, 0o755)
            run()
            self.assertEqual((user / "seen").read_text().strip(), "2")
            self.assertEqual(Kept(user).read_text().strip(), "3")
            self.assertFalse(unity.exists())

    @unittest.skipUnless(LINUX and shutil.which("sh") and os.geteuid() != 0, "no POSIX shell, or root (writes anywhere)")
    def test_a_user_folder_it_cannot_write_keeps_nothing_and_removes_only_the_runs_own(self):
        with tempfile.TemporaryDirectory() as t:
            game, home, run = self.standin(t)
            locked, out = Path(t) / "locked", Path(t) / "out"
            locked.mkdir()
            out.mkdir()
            os.chmod(locked, 0o555)
            try:
                stray = home / ".config/unity3d/unknown/unknown/prefs"
                run("--user-dir", str(locked), STANDIN_OUT=str(out))   # the run's own prefs go
                self.assertEqual((out / "args").read_text().split("\n")[:2], ["-logFile", "-"])
                self.assertFalse((home / ".config/unity3d").exists())
                stray.parent.mkdir(parents=True)
                stray.write_text("5\n")
                run("--user-dir", str(locked), STANDIN_OUT=str(out))   # another program's stay, as the game left them
                self.assertTrue(stray.exists())
                self.assertEqual(list(locked.iterdir()), [])
            finally:
                os.chmod(locked, 0o755)

    def test_development_players_leave_the_shared_prefs_alone(self):
        src = (ROOT / "Assets/Editor/BdspWinBuild/BdspWinBuild.cs").read_text(encoding="utf-8")
        self.assertIn("LinuxLauncher(PlayerSettings.companyName, PlayerSettings.productName, false)", src)


def unity_player(name):
    """A file of the configured Unity editor's Windows support; None when there is no such editor here."""
    editor = product.paths.CFG.get("unity") or ""
    if product.paths.UNITY_VERSION not in editor:
        return None
    path = Path(editor).parent / "Data" / "PlaybackEngines" / "WindowsStandaloneSupport" / name
    return path if path.is_file() else None


class WindowsLauncherTests(unittest.TestCase):
    OURS = LAUNCHER / "bin" / "Lustre.exe"

    def stand_in(self, path, version=None, change=None):
        """A program or library that exports what our Lustre.exe does; version: with this Direct3D 12 number instead; change:
        (bytes, other bytes of the same length), found once."""
        data = self.OURS.read_bytes()
        if version is not None:
            there = product.pe_exports.exports(self.OURS)["D3D12SDKVersion"]
            # (the number lies in the read-only data, 4 bytes on a multiple of 4: the one place whose change the reader sees)
            for at in range(0, len(data) - 3, 4):
                if data[at:at + 4] == there.to_bytes(4, "little"):
                    path.parent.mkdir(parents=True, exist_ok=True)
                    path.write_bytes(data[:at] + version.to_bytes(4, "little") + data[at + 4:])
                    if product.pe_exports.exports(path)["D3D12SDKVersion"] == version:
                        return
            self.fail("the Direct3D 12 number was not found")
        if change:
            self.assertEqual((data.count(change[0]), len(change[0])), (1, len(change[1])))
            data = data.replace(*change)
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)

    def install(self, unitys, core):
        """install_windows_launcher on a player with this executable of Unity's and this D3D12Core.dll (stand_in's arguments);
        what it says when it stops, else None (ours is then in place)."""
        with tempfile.TemporaryDirectory() as t:
            player = Path(t)
            self.stand_in(player / "Lustre.exe", **unitys)
            if core is not None:
                self.stand_in(player / "D3D12" / "D3D12Core.dll", **core)
            try:
                with contextlib.redirect_stdout(io.StringIO()):
                    product.install_windows_launcher(str(player))
            except SystemExit as e:
                return str(e)
            self.assertEqual((player / "Lustre.exe").read_bytes(), self.OURS.read_bytes())
            return None

    def test_it_takes_the_place_of_an_executable_with_the_same_exports(self):
        # (Unity's is another program, with the same exports)
        self.assertIsNone(self.install({"change": (b"cannot be run in DOS mode", b"cannot be run in dos mode")}, {}))

    def test_the_build_stops_when_unitys_executable_exports_something_else(self):
        number = product.pe_exports.exports(self.OURS)["D3D12SDKVersion"]
        said = self.install({"version": number + 1}, {"version": number + 1})
        self.assertIn("D3D12SDKVersion is %d there, %d here" % (number + 1, number), said or "")
        said = self.install({"change": (b".\\D3D12\\\0", b".\\D3D13\\\0")}, {})
        self.assertIn("D3D12SDKPath", said or "")
        said = self.install({"change": (b"NvOptimusEnablement\0", b"NvOptimusEnablemenu\0")}, {})
        self.assertIn("NvOptimusEnablemenu is 1 there, missing here", said or "")

    def test_the_build_stops_when_the_players_direct3d_is_another(self):
        number = product.pe_exports.exports(self.OURS)["D3D12SDKVersion"]
        said = self.install({}, {"version": number - 1})
        self.assertIn("names Direct3D 12 version %d" % number, said or "")
        self.assertIn("D3D12Core.dll cannot be read", self.install({}, None) or "")

    def test_a_finished_player_with_another_direct3d_is_refused(self):
        number = product.pe_exports.exports(self.OURS)["D3D12SDKVersion"]
        with tempfile.TemporaryDirectory() as t:
            p = Path(t) / "product_win64_x"
            self.stand_in(p / "Lustre.exe")
            self.stand_in(p / "D3D12" / "D3D12Core.dll", version=number + 1)
            with self.assertRaisesRegex(SystemExit, "names Direct3D 12 version"):
                product.check_launcher(str(p))

    @unittest.skipUnless(unity_player("Variations/win64_player_nondevelopment_coreclr/WindowsPlayer.exe"),
                         "the project's Unity editor with its Windows support is not set up here")
    def test_it_exports_what_this_unitys_own_executable_does(self):
        product.check_launcher_exports(self.OURS, unity_player("Variations/win64_player_nondevelopment_coreclr/WindowsPlayer.exe"))
        core = product.pe_exports.exports(unity_player("External/AgilitySDK/x64/D3D12Core.dll"))
        self.assertEqual(product.pe_exports.exports(self.OURS)["D3D12SDKVersion"], core["D3D12SDKVersion"])

    def test_the_committed_executable_matches_its_checksum(self):
        exe = LAUNCHER / "bin" / "Lustre.exe"
        self.assertEqual(hashlib.sha256(exe.read_bytes()).hexdigest(), product.launcher_sha256())
        self.assertEqual(exe.read_bytes()[:2], b"MZ")

    def test_check_launcher_refuses_unitys_own_executable(self):
        with tempfile.TemporaryDirectory() as t:
            p = Path(t) / "product_win64_x"
            p.mkdir()
            shutil.copy2(LAUNCHER / "bin" / "Lustre.exe", p / "Lustre.exe")
            self.stand_in(p / "D3D12" / "D3D12Core.dll")
            product.check_launcher(str(p))
            (p / "Lustre.exe").write_bytes(b"MZ unity's own")
            with self.assertRaises(SystemExit):
                product.check_launcher(str(p))

    def test_the_executable_says_what_it_is(self):
        """Lustre.exe carries VERSION's version and date, the release number there is the player's own (PcFolder.Release), and the notes name the version."""
        version = dict(x.split("=", 1) for x in (LAUNCHER / "VERSION").read_text().split())
        number = re.search(r"public const int Release = (\d+);",
                           (ROOT / "Assets/Scripts/_Ours/Player/PcPlatform/PcFolder.cs").read_text(encoding="utf-8")).group(1)
        self.assertEqual(version["release"], number, "set native/windows_launcher/VERSION and run build.sh")
        exe = (LAUNCHER / "bin/Lustre.exe").read_bytes()
        pe = int.from_bytes(exe[0x3C:0x40], "little")
        self.assertEqual(time.strftime("%Y-%m-%d", time.gmtime(int.from_bytes(exe[pe + 8:pe + 12], "little"))), version["date"])
        fixed = exe.index(bytes.fromhex("bd04effe"))                        # (VS_FIXEDFILEINFO's signature)
        words = [int.from_bytes(exe[fixed + at:fixed + at + 2], "little") for at in (10, 8, 14, 12)]
        self.assertEqual(words, [int(x) for x in version["version"].split(".")] + [0], "run native/windows_launcher/build.sh")
        self.assertTrue((ROOT / "docs/RELEASE_NOTES.md").read_text(encoding="utf-8").startswith("# Lustre %s\n" % version["version"]))
        for text in (version["version"], "CompanyName", "FileDescription", "ProductName", "https://github.com/Lustre-BDSP/Lustre"):
            self.assertIn(text.encode("utf-16-le"), exe)

    @unittest.skipUnless(os.access(MINGW, os.X_OK) or shutil.which(MINGW), "no MinGW-w64 compiler for native/windows_launcher/build.sh")
    def test_build_sh_is_reproducible(self):
        """With the compiler bin/TOOLCHAIN names: the committed bytes. With another one (CC_WIN): two builds, the same bytes."""
        same_compiler = (subprocess.run([MINGW, "--version"], capture_output=True, text=True).stdout.splitlines()[:1] ==
                         (LAUNCHER / "bin/TOOLCHAIN").read_text().splitlines()[:1])
        built = []
        with tempfile.TemporaryDirectory() as t:
            for n in range(1 if same_compiler else 2):
                copy = Path(t) / ("windows_launcher%d" % n)
                shutil.copytree(LAUNCHER, copy)
                with contextlib.redirect_stdout(io.StringIO()):
                    subprocess.run(["bash", str(copy / "build.sh")], check=True, stdout=subprocess.DEVNULL)   # (as a maintainer)
                built.append((copy / "bin/Lustre.exe").read_bytes())
        if same_compiler:
            self.assertEqual(built[0], (LAUNCHER / "bin/Lustre.exe").read_bytes())
        else:
            self.assertEqual(built[0], built[1])



# A stand-in UnityPlayer.dll for Wine: UnityMain2 reads a value from the current user's Software\unknown\unknown (where this
# Unity keeps the engine prefs), writes it one higher, as Unity does when it quits, and returns. STUB_MODE: crash (ends without
# writing), kill (writes, then ends the process with no clean-up at all: the launcher killed; its watching copy cleans up),
# killall (the same after it ends every other Lustre.exe - the watching copy too), exitprocess (writes, then ExitProcess inside
# UnityMain2, as Unity's "Failed to initialize player" with no Vulkan GPU), crtexit (exit(1) inside UnityMain2 without writing,
# as the same with -force-d3d11), exit (ends the process at once
# after the launcher's exported clean-up, as PcArgs.Exit), relaunch (starts Lustre.exe
# again first, as the game's restarts on Windows do, and quits 1.5 s later); STUB_SLEEP: milliseconds before it writes. Each
# run appends "seen <n>" to STUB_OUT.
STUB_DLL = r"""
#include <windows.h>
#include <tlhelp32.h>
#include <stdio.h>
#include <stdlib.h>
#include <wchar.h>
#define KEY L"Software\\unknown\\unknown"
#define CU ((HKEY)(ULONG_PTR)0x80000001)   /* the current user's registry hive */
static void Out(DWORD v)
{
    wchar_t p[1024];
    if (!GetEnvironmentVariableW(L"STUB_OUT", p, 1024)) return;
    FILE *f = _wfopen(p, L"a");
    if (f) { fprintf(f, "seen %lu\n", (unsigned long)v); fclose(f); }
}
__declspec(dllexport) int UnityMain2(HINSTANCE instance, LPCWSTR unused, LPWSTR line, int show)
{
    (void)instance; (void)unused; (void)line; (void)show;
    wchar_t mode[64] = L"";
    GetEnvironmentVariableW(L"STUB_MODE", mode, 64);
    HKEY k;
    DWORD seen = 0, size = 4, type;
    if (RegOpenKeyExW(CU, KEY, 0, KEY_READ, &k) == ERROR_SUCCESS)
    {
        RegQueryValueExW(k, L"ViewerSettings_h1", NULL, &type, (BYTE *)&seen, &size);
        RegCloseKey(k);
    }
    Out(seen);
    if (!wcscmp(mode, L"tell"))                       /* as Unity: a log in the place of the output; then PcArgs.ToTerminal */
    {
        wchar_t kept[32];
        DWORD done;
        SetStdHandle(STD_OUTPUT_HANDLE, NULL);
        if (GetEnvironmentVariableW(L"LUSTRE_STDOUT", kept, 32)) WriteFile((HANDLE)(ULONG_PTR)_wcstoui64(kept, NULL, 10), "progress 0.5\n", 13, &done, NULL);
    }
    if (!wcscmp(mode, L"relaunch"))
    {
        SetEnvironmentVariableW(L"STUB_MODE", L"");
        wchar_t exe[MAX_PATH];
        GetModuleFileNameW(NULL, exe, MAX_PATH);
        STARTUPINFOW si = { sizeof si };
        PROCESS_INFORMATION pi;
        if (CreateProcessW(exe, NULL, NULL, NULL, FALSE, 0, NULL, NULL, &si, &pi)) { CloseHandle(pi.hThread); CloseHandle(pi.hProcess); }
        Sleep(1500);
    }
    if (!wcscmp(mode, L"crash")) return 9;
    if (!wcscmp(mode, L"crtexit")) exit(1);
    wchar_t wait[16];
    if (GetEnvironmentVariableW(L"STUB_SLEEP", wait, 16)) Sleep((DWORD)_wtoi(wait));
    DWORD v = seen + 1;
    if (RegCreateKeyExW(CU, KEY, 0, NULL, 0, KEY_SET_VALUE, NULL, &k, NULL) == ERROR_SUCCESS)
    {
        RegSetValueExW(k, L"ViewerSettings_h1", 0, REG_DWORD, (BYTE *)&v, 4);
        RegCloseKey(k);
    }
    if (!wcscmp(mode, L"exitprocess")) ExitProcess(0);
    if (!wcscmp(mode, L"killall"))                                        /* every other Lustre.exe (the watching copy) first */
    {
        HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        PROCESSENTRY32W e = { sizeof e };
        for (BOOL more = Process32FirstW(snap, &e); more; more = Process32NextW(snap, &e))
            if (e.th32ProcessID != GetCurrentProcessId() && !_wcsicmp(e.szExeFile, L"Lustre.exe"))
            {
                HANDLE h = OpenProcess(PROCESS_TERMINATE, FALSE, e.th32ProcessID);
                if (h) { TerminateProcess(h, 9); CloseHandle(h); }
            }
        CloseHandle(snap);
    }
    if (!wcscmp(mode, L"kill") || !wcscmp(mode, L"killall")) TerminateProcess(GetCurrentProcess(), 9);   /* no clean-up in it */
    if (!wcscmp(mode, L"exit"))
    {
        void (*after)(void) = (void (*)(void))(void *)GetProcAddress(GetModuleHandleW(NULL), "LustreLauncherAfterRun");
        if (after) after();
        TerminateProcess(GetCurrentProcess(), 3);
    }
    return 7;
}
"""


def kept_values(folder):
    """the prefs kept in a folder's settings.ini (launcher.c Serialize, base64): {name: (type, data)}."""
    lines = [x for x in (Path(folder) / "settings.ini").read_bytes().split(b"\n") if x.startswith(b"engine_prefs_windows=")]
    assert len(lines) == 1, lines
    b = base64.b64decode(lines[0].split(b"=", 1)[1], validate=True)
    assert b[:4] == b"LPRF", b[:8]
    out, p = {}, 8
    while p + 8 <= len(b):
        kind, n = int.from_bytes(b[p:p + 4], "little"), int.from_bytes(b[p + 4:p + 8], "little")
        p += 8
        name = b[p:p + n * 2].decode("utf-16-le")
        p += n * 2
        m = int.from_bytes(b[p:p + 4], "little")
        out[name] = (kind, b[p + 4:p + 4 + m])
        p += 4 + m
    return out




@unittest.skipUnless(os.environ.get("LUSTRE_WINE_TESTS") and shutil.which("wine") and os.access(MINGW, os.X_OK),
                     "LUSTRE_WINE_TESTS=<work folder, not /tmp: a Wine prefix is ~400 MB>, wine and a MinGW-w64 compiler")
class WineLauncherTests(unittest.TestCase):
    """our Lustre.exe under Wine with a stand-in player: the engine prefs kept in the user folder across quits, restarts,
    ends at once and crashes; another program's key put back."""

    def test_the_engine_prefs_are_kept_in_the_user_folder(self):
        work = Path(tempfile.mkdtemp(prefix="wine_launcher_test.", dir=os.environ["LUSTRE_WINE_TESTS"]))   # (one per run)
        env = dict(os.environ, WINEPREFIX=str(work / "prefix"), WINEDEBUG="-all", WINEDLLOVERRIDES="mscoree,mshtml=")
        env.pop("BDSP_USER_DIR", None)
        self.addCleanup(shutil.rmtree, work, True)
        self.addCleanup(subprocess.run, ["wineserver", "-k"], env=env, stderr=subprocess.DEVNULL)   # (first: this prefix's)
        game = work / "game"
        game.mkdir(parents=True)
        shutil.copy2(LAUNCHER / "bin" / "Lustre.exe", game / "Lustre.exe")
        (work / "stub.c").write_text(STUB_DLL)
        subprocess.run([MINGW, "-O1", "-shared", "-o", str(game / "UnityPlayer.dll"), str(work / "stub.c")], check=True)
        subprocess.run(["wineboot", "-i"], env=env, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        out = work / "out.txt"
        winout = subprocess.run(["winepath", "-w", str(out)], env=env, capture_output=True, text=True).stdout.strip()

        settings = game / "settings.ini"
        settings.write_bytes(b"# mine\r\nvsync=0")             # (a last line without its end)

        def run(mode=""):
            subprocess.run(["wine", str(game / "Lustre.exe")], env=dict(env, STUB_MODE=mode, STUB_OUT=winout), cwd=game,
                           stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=120)
            subprocess.run(["wineserver", "-w"], env=env, timeout=120)       # (a relaunched one too)

        def start(name, ms, *args, wait=True):
            path = work / (name + ".txt")
            w = subprocess.run(["winepath", "-w", str(path)], env=env, capture_output=True, text=True).stdout.strip()
            proc = subprocess.Popen(["wine", str(game / "Lustre.exe"), *args], env=dict(env, STUB_SLEEP=str(ms), STUB_OUT=w),
                                    cwd=game, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            for _ in range(200 if wait else 0):
                if path.exists():
                    return proc, path
                time.sleep(0.05)
            if wait:
                self.fail("the stand-in never started")
            return proc, path

        def key(name):
            return subprocess.run(["wine", "reg", "query", "HKCU\\Software\\" + name], env=env,
                                  capture_output=True, text=True)

        def kept():
            return int.from_bytes(kept_values(game)["ViewerSettings_h1"][1], "little")

        def seen():
            return [int(l.split()[1]) for l in out.read_text().splitlines()]

        def no_keys():
            for name in ("unknown\\unknown", "Lustre\\Lustre", "Lustre", "unknown"):
                self.assertNotEqual(key(name).returncode, 0, name)

        run()
        self.assertEqual(seen(), [0])
        self.assertEqual(kept(), 1)
        self.assertTrue(settings.read_bytes().startswith(b"# mine\r\nvsync=0\nengine_prefs_windows="))
        no_keys()
        run()                                             # a quit and a start
        self.assertEqual(seen()[-1], 1)
        self.assertEqual(kept(), 2)
        no_keys()
        run("relaunch")                                   # the new one waits for the old one's clean-up
        self.assertEqual(seen()[-2:], [2, 3])
        self.assertEqual(kept(), 4)
        no_keys()
        run("exit")                                       # PcArgs.Exit: the exported clean-up, then the process ends
        self.assertEqual(seen()[-1], 4)
        self.assertEqual(kept(), 5)
        no_keys()
        run("crash")                                      # nothing written: what was kept stays
        self.assertEqual(seen()[-1], 5)
        self.assertEqual(kept(), 5)
        no_keys()
        run("kill")                                       # killed: the watching copy takes them back once it is gone
        self.assertEqual(seen()[-1], 5)
        self.assertEqual(kept(), 6)
        no_keys()
        self.assertNotEqual(key("LustreLauncher").returncode, 0)
        run("exitprocess")                                # Unity's own end inside UnityMain2 (no Vulkan GPU): the same
        self.assertEqual(seen()[-1], 6)
        self.assertEqual(kept(), 7)
        no_keys()
        self.assertNotEqual(key("LustreLauncher").returncode, 0)
        run("crtexit")                                    # through exit(), nothing written: what was kept stays
        self.assertEqual(seen()[-1], 7)
        self.assertEqual(kept(), 7)
        no_keys()
        self.assertNotEqual(key("LustreLauncher").returncode, 0)
        run("killall")                                    # the watching copy killed too: the state and Unity's copy stay...
        self.assertEqual(seen()[-1], 7)
        self.assertEqual(kept(), 7)
        self.assertIn("run", key("LustreLauncher").stdout)
        self.assertIn("ViewerSettings_h1", key("unknown\\unknown").stdout)
        for bogus in ("999999", "999998"):                # a watcher whose handle is not one: its wait fails, it touches nothing
            subprocess.run(["wine", str(game / "Lustre.exe"), "--lustre-after-run=" + bogus], env=env, cwd=game,
                           stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=120)
            subprocess.run(["wineserver", "-w"], env=env, timeout=120)
            self.assertIn("run", key("LustreLauncher").stdout)
            self.assertIn("ViewerSettings_h1", key("unknown\\unknown").stdout)
        self.assertEqual(seen()[-1], 7)                   # (nor did it start the game)
        run()                                             # ...and the next start takes it back first
        self.assertEqual(seen()[-1], 8)
        self.assertEqual(kept(), 9)
        no_keys()
        self.assertNotEqual(key("LustreLauncher").returncode, 0)
        subprocess.run(["wine", "reg", "add", "HKCU\\Software\\unknown\\unknown", "/v", "Other", "/t", "REG_SZ",
                        "/d", "another program's", "/f"], env=env, check=True, capture_output=True)
        run()                                             # another program's key: aside for the run, then back
        self.assertEqual(seen()[-1], 9)
        self.assertEqual(kept(), 10)
        q = key("unknown\\unknown").stdout
        self.assertIn("another program's", q)
        self.assertNotIn("ViewerSettings_h1", q)
        self.assertNotIn("Other", kept_values(game))
        self.assertEqual(key("Lustre").returncode != 0, True)
        self.assertEqual(sorted(p.name for p in (game / "cache").iterdir()), [])
        # two runs at once, either one ending first: the second joins, the last takes them back; the other key stays
        for first_ms, second_ms in ((3000, 1000), (1000, 3000)):
            before = kept()
            a, a_out = start("a", first_ms)
            b, b_out = start("b", second_ms)
            a.wait(timeout=120)
            b.wait(timeout=120)
            subprocess.run(["wineserver", "-w"], env=env, timeout=120)
            self.assertEqual([a_out.read_text().split()[1], b_out.read_text().split()[1]], [str(before)] * 2)
            self.assertEqual(kept(), before + 1)
            q = key("unknown\\unknown").stdout
            self.assertIn("another program's", q)
            self.assertNotIn("ViewerSettings_h1", q)
            self.assertNotEqual(key("Lustre").returncode, 0)
            self.assertEqual(sorted(p.name for p in (game / "cache").iterdir()), [])
            a_out.unlink()
            b_out.unlink()
        # another program's key with a subkey cannot be set aside whole: it is left as it is, and not taken as ours
        subprocess.run(["wine", "reg", "add", "HKCU\\Software\\unknown\\unknown\\Sub", "/v", "x", "/t", "REG_SZ",
                        "/d", "y", "/f"], env=env, check=True, capture_output=True)
        before = kept()
        run()
        q = key("unknown\\unknown").stdout
        self.assertIn("another program's", q)
        self.assertIn("Sub", q)
        self.assertEqual(kept(), before)                  # (Unity's copy went to the left-alone key; nothing taken)
        self.assertNotEqual(key("Lustre").returncode, 0)
        # another user folder while a run goes: refused (it shows why and waits for OK: stopped here), the run unharmed
        subprocess.run(["wine", "reg", "delete", "HKCU\\Software\\unknown", "/f"], env=env, capture_output=True)
        before = kept()
        a, a_out = start("a", 6000)
        b, b_out = start("b", 0, "--user-dir", "other", wait=False)
        time.sleep(4)
        self.assertFalse(b_out.exists())
        self.assertIsNone(b.poll())                       # (its message box)
        b.kill()
        b.wait()
        a.wait(timeout=120)
        subprocess.run(["wineserver", "-w"], env=env, timeout=120)
        self.assertEqual(a_out.read_text().split()[1], str(before))
        self.assertEqual(kept(), before + 1)
        no_keys()
        # the game in program\\: the executable above it starts it, waits, and hands back its exit code; nothing is written in there
        (game / "program").mkdir()
        for name in ("Lustre.exe", "UnityPlayer.dll"):
            shutil.copy2(game / name, game / "program" / name)
        (game / "UnityPlayer.dll").unlink()
        shutil.rmtree(game / "cache")
        shutil.rmtree(game / "logs")
        for mode in ("", "relaunch"):
            before = kept()
            ended = subprocess.run(["wine", str(game / "Lustre.exe"), "--flag", "two words"], env=dict(env, STUB_MODE=mode, STUB_OUT=winout),
                                   cwd=game, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=120)
            subprocess.run(["wineserver", "-w"], env=env, timeout=120)
            self.assertEqual(ended.returncode, 7)
            self.assertEqual(kept(), before + (2 if mode else 1))
        self.assertEqual(sorted(p.name for p in (game / "program").iterdir()), ["Lustre.exe", "UnityPlayer.dll"])
        self.assertTrue((game / "cache").is_dir() and (game / "logs").is_dir())
        self.assertFalse((game / "other/settings.ini").exists())
        no_keys()

    def test_started_by_another_program(self):
        """RecompLauncher's folder is used, and a run without a window says why it does not start and ends: nobody is there to press OK."""
        work = Path(tempfile.mkdtemp(prefix="wine_launcher_test.", dir=os.environ["LUSTRE_WINE_TESTS"]))
        env = dict(os.environ, WINEPREFIX=str(work / "prefix"), WINEDEBUG="-all", WINEDLLOVERRIDES="mscoree,mshtml=")
        env.pop("BDSP_USER_DIR", None)
        self.addCleanup(shutil.rmtree, work, True)
        self.addCleanup(subprocess.run, ["wineserver", "-k"], env=env, stderr=subprocess.DEVNULL)
        game, data = work / "game", work / "recompdata"
        (game / "program").mkdir(parents=True)
        for folder in (game, game / "program"):
            shutil.copy2(LAUNCHER / "bin" / "Lustre.exe", folder / "Lustre.exe")
        (work / "stub.c").write_text(STUB_DLL)
        player = game / "program" / "UnityPlayer.dll"
        subprocess.run([MINGW, "-O1", "-shared", "-o", str(player), str(work / "stub.c")], check=True)
        subprocess.run(["wineboot", "-i"], env=env, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

        def run(*args, **more):
            ended = subprocess.run(["wine", str(game / "Lustre.exe"), *args], env=dict(env, **more), cwd=game, capture_output=True, timeout=120)
            subprocess.run(["wineserver", "-w"], env=env, timeout=120)
            return ended.returncode, ended.stdout.decode("utf-8")

        self.assertEqual(run("-batchmode", RECOMPLAUNCHER="1", RECOMPLAUNCHER_DATA="Z:" + str(data).replace("/", "\\"))[0], 7)
        self.assertTrue((data / "logs").is_dir() and (data / "settings.ini").is_file())
        self.assertFalse((game / "logs").exists())
        for args, told in ((("--prepare",), "progress 0.5\n"), ((), "")):    # (a game's output is Unity's)
            self.assertEqual(run(*args, STUB_MODE="tell", LUSTRE_STDOUT="4"), (7, told))
        player.write_bytes(b"not a program library")
        for args in (("-batchmode", "-nographics", "--prepare"), ("--help",)):
            code, told = run(*args)
            self.assertEqual(code, 1)
            self.assertIn("Lustre could not start: UnityPlayer.dll did not load", told)


if __name__ == "__main__":
    unittest.main()
