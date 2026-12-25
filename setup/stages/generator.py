#!/usr/bin/env python3
"""Setup stage `generator`: the code generator the player runs at its first start (docs/PLAYER_PACKAGING.md 1a).

The player generates the game's code from the user's own ExeFS + RomFS with our Cpp2IL fork, in-process (PcGenerate in
Lustre.Player), and splices the validated part of it into its own game assembly (Lustre.Graft, also in Lustre.Player). The fork's
assemblies are not in this repository: this stage builds them from source at the commit setup/data/generator.json pins and copies
them into Assets/Plugins/Cpp2IL (ignored by git), where Lustre.Player compiles against them and every player build carries them.

  python -I setup/stages/generator.py [--source <local clone of the fork>] [--offline] [--check]

Source: --source or the setup config key `generator_source` (a local clone that has the pinned commit; nothing is downloaded),
else the fork is cloned from the repository URL in generator.json. Either way the build happens in <work>/generator/src, a
clone checked out at the pinned commit (the local clone is only read). Build: the .NET SDK that ships with the project's Unity
editor (Editor/Data/DotNetSdk), else `dotnet` on PATH. --offline: NuGet packages only from the local package cache (no network).
--check: report whether the installed assemblies are the pinned build, change nothing.

The game profiles (StreamingAssets/Lustre/generator) are committed, except each profile's validated splice list <id>/keys.txt: a
method list derived from the game, never in the repository. The setup config key `generator_keys` names a folder holding
<id>/keys.txt; this stage copies them in. Without them the player generates and checks the game's code but refuses to graft it.
"""
import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib"))
import paths  # noqa: E402

PLUGINS = os.path.join(paths.ASSETS, "Plugins", "Cpp2IL")
# how the assemblies are built, recorded beside the commit: a change builds them again. "pathmap": the build folder is
# mapped to /_/ in the PDB path and the source paths the compiler writes (CallerFilePath), so the shipped assemblies do not
# name the build machine.
BUILD_FLAGS = "pathmap1"
PROFILES = os.path.join(paths.ASSETS, "StreamingAssets", "Lustre", "generator")


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def git(*args, cwd=None, check=True, capture=False):
    r = subprocess.run(["git"] + list(args), cwd=cwd, stdin=subprocess.DEVNULL, text=True,
                       capture_output=capture)
    if check and r.returncode:
        sys.exit("git %s failed%s" % (" ".join(args), (": " + r.stderr.strip()) if capture and r.stderr else ""))
    return r.stdout.strip() if capture else r.returncode


def has_commit(repo, commit):
    return subprocess.run(["git", "-C", repo, "cat-file", "-e", commit + "^{commit}"], stdin=subprocess.DEVNULL,
                          capture_output=True).returncode == 0


def find_dotnet():
    """The .NET SDK that ships with the project's Unity editor (Unity 7 compiles scripts with it), else dotnet on PATH."""
    try:
        exe = paths.unity()
    except SystemExit:
        exe = None
    if exe:
        here = os.path.dirname(exe)
        for d in (os.path.join(here, "Data", "DotNetSdk"),                        # Linux / Windows editors
                  os.path.join(os.path.dirname(here), "Resources", "DotNetSdk")):  # macOS Unity.app/Contents/MacOS/Unity
            for name in ("dotnet", "dotnet.exe"):
                if os.path.isfile(os.path.join(d, name)):
                    return os.path.join(d, name)
    return shutil.which("dotnet")


