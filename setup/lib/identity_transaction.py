"""Crash-resumable publication of a prepared export tree.

An identity map must survive metadata rewrites. Preparation therefore uses an independent tree; the complete before/after
rosters and caller's map are persisted before two directory renames publish it. The caller owns the preparation callback
and must write only inside its supplied staging tree. Completed export trees may later be consumed by merge; their durable
receipt/marker remain sufficient for the normalise stage's established completed-run skip.
"""
import contextlib
import hashlib
import json
import os
from pathlib import Path
import shutil
import stat
import tempfile

FORMAT = 1


def digest(path):
    value = hashlib.sha256()
    with Path(path).open("rb") as source:
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            value.update(chunk)
    return value.hexdigest()


def sync_directory(path):
    # POSIX directory fsync makes the receipt and rename ordering durable. Windows supports the process-crash protocol;
    # power-loss durability of directory entries needs a separate native-platform proof, not an assumed POSIX guarantee.
    if os.name == "nt":
        return
    descriptor = os.open(path, os.O_RDONLY | getattr(os, "O_DIRECTORY", 0))
    try:
        os.fsync(descriptor)
    finally:
        os.close(descriptor)


def atomic_bytes(path, data):
    """Replace one owned output; flush its bytes before publishing its name."""
    path = Path(path)
    if path.is_symlink():
        raise ValueError("symbolic link at transaction output: " + str(path))
    path.parent.mkdir(parents=True, exist_ok=True)
    mode = stat.S_IMODE(path.stat().st_mode) if path.exists() else 0o644
    descriptor, filename = tempfile.mkstemp(prefix="." + path.name + ".next-", dir=path.parent)
    temporary = Path(filename)
    try:
        with os.fdopen(descriptor, "wb") as output:
            output.write(data)
            output.flush()
            os.fsync(output.fileno())
        os.chmod(temporary, mode)
        os.replace(temporary, path)
        sync_directory(path.parent)
    finally:
        temporary.unlink(missing_ok=True)



def snapshot(root):
    """Content/mode roster, including empty directories; no symlinks or special files are accepted."""
    root = Path(root)
    if root.is_symlink() or not root.is_dir():
        raise ValueError("export tree is missing or symbolic: " + str(root))
    directories, files = [], {}
    for current, names, leaves in os.walk(root, followlinks=False):
        for name in sorted(names):
            path = Path(current) / name
            if path.is_symlink():
                raise ValueError("symbolic directory in export: " + str(path))
            directories.append(path.relative_to(root).as_posix())
        for name in sorted(leaves):
            path = Path(current) / name
            info = path.lstat()
            if not stat.S_ISREG(info.st_mode):
                raise ValueError("non-regular export file: " + str(path))
            files[path.relative_to(root).as_posix()] = {
                "size": info.st_size, "sha256": digest(path), "mode": stat.S_IMODE(info.st_mode)}
    return {"directories": sorted(directories), "files": files}


def input_roster(root, patterns):
    """Fingerprint the exact files consumed by an SDK/base metadata scan, including additions and removals."""
    root = Path(root)
    if not root.exists():
        return {"exists": False, "files": {}}
    if not root.is_dir():
        raise ValueError("identity input roster root is not a directory: " + str(root))
    files = {}
    for pattern in patterns:
        parsed = Path(pattern)
        if parsed.is_absolute() or ".." in parsed.parts:
            raise ValueError("input roster pattern leaves its root")
        for path in root.glob(pattern):
            if path.is_file():
                files[path.relative_to(root).as_posix()] = digest(path)
    return {"exists": True, "files": files}


