"""release.py staging and publication: each attempt builds, checks and archives its own staged tree and publishes
it under a lock for the release name, so two attempts of one name and minute (a manual run and a build's --release) never mix
their files; a folder-only or test package is published under a name of its own and never removes a release's archive; a
package's files are its own, so a player rebuilt in place never changes a published one."""
import errno
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile
import tempfile
import threading
import time
import unittest
from unittest import mock

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "setup" / "stages"))
sys.argv = sys.argv[:1]
import release  # noqa: E402

NAME = "Lustre-linux64-20261214_2200"


def stage(release_dir, marker):
    """An attempt's staged tree with a marker file naming the attempt; returns (staging, tree)."""
    staging = release.new_staging(release_dir, NAME)
    tree = os.path.join(staging, NAME)
    os.makedirs(os.path.join(tree, "Lustre_Data"))
    Path(tree, "attempt.txt").write_text(marker, encoding="utf-8")
    Path(tree, "Lustre_Data", "attempt.txt").write_text(marker, encoding="utf-8")
    return staging, tree


def archived_marker(arc):
    with tarfile.open(arc) as t:
        return t.extractfile(NAME + "/attempt.txt").read().decode("utf-8")


WORKER = r"""
import os, shutil, sys
from pathlib import Path
stages, release_dir, who, rounds, name = sys.argv[1], sys.argv[2], sys.argv[3], int(sys.argv[4]), sys.argv[5]
sys.path.insert(0, stages)
sys.argv = sys.argv[:1]
import release
for i in range(rounds):
    staging = release.new_staging(release_dir, name)
    tree = os.path.join(staging, name)
    os.makedirs(os.path.join(tree, "Lustre_Data"))
    marker = "%s-%d" % (who, i)
    Path(tree, "attempt.txt").write_text(marker, encoding="utf-8")
    Path(tree, "Lustre_Data", "attempt.txt").write_text(marker, encoding="utf-8")
    arc = release.make_archive(tree, staging, name, "linux64")
    release.publish(release_dir, name, "release", tree, arc)
    shutil.rmtree(staging)
"""


class ConcurrentAttemptsTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="release-staging-")
        self.rel = os.path.join(self.tmp, "release")

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def test_two_attempts_of_one_name_and_minute_stage_apart(self):
        a_staging, a_tree = stage(self.rel, "A")
        b_staging, b_tree = stage(self.rel, "B")                  # (the old code removed A's <name>.partial here)
        self.assertNotEqual(a_staging, b_staging)
        self.assertIn(".%d." % os.getpid(), os.path.basename(a_staging))
        self.assertEqual(Path(a_tree, "attempt.txt").read_text(encoding="utf-8"), "A")
        self.assertEqual(Path(b_tree, "attempt.txt").read_text(encoding="utf-8"), "B")

    def test_interleaved_attempts_publish_one_attempts_folder_and_archive(self):
        a_staging, a_tree = stage(self.rel, "A")
        b_staging, b_tree = stage(self.rel, "B")
        a_arc = release.make_archive(a_tree, a_staging, NAME, "linux64")
        b_arc = release.make_archive(b_tree, b_staging, NAME, "linux64")
        final, arc = release.publish(self.rel, NAME, "release", a_tree, a_arc)
        self.assertEqual(archived_marker(arc), "A")
        final, arc = release.publish(self.rel, NAME, "release", b_tree, b_arc)
        self.assertEqual(final, os.path.join(self.rel, NAME))
        self.assertEqual(Path(final, "attempt.txt").read_text(encoding="utf-8"), "B")
        self.assertEqual(Path(final, "Lustre_Data", "attempt.txt").read_text(encoding="utf-8"), "B")
        self.assertEqual(archived_marker(arc), "B")

    def test_an_archive_does_not_say_who_packed_it(self):
        staging, tree = stage(self.rel, "A")
        os.chmod(os.path.join(tree, "attempt.txt"), 0o755)
        arc = release.make_archive(tree, staging, NAME, "linux64")
        with tarfile.open(arc) as t:
            entries = t.getmembers()
        self.assertEqual({(e.uid, e.gid, e.uname, e.gname) for e in entries}, {(0, 0, "", "")})
        if os.name != "nt":                                       # (Windows has no such mark on a file)
            self.assertEqual(next(e.mode for e in entries if e.name.endswith(NAME + "/attempt.txt")) & 0o777, 0o755)
        with tarfile.open(arc, "w:gz") as t:                      # (packed without that care: refused)
            t.add(tree, arcname=NAME, filter=lambda e: e.replace(uname="someone", deep=False))
        with self.assertRaises(SystemExit):
            release.check_archive(arc, [b"someone"])
        release.check_archive(arc, [b"other"])

    def test_a_publication_waits_for_the_names_lock(self):
        staging, tree = stage(self.rel, "A")
        arc = release.make_archive(tree, staging, NAME, "linux64")
        done = []
        with release.release_lock(self.rel, NAME):
            th = threading.Thread(target=lambda: done.append(release.publish(self.rel, NAME, "release", tree, arc)))
            th.start()
            time.sleep(0.4)
            self.assertFalse(done)
            self.assertFalse(os.path.exists(os.path.join(self.rel, NAME)))
        th.join(10)
        self.assertTrue(done)
        self.assertTrue(os.path.isdir(os.path.join(self.rel, NAME)))

    def test_a_publication_cut_short_puts_the_earlier_release_back(self):
        staging, tree = stage(self.rel, "A")
        a_final, a_arc = release.publish(self.rel, NAME, "release", tree, release.make_archive(tree, staging, NAME, "linux64"))
        staging, tree = stage(self.rel, "B")
        arc = release.make_archive(tree, staging, NAME, "linux64")
        real = os.rename
        def failing(src, dst):
            if src == arc:
                raise OSError("disk full")
            return real(src, dst)
        with mock.patch("os.rename", failing):
            with self.assertRaises(OSError):
                release.publish(self.rel, NAME, "release", tree, arc)
        self.assertEqual(Path(a_final, "attempt.txt").read_text(encoding="utf-8"), "A")
        self.assertEqual(archived_marker(a_arc), "A")
        self.assertEqual(Path(tree, "attempt.txt").read_text(encoding="utf-8"), "B")         # (back in its staging)

    def test_two_concurrent_processes_never_mix_a_folder_and_an_archive(self):
        env = dict(os.environ, PYTHONDONTWRITEBYTECODE="1")
        stages = str(REPO / "setup" / "stages")
        procs = [subprocess.Popen([sys.executable, "-I", "-c", WORKER, stages, self.rel, who, "12", NAME], env=env,
                                  stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
                 for who in ("manual", "build")]
        outs = [p.communicate(timeout=300)[0].decode("utf-8", "replace") for p in procs]
        for p, out in zip(procs, outs):
            self.assertEqual(p.returncode, 0, out)
        final = os.path.join(self.rel, NAME)
        folder = Path(final, "attempt.txt").read_text(encoding="utf-8")
        self.assertEqual(Path(final, "Lustre_Data", "attempt.txt").read_text(encoding="utf-8"), folder)
        self.assertEqual(archived_marker(final + ".tar.gz"), folder)
        self.assertEqual(sorted(e for e in os.listdir(self.rel) if not e.startswith(".")), [NAME, NAME + ".tar.gz"])
        self.assertEqual(os.listdir(os.path.join(self.rel, ".staging")), [])


class FolderOnlyTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="release-folder-")
        self.rel = os.path.join(self.tmp, "release")
        staging, tree = stage(self.rel, "download")
        self.final, self.arc = release.publish(self.rel, NAME, "release", tree,
                                               release.make_archive(tree, staging, NAME, "linux64"))
        self.arc_stat = os.stat(self.arc)
        self.arc_bytes = Path(self.arc).read_bytes()

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def assert_release_untouched(self):
        self.assertEqual(Path(self.arc).read_bytes(), self.arc_bytes)
        self.assertEqual(os.stat(self.arc).st_ino, self.arc_stat.st_ino)
        self.assertEqual(Path(self.final, "attempt.txt").read_text(encoding="utf-8"), "download")

    def test_a_folder_only_run_next_to_a_release_keeps_its_archive(self):
        for kind, marker in (("folder", "folder-1"), ("test", "test-1"), ("folder", "folder-2")):
            _, tree = stage(self.rel, marker)
            final, arc = release.publish(self.rel, NAME, kind, tree)
            self.assertIsNone(arc)
            self.assertEqual(final, os.path.join(self.rel, NAME + "-" + kind))
            self.assertEqual(Path(final, "attempt.txt").read_text(encoding="utf-8"), marker)
            self.assert_release_untouched()
        self.assertEqual(sorted(e for e in os.listdir(self.rel) if not e.startswith(".")),
                         [NAME, NAME + "-folder", NAME + "-test", NAME + ".tar.gz"])

    def test_only_a_release_is_published_with_an_archive(self):
        staging, tree = stage(self.rel, "x")
        arc = release.make_archive(tree, staging, NAME, "linux64")
        for kind in ("folder", "test"):
            with self.assertRaises(ValueError):
                release.publish(self.rel, NAME, kind, tree, arc)
        with self.assertRaises(ValueError):
            release.publish(self.rel, NAME, "release", tree)
        self.assert_release_untouched()

    def test_main_removes_nothing_outside_publish(self):
        source = (REPO / "setup/stages/release.py").read_text(encoding="utf-8")
        main = source[source.index("def main():"):source.index("\ndef make_package(")]
        package = source[source.index("\ndef make_package("):source.index('\nif __name__ == "__main__":')]
        for body in (main, package):
            self.assertNotIn(".tar.gz", body)
            self.assertNotIn('".zip"', body)
            self.assertNotIn("os.rename(", body)
        self.assertNotIn("rmtree", package)
        self.assertIn("shutil.rmtree(staging, ignore_errors=True)", main)          # (only the attempt's own folder)