def checkout(man, source, src):
    """<work>/generator/src at the pinned commit: a clone of the local source (only read) or of the repository URL."""
    commit = man["commit"]
    if not re.fullmatch(r"[0-9a-f]{40}", commit):              # (it is passed to git fetch as an argument)
        sys.exit("generator: the pin %r is not a full commit id" % commit)
    origin = source or man["repo"]
    if source and not has_commit(source, commit):
        sys.exit("generator: the local clone %s does not have the pinned commit %s (fetch branch %s there)" % (source, commit,
                                                                                                             man["branch"]))
    if not os.path.isdir(os.path.join(src, ".git")):
        if os.path.exists(src):
            shutil.rmtree(src)
        print("generator: cloning %s" % origin, flush=True)
        git("clone", "--quiet", "--no-checkout", origin, src)
        git("-C", src, "remote", "set-url", "origin", man["repo"])   # (SourceLink records the public URL, not a local path)
    if not has_commit(src, commit):
        # the branch first; a local source's branch can be older than the pin while the commit sits on another of its refs
        # (a remote-tracking branch, which a clone of it does not copy), so then the commit itself, by its full id
        print("generator: fetching %s from %s" % (man["branch"], origin), flush=True)
        git("-C", src, "fetch", "--quiet", origin, man["branch"], check=False)
    if not has_commit(src, commit):
        print("generator: fetching %s from %s" % (commit, origin), flush=True)
        git("-C", src, "fetch", "--quiet", origin, commit, check=False)
    if not has_commit(src, commit):
        sys.exit("generator: neither branch %s of %s nor a fetch of the commit itself gave %s (fetch it into %s, or set "
                 "generator_source to a clone that has it)" % (man["branch"], origin, commit, source or src))
    git("-C", src, "checkout", "--quiet", "--force", "--detach", commit)
    if git("-C", src, "rev-parse", "HEAD", capture=True) != commit:
        sys.exit("generator: the checkout is not at %s" % commit)
    dirty = git("-C", src, "status", "--porcelain", "--untracked-files=no", capture=True)
    if dirty:
        sys.exit("generator: %s has changed files after the checkout:\n%s" % (src, dirty))


def msbuild_escape(value):
    """A value for `-p:Name=value`: MSBuild splits properties at ; and , and expands % $ @ ' - escape them."""
    return "".join("%%%02X" % ord(c) if c in "%;,$@'" else c for c in value)


def build(man, src, offline):
    dotnet = find_dotnet()
    if not dotnet:
        sys.exit("generator: no .NET SDK found (neither in the Unity editor's Data/DotNetSdk nor `dotnet` on PATH)")
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1",
               DOTNET_ROOT=os.path.dirname(dotnet))
    proj = os.path.join(src, man["project"])
    restore = [dotnet, "restore", proj]
    if offline:
        cache = os.environ.get("NUGET_PACKAGES") or os.path.join(os.path.expanduser("~"), ".nuget", "packages")
        restore += ["--source", cache]
    print("generator: %s" % " ".join(restore), flush=True)
    if subprocess.run(restore, env=env, stdin=subprocess.DEVNULL).returncode:
        sys.exit("generator: restoring the fork's NuGet packages failed" + (" (--offline: are they all in the local cache?)"
                                                                           if offline else ""))
    # CopyLocalLockFileAssemblies: the package assemblies (AsmResolver, Disarm, Iced, ...) land beside Cpp2IL.Core.dll
    cmd = [dotnet, "build", proj, "--no-restore", "-c", "Release", "-f", man["framework"], "-nologo", "-v:q",
           "-p:CopyLocalLockFileAssemblies=true", "-p:GeneratePackageOnBuild=false",
           "-p:Deterministic=true", "-p:PathMap=%s=/_/" % msbuild_escape(os.path.join(os.path.abspath(src), ""))]
    print("generator: %s" % " ".join(cmd), flush=True)
    if subprocess.run(cmd, env=env, stdin=subprocess.DEVNULL).returncode:
        sys.exit("generator: building the fork failed")
    out = os.path.join(os.path.dirname(proj), "bin", "Release", man["framework"])
    missing = [a for a in man["assemblies"] if not os.path.isfile(os.path.join(out, a))]
    if missing:
        sys.exit("generator: the build has no %s (in %s)" % (", ".join(missing), out))
    return out