def sync_file(path):
    """Flush one file's bytes. Windows' fsync (_commit) needs a writable handle, so a read-only file is made writable
    for the flush and gets its original mode back; contents are never written."""
    if os.name != "nt":
        with open(path, "rb") as source:
            os.fsync(source.fileno())
        return
    mode = stat.S_IMODE(os.stat(path).st_mode)
    writable = mode | stat.S_IWRITE
    if writable != mode:
        os.chmod(path, writable)
    try:
        descriptor = os.open(path, os.O_RDWR | getattr(os, "O_BINARY", 0))
        try:
            os.fsync(descriptor)
        finally:
            os.close(descriptor)
    finally:
        if writable != mode:
            os.chmod(path, mode)


def sync_tree(root):
    for current, _names, leaves in os.walk(root, topdown=False):
        for name in leaves:
            sync_file(Path(current) / name)
        sync_directory(current)


@contextlib.contextmanager
def exclusive(path):
    """One publisher/recovery process at a time; the OS releases the advisory lock on process exit."""
    path = Path(path)
    if path.is_symlink():
        raise ValueError("symbolic transaction lock")
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("a+b") as handle:
        if os.name == "nt":
            import msvcrt
            if path.stat().st_size == 0:
                handle.write(b"\0"); handle.flush()
            handle.seek(0)
            try:
                msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
            except OSError as error:
                raise ValueError("another identity transaction is running") from error
            try:
                yield
            finally:
                handle.seek(0); msvcrt.locking(handle.fileno(), msvcrt.LK_UNLCK, 1)
        else:
            import fcntl
            try:
                fcntl.flock(handle.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)
            except BlockingIOError as error:
                raise ValueError("another identity transaction is running") from error
            try:
                yield
            finally:
                fcntl.flock(handle.fileno(), fcntl.LOCK_UN)