class PlayerRewriteTest(unittest.TestCase):
    """A published package has files of its own (release.copy_file: a reflink or a copy, never a hard link): a player rebuilt in
    place - its files written through, as a build that reuses its folder does - changes neither the folder nor the archive."""

    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="release-rewrite-")
        self.rel = os.path.join(self.tmp, "release")
        self.player = Path(self.tmp, "product_linux64_x")
        (self.player / "Lustre_Data" / "Managed").mkdir(parents=True)
        (self.player / "Lustre_Data" / "Managed" / "Lustre.Player.dll").write_bytes(b"MZ original player " * 4096)
        (self.player / "Lustre.x86_64").write_bytes(b"\x7fELF original " * 1024)

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def publish_and_rewrite(self):
        staging = release.new_staging(self.rel, NAME)
        tree = os.path.join(staging, NAME)
        for f in ("Lustre_Data/Managed/Lustre.Player.dll", "Lustre.x86_64"):
            release.copy_file(str(self.player / f), os.path.join(tree, f))
        final, arc = release.publish(self.rel, NAME, "release", tree, release.make_archive(tree, staging, NAME, "linux64"))
        shutil.rmtree(staging)
        before = {f: Path(final, f).read_bytes() for f in ("Lustre_Data/Managed/Lustre.Player.dll", "Lustre.x86_64")}
        arc_bytes = Path(arc).read_bytes()
        for f in before:
            self.assertEqual(os.stat(Path(final, f)).st_nlink, 1, f)               # (no hard link to the player)
            self.assertNotEqual(os.stat(Path(final, f)).st_ino, os.stat(self.player / f).st_ino)
            with open(self.player / f, "r+b") as w:                               # (rewritten in place, not replaced)
                w.write(b"REBUILT!" * 64)
            self.assertTrue((self.player / f).read_bytes().startswith(b"REBUILT!"))
        for f, data in before.items():
            self.assertEqual(Path(final, f).read_bytes(), data, f)
        self.assertEqual(Path(arc).read_bytes(), arc_bytes)
        with tarfile.open(arc) as t:
            self.assertEqual(t.extractfile(NAME + "/Lustre_Data/Managed/Lustre.Player.dll").read(),
                             before["Lustre_Data/Managed/Lustre.Player.dll"])

    def test_a_player_rewritten_in_place_leaves_a_published_package_as_it_was(self):
        self.publish_and_rewrite()                         # (a reflink on btrfs/XFS, else the plain copy)

    @unittest.skipIf(os.name == "nt", "no reflinks on Windows")
    def test_without_reflinks_the_package_gets_plain_copies(self):
        with mock.patch("fcntl.ioctl", side_effect=OSError(errno.EOPNOTSUPP, "no reflink here")):
            self.publish_and_rewrite()

    def test_copy_file_keeps_the_players_file_times(self):
        src = self.player / "Lustre.x86_64"
        os.utime(src, (1_700_000_000, 1_700_000_000))
        dst = Path(self.tmp, "copy", "Lustre.x86_64")
        release.copy_file(str(src), str(dst))
        self.assertEqual(int(os.stat(dst).st_mtime), 1_700_000_000)
        self.assertEqual(dst.read_bytes(), src.read_bytes())