def install(man, out):
    os.makedirs(PLUGINS, exist_ok=True)
    want = set(man["assemblies"])
    for name in os.listdir(PLUGINS):                       # assemblies an earlier pin had and this one does not
        base = name[:-5] if name.endswith(".meta") else name
        if base.endswith(".dll") and base not in want:
            os.remove(os.path.join(PLUGINS, name))
            print("generator: removed %s" % name, flush=True)
    changed = 0
    for a in man["assemblies"]:
        s, d = os.path.join(out, a), os.path.join(PLUGINS, a)
        if os.path.isfile(d) and sha256(d) == sha256(s):
            continue
        shutil.copyfile(s, d + ".part")
        os.replace(d + ".part", d)
        changed += 1
    print("generator: %d assemblies in %s (%d changed)" % (len(man["assemblies"]), PLUGINS, changed), flush=True)


def installed_ok(man, record):
    try:
        with open(record, encoding="utf-8") as f:
            rec = json.load(f)
    except (OSError, ValueError):
        return False
    if rec.get("commit") != man["commit"] or rec.get("build_flags") != BUILD_FLAGS:
        return False
    want = set(man["assemblies"])
    for name in (os.listdir(PLUGINS) if os.path.isdir(PLUGINS) else []):    # an obsolete assembly, as install() removes them
        base = name[:-5] if name.endswith(".meta") else name
        if base.endswith(".dll") and base not in want:
            return False
    for a in man["assemblies"]:
        p = os.path.join(PLUGINS, a)
        if not os.path.isfile(p) or sha256(p) != rec.get("assemblies", {}).get(a):
            return False
    return True


def profile_ids():
    ids = []
    roster = os.path.join(PROFILES, "profiles.tsv")
    try:
        with open(roster, encoding="utf-8") as f:
            for line in f:
                if line.strip() and not line.startswith("#"):
                    ids.append(line.split("\t", 1)[0])
    except OSError as e:    # the roster is committed: without it no profile would get its splice list, silently
        sys.exit("generator: cannot read the profile list %s: %s" % (roster, e))
    return ids


def keys(check):
    """Each profile's validated splice list (<id>/keys.txt) from the folder the setup config's `generator_keys` names."""
    src = paths.CFG.get("generator_keys")
    missing = []
    for pid in profile_ids():
        dst = os.path.join(PROFILES, pid, "keys.txt")
        s = os.path.join(src, pid, "keys.txt") if src else None
        if s and os.path.isfile(s):
            if not check and (not os.path.isfile(dst) or sha256(dst) != sha256(s)):
                shutil.copyfile(s, dst)
                print("generator: %s/keys.txt from %s" % (pid, src), flush=True)
        if not os.path.isfile(dst) and not (check and s and os.path.isfile(s)):
            missing.append(pid)
    if missing:
        print("WARNING generator: no splice list for %s (setup config `generator_keys`: a folder with <id>/keys.txt) - "
              "the player then generates and checks the game's code but does not graft it" % ", ".join(missing), flush=True)


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--source", help="a local clone of the fork that has the pinned commit")
    ap.add_argument("--offline", action="store_true", help="NuGet packages only from the local cache")
    ap.add_argument("--check", action="store_true")
    a = ap.parse_args()
    with open(os.path.join(paths.SETUP_DATA, "generator.json"), encoding="utf-8") as f:
        man = json.load(f)
    record = paths.work("generator", "installed.json")
    ok = installed_ok(man, record)
    print("generator: %s @ %s (%s): %s" % (man["repo"], man["commit"][:10], man.get("build", ""),
                                           "installed" if ok else "not installed"), flush=True)
    if a.check:
        keys(True)
        return 0 if ok else 1
    if not ok:
        source = a.source or paths.CFG.get("generator_source")
        src = paths.work("generator", "src")
        checkout(man, os.path.abspath(source) if source else None, src)
        out = build(man, src, a.offline or bool(paths.CFG.get("generator_offline")))
        install(man, out)
        with open(record, "w", encoding="utf-8") as f:
            json.dump({"commit": man["commit"], "build_flags": BUILD_FLAGS, "assemblies": {x: sha256(os.path.join(PLUGINS, x)) for x in man["assemblies"]}},
                      f, indent=1)
    keys(False)
    return 0


if __name__ == "__main__":
    sys.exit(main())