class TreeTransaction:
    def __init__(self, root, journal, marker, context, input_files=(), keep_backup=False, fault=None, input_rosters=(), validate_external=None):
        given = [Path(os.path.abspath(p)) for p in (root, journal, marker)]
        if any(p.is_symlink() for p in given):
            raise ValueError("symbolic transaction path")
        # Resolve ancestors before containment checks or creating even the lock file. An alias outside the export can
        # otherwise point the journal/marker back into the original tree and violate no-mutation preparation.
        self.root, self.journal, self.marker = (p.resolve() for p in given)
        self.context = json.loads(json.dumps(context, sort_keys=True))
        self.inputs = [Path(os.path.abspath(p)) for p in input_files]
        self.rosters = [{"root": str(Path(root).resolve()), "patterns": sorted(set(map(str, patterns)))}
                        for root, patterns in input_rosters]
        self.keep_backup, self.fault = keep_backup, fault or (lambda _event: None)
        self.validate_external = validate_external or (lambda _record: None)
        self.manifest = self.journal / "manifest.json"
        self.staged, self.original = self.journal / "prepared", self.journal / "original"
        if (self.root == self.journal or self.root in self.journal.parents or self.journal in self.root.parents
                or self.root == self.marker or self.root in self.marker.parents or self.marker in self.root.parents):
            raise ValueError("transaction journal/marker must be outside the export tree")
        if self.journal == self.marker or self.journal in self.marker.parents:
            raise ValueError("completion marker must be outside the journal")
        for path in (self.root, self.journal, self.marker):
            if path.is_symlink():
                raise ValueError("symbolic transaction path: " + str(path))

    @staticmethod
    def checksum(record):
        payload = {key: value for key, value in record.items() if key != "_checksum"}
        encoded = json.dumps(payload, sort_keys=True, separators=(",", ":")).encode()
        return hashlib.sha256(encoded).hexdigest()

    def save(self, record):
        # Detect accidental edits/corruption of a readable JSON receipt. This is not authentication against an attacker
        # who controls the workspace and can recompute the checksum; the before/after hashes still gate publication.
        record["_checksum"] = self.checksum(record)
        atomic_bytes(self.manifest, json.dumps(record, sort_keys=True, separators=(",", ":")).encode() + b"\n")
        self.fault("manifest:" + record["state"])

    def validate_inputs(self, record):
        if record["context"] != self.context:
            raise ValueError("identity transaction context changed; original export/receipt retained")
        for filename, expected in record["inputs"].items():
            path = Path(filename)
            if not path.is_file() or digest(path) != expected:
                raise ValueError("identity input changed during recovery: " + filename)
        if self.inputs and set(map(str, self.inputs)) != set(record["inputs"]):
            raise ValueError("identity input roster changed during recovery")
        recorded = record.get("rosters", [])
        if self.rosters and self.rosters != [{"root": row["root"], "patterns": row["patterns"]} for row in recorded]:
            raise ValueError("identity SDK input roster specification changed during recovery")
        for row in recorded:
            if input_roster(row["root"], row["patterns"]) != row["snapshot"]:
                raise ValueError("identity SDK input roster changed during recovery: " + row["root"])
        # Domain checks run only after the manifest and its recorded inputs are verified. They can validate provider
        # membership rules (such as exporter scratch exclusions) without reconstructing maps from rewritten metadata.
        self.validate_external(record)

    def check_tree(self, path, expected):
        if snapshot(path) != expected:
            raise ValueError("transaction tree changed outside known before/after states: " + str(path))

    def finish(self, record):
        marker = ("Lustre identity transaction v1\nreceipt-sha256: " + digest(self.manifest) + "\n").encode()
        if self.marker.exists():
            if self.marker.read_bytes() != marker:
                raise ValueError("completion marker differs from transaction receipt")
        else:
            atomic_bytes(self.marker, marker)
        self.fault("marker:written")
        if not self.keep_backup and self.original.exists():
            cleanup = self.journal / "cleanup-started"
            receipt = digest(self.manifest).encode() + b"\n"
            if cleanup.is_symlink():
                raise ValueError("symbolic cleanup receipt")
            if cleanup.exists():
                if cleanup.read_bytes() != receipt:
                    raise ValueError("foreign cleanup receipt")
                remaining = snapshot(self.original)
                before = record["before"]
                if (not set(remaining["directories"]) <= set(before["directories"])
                        or any(before["files"].get(name) != row for name, row in remaining["files"].items())):
                    raise ValueError("original backup changed during interrupted cleanup")
            else:
                self.check_tree(self.original, record["before"])
                atomic_bytes(cleanup, receipt)
            self.fault("cleanup:started")
            shutil.rmtree(self.original)
            sync_directory(self.journal)
        self.fault("cleanup:complete")
        return record["result"]

    def run(self, prepare):
        """Build on a disposable clone, then publish or recover using recorded content states, never inferred GUID maps."""
        with exclusive(self.journal.with_name(self.journal.name + ".lock")):
            return self._run(prepare)

    def _run(self, prepare):
        if any(p.is_symlink() for p in (self.root, self.journal, self.manifest, self.staged, self.original, self.marker)):
            raise ValueError("symbolic transaction state")
        if self.marker.exists() and not self.marker.is_file():
            raise ValueError("completion marker is not a file")
        if self.marker.exists() and not self.manifest.exists():
            return {"legacy_completed": True}
        if self.manifest.exists():
            record = json.loads(self.manifest.read_text(encoding="utf-8"))
            if record.get("format") != FORMAT or record.get("root") != str(self.root):
                raise ValueError("foreign identity transaction receipt")
            if record.get("state") not in ("preparing", "prepared", "complete"):
                raise ValueError("unknown identity transaction state")
            if record.get("_checksum") != self.checksum(record):
                raise ValueError("foreign or corrupt identity transaction receipt checksum")
            if record["state"] == "complete":
                # merge can have moved the finished files already. Before the marker exists, however, the published tree
                # must still be exactly the prepared one; no subsequent setup stage has permission to consume it yet.
                if not self.marker.exists():
                    self.validate_inputs(record); self.check_tree(self.root, record["after"])
                return self.finish(record)
            if record["state"] not in ("preparing", "prepared"):
                raise ValueError("unknown identity transaction state")
            self.validate_inputs(record)
        else:
            # A process can die between creating this reserved directory and the first manifest rename. No source mutation
            # happens in that interval. Only the known manifest temporary file may be present; foreign content is refused.
            if self.journal.exists():
                unexpected = [p for p in self.journal.iterdir() if not p.name.startswith(".manifest.json.next-") or not p.is_file() or p.is_symlink()]
                if unexpected:
                    raise ValueError("unrecognised identity transaction directory")
            self.journal.mkdir(parents=True, exist_ok=True)
            if self.root.parent.stat().st_dev != self.journal.stat().st_dev:
                raise ValueError("identity publication requires export and journal on the same filesystem")
            record = {"format": FORMAT, "root": str(self.root), "context": self.context,
                      "inputs": {str(p): digest(p) for p in self.inputs},
                      "rosters": [dict(row, snapshot=input_roster(row["root"], row["patterns"])) for row in self.rosters],
                      "before": snapshot(self.root), "state": "preparing"}
            self.save(record)
        if record["state"] == "preparing":
            if self.marker.exists() or self.original.exists():
                raise ValueError("unexpected published state during preparation")
            self.check_tree(self.root, record["before"])
            if self.staged.exists():
                if self.staged.is_symlink():
                    raise ValueError("symbolic prepared tree")
                shutil.rmtree(self.staged)
            required = sum(row["size"] for row in record["before"]["files"].values())
            if shutil.disk_usage(self.journal).free < required + 256 * 1024 * 1024:
                raise ValueError("not enough disk for an independent normalise preparation tree")
            shutil.copytree(self.root, self.staged, copy_function=shutil.copy2)
            self.fault("clone:complete")
            record["result"] = prepare(self.staged)
            self.fault("build:complete")
            self.check_tree(self.root, record["before"])
            self.validate_inputs(record)
            record["after"] = snapshot(self.staged)
            sync_tree(self.staged)
            self.fault("tree:flushed")
            record["state"] = "prepared"
            self.save(record)
        # Recovery does not trust the phase label to tell which rename reached disk. Exact content states distinguish
        # before the first rename, between renames and after activation (including a crash before the next journal write).
        if self.original.exists():
            self.check_tree(self.original, record["before"])
            if self.root.exists():
                if self.staged.exists():
                    raise ValueError("both active and prepared trees exist after original was saved")
                self.check_tree(self.root, record["after"])
            else:
                self.check_tree(self.staged, record["after"])
        else:
            if self.marker.exists():
                raise ValueError("unexpected completion marker during publication")
            self.check_tree(self.root, record["before"])
            self.check_tree(self.staged, record["after"])
            # Flushing a large tree takes time; recheck the recorded SDK/base inputs right before the first rename.
            self.validate_inputs(record)
            os.replace(self.root, self.original)
            sync_directory(self.root.parent); sync_directory(self.journal)
            self.fault("root:saved")
        self.check_tree(self.original, record["before"])
        if not self.root.exists():
            os.replace(self.staged, self.root)
            sync_directory(self.root.parent); sync_directory(self.journal)
            self.fault("tree:activated")
        try:
            self.validate_inputs(record)
        except Exception:
            # An input changed after activation: put the original export back and keep the receipt "prepared". That is
            # the known pre-publication state (original active, prepared tree staged), so a crash during these renames
            # resumes through the recovery paths above, and the next run rechecks its inputs before publishing again.
            self.check_tree(self.root, record["after"])
            os.replace(self.root, self.staged)
            sync_directory(self.root.parent); sync_directory(self.journal)
            os.replace(self.original, self.root)
            sync_directory(self.root.parent); sync_directory(self.journal)
            raise
        self.check_tree(self.original, record["before"])
        self.check_tree(self.root, record["after"])
        record["state"] = "complete"
        self.save(record)
        return self.finish(record)