class ReleaseNumberTest(unittest.TestCase):
    """A release number stands for one release (PcFolder.Release; the tags release-<number>)."""

    def test_a_number_that_is_out_is_refused(self):
        self.assertIsNone(release.release_problem(1, "aaa", {}))
        self.assertIsNone(release.release_problem(1, "aaa", {1: ["aaa"]}))                # (the release itself, packed again)
        self.assertIsNone(release.release_problem(3, "ccc", {1: ["aaa"], 2: ["bbb"]}))
        self.assertIn("to 2", release.release_problem(1, "bbb", {1: ["aaa"]}))
        self.assertIn("to 6", release.release_problem(4, "ccc", {3: ["aaa"], 5: ["bbb"]}))

    def test_a_fix_of_a_release_keeps_its_number(self):
        self.assertIsNone(release.release_problem(1, "bbb", {1: ["aaa"]}, 1))
        self.assertIn("to 3", release.release_problem(1, "ccc", {1: ["aaa"], 2: ["bbb"]}, 1))      # (a newer release is out)
        self.assertIn("to 3", release.release_problem(2, "ccc", {2: ["bbb"]}, 1))

    def test_every_fix_of_a_release_can_be_packed_again(self):
        """1.0.9 and 1.0.10 of Lustre 1 have the number 1 both; Git lists .10 first."""
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder, *release.RELEASE_SOURCE.split("/"))
            source.parent.mkdir(parents=True)
            git = lambda *a: subprocess.run(["git", "-C", folder, "-c", "user.name=t", "-c", "user.email=t@localhost", *a], check=True, capture_output=True, text=True).stdout.strip()
            git("init", "-q")
            commits = []
            for name in ("1.0.9", "1.0.10"):
                source.write_text("public const int Release = 1; // %s\n" % name)
                git("add", ".")
                git("commit", "-q", "-m", name)
                git("tag", "release-" + name)
                commits.append(git("rev-parse", "HEAD"))
            with mock.patch.object(release.paths, "PROJECT", folder):
                tags = release.release_tags()
        self.assertEqual({n: sorted(c) for n, c in tags.items()}, {1: sorted(commits)})
        for commit in commits:
            self.assertIsNone(release.release_problem(1, commit, tags))
        self.assertIn("to 2", release.release_problem(1, "ccc", tags))

    def test_the_number_and_the_tags_are_read(self):
        self.assertGreaterEqual(release.release_number(), 1)
        self.assertIsInstance(release.release_tags(), dict)


if __name__ == "__main__":
    unittest.main()
