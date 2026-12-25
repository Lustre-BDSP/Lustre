"""Setup stage generator: checkout() reaches the pinned commit when the source's branch is behind the pin but the commit sits on
another of its refs (a local clone whose bdsp is older, the pin on a remote-tracking branch that `git clone` does not copy), and
fails with a clear message when the commit is nowhere."""
import contextlib
import io
import os
from pathlib import Path
import shutil
import stat
import subprocess
import sys
import tempfile
import unittest

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "setup" / "stages"))
import generator  # noqa: E402


def git(*args, cwd=None):
    return subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@localhost", "-c", "init.defaultBranch=main"]
                          + list(args), cwd=cwd, check=True, capture_output=True, text=True).stdout.strip()


def remove_tree(path):
    """shutil.rmtree that also removes read-only files (Git's objects on Windows), with no external rm."""
    def retry(func, p, _exc):
        os.chmod(p, stat.S_IWRITE)
        func(p)
    if sys.version_info >= (3, 12):
        shutil.rmtree(path, onexc=retry)
    else:
        shutil.rmtree(path, onerror=retry)


class CheckoutTest(unittest.TestCase):
    def setUp(self):
        self.t = Path(tempfile.mkdtemp())
        self.addCleanup(remove_tree, self.t)
        work = self.t / "work"
        git("init", "-q", str(work))
        (work / "a.txt").write_text("old\n")
        git("add", "a.txt", cwd=work)
        git("commit", "-q", "-m", "old", cwd=work)
        self.old = git("rev-parse", "HEAD", cwd=work)
        (work / "a.txt").write_text("pinned\n")
        git("commit", "-q", "-am", "pinned", cwd=work)
        self.pin = git("rev-parse", "HEAD", cwd=work)
        # the source: a bare repository whose bdsp is the OLD commit; the pin only on a remote-tracking ref
        self.source = self.t / "source.git"
        git("init", "-q", "--bare", str(self.source))
        git("push", "-q", str(self.source), "%s:refs/heads/bdsp" % self.old, cwd=work)
        self.work = work
        # an earlier setup's clone, made before the pin reached the source (a local clone copies every object it has)
        self.early = self.t / "src_early"
        git("clone", "-q", "--no-checkout", str(self.source), str(self.early))
        git("push", "-q", str(self.source), "%s:refs/remotes/fork/bdsp" % self.pin, cwd=work)
        self.man = {"repo": "https://example.invalid/Cpp2IL.git", "branch": "bdsp", "commit": self.pin}

    def run_checkout(self, man, source, src):
        with contextlib.redirect_stdout(io.StringIO()):
            generator.checkout(man, source, str(src))

    def test_a_fresh_clone_of_a_source_whose_branch_is_behind(self):
        src = self.t / "src_fresh"
        self.run_checkout(self.man, str(self.source), src)
        self.assertEqual(git("rev-parse", "HEAD", cwd=src), self.pin)
        self.assertEqual((src / "a.txt").read_text(), "pinned\n")

    def test_an_earlier_clone_at_the_old_commit(self):
        src = self.early
        self.assertFalse(generator.has_commit(str(src), self.pin))
        self.run_checkout(self.man, str(self.source), src)
        self.assertEqual(git("rev-parse", "HEAD", cwd=src), self.pin)

    def test_a_commit_that_is_nowhere_fails_clearly(self):
        man = dict(self.man, commit="0123456789abcdef0123456789abcdef01234567", repo=str(self.source))
        with self.assertRaises(SystemExit) as e:
            with contextlib.redirect_stderr(io.StringIO()):
                self.run_checkout(man, None, self.t / "src_none")
        self.assertIn("neither branch bdsp", str(e.exception))
        self.assertIn(man["commit"], str(e.exception))

    def test_a_pin_that_is_not_a_full_commit_id_is_refused(self):
        for bad in (self.pin[:10], "--upload-pack=touch x", self.pin.upper()):
            with self.assertRaises(SystemExit) as e:
                self.run_checkout(dict(self.man, commit=bad), str(self.source), self.t / "src_bad")
            self.assertIn("not a full commit id", str(e.exception))


if __name__ == "__main__":
    unittest.main()
