#!/usr/bin/env python3
"""Maintainers' tool: the code generator's game profiles for the player (Assets/StreamingAssets/Lustre/generator, read by PcGenerate).

Made from validated runs of the Cpp2IL correctness harness (the maintainers' own test project, not public: its cycle
validates one generator build with the full graft through the playtest suites). Not part of a player and not run by setup.

  generator_profiles.py outputs <id> <generator output dir>
      <id>/outputs.sha256: every DLL a generator run of that game wrote (the player checks its own run against them)
  generator_profiles.py keys --run <harness run dir> --harness-player <Assembly-CSharp.dll> --player <Assembly-CSharp.dll>
                             --out <keys.txt> [--sp <out keys.txt> --bd-gen <dir> --sp-gen <dir>] [--graft <graft.dll>] [--dotnet <dotnet>]
      the validated splice list for THIS player: the run's keys.txt (spliced and suite-tested against the harness player) minus
      every method whose body in this player's game assembly differs from the harness player's (our port changed it since, or
      it moved out of the game assembly, e.g. Wwise's code into AkWwise, or it is new purchased source, e.g. DOTween Pro's) -
      compared with the harness's `graft bodyhash` (opcodes, operands by name, branch targets by index, locals, handlers).
      --sp: Shining Pearl's list = those keys minus methods whose GENERATED bodies differ between the two games (--bd-gen /
      --sp-gen: generator outputs of Brilliant Diamond and Shining Pearl from the same generator build).
The splice lists are method lists derived from the game: never commit them (setup config generator_keys names their folder).
"""
import argparse
import hashlib
import os
import subprocess
import sys
import tempfile


def sha256(p):
    h = hashlib.sha256()
    with open(p, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def outputs(a):
    dlls = sorted(f for f in os.listdir(a.gen) if f.endswith(".dll") and not f.endswith(".merged.dll"))
    os.makedirs(os.path.join(a.dir, a.id), exist_ok=True)
    with open(os.path.join(a.dir, a.id, "outputs.sha256"), "w", newline="\n") as o:
        for f in dlls:
            o.write("%s  %s\n" % (sha256(os.path.join(a.gen, f)), f))
    print("%s: %d outputs" % (a.id, len(dlls)))


def bodyhash(a, dll, tmp):
    out = os.path.join(tmp, hashlib.sha1(dll.encode()).hexdigest()[:12] + ".tsv")
    subprocess.run([a.dotnet, a.graft, "bodyhash", dll, out], check=True, stdout=subprocess.DEVNULL)
    h = {}
    for line in open(out, encoding="utf-8"):
        k, _, v = line.rstrip("\n").partition("\t")
        h.setdefault(k, set()).add(v)
    return h


def merged(a, gen, tmp):
    """The generated Assembly-CSharp with AssetAssistant merged in (what the player grafts from)."""
    m = os.path.join(gen, "Assembly-CSharp.merged.dll")
    if os.path.isfile(m):
        return m
    m = os.path.join(tmp, os.path.basename(os.path.dirname(gen.rstrip("/"))) + ".merged.dll")
    subprocess.run([a.dotnet, a.graft, "merge", os.path.join(gen, "Assembly-CSharp.dll"), m, os.path.join(gen, "AssetAssistant.dll")],
                   check=True, stdout=subprocess.DEVNULL)
    return m


def keys(a):
    run_keys = [k for k in open(os.path.join(a.run, "keys.txt"), encoding="utf-8").read().split("\n") if k]
    player_key = {}
    for line in open(os.path.join(a.run, "plan.tsv"), encoding="utf-8"):
        f = line.rstrip("\n").split("\t")
        if len(f) >= 5 and f[1] == "ok":
            player_key.setdefault(f[0], f[4])
    with tempfile.TemporaryDirectory(dir=a.tmp) as tmp:
        old, new = bodyhash(a, a.harness_player, tmp), bodyhash(a, a.player, tmp)
        kept, changed, gone = [], 0, 0
        for k in run_keys:
            pk = player_key.get(k)
            if pk is None or pk not in old or pk not in new:
                gone += 1
            elif old[pk] != new[pk] or len(new[pk]) != 1:
                changed += 1
            else:
                kept.append(k)
        with open(a.out, "w", newline="\n") as o:
            o.write("".join(k + "\n" for k in kept))
        print("keys for this player: %d of %d (%d bodies differ from the harness player's, %d not in this player)"
              % (len(kept), len(run_keys), changed, gone))
        if a.sp:
            bd, sp = bodyhash(a, merged(a, a.bd_gen, tmp), tmp), bodyhash(a, merged(a, a.sp_gen, tmp), tmp)
            same = [k for k in kept if k in bd and k in sp and bd[k] == sp[k]]
            with open(a.sp, "w", newline="\n") as o:
                o.write("".join(k + "\n" for k in same))
            print("Shining Pearl: %d of %d (%d generated bodies differ between the games)" % (len(same), len(kept), len(kept) - len(same)))


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    o = sub.add_parser("outputs")
    o.add_argument("id")
    o.add_argument("gen")
    o.add_argument("--dir", default=os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))),
                                                 "Assets", "StreamingAssets", "Lustre", "generator"))
    k = sub.add_parser("keys")
    for x in ("--run", "--harness-player", "--player", "--out"):
        k.add_argument(x, required=True)
    k.add_argument("--sp")
    k.add_argument("--bd-gen")
    k.add_argument("--sp-gen")
    k.add_argument("--graft", default="graft.dll")
    k.add_argument("--dotnet", default="dotnet")
    k.add_argument("--tmp", help="folder for the intermediate files (default: beside --out; keep big files out of a RAM /tmp)")
    a = ap.parse_args()
    if a.cmd == "outputs":
        outputs(a)
    else:
        if a.sp and not (a.bd_gen and a.sp_gen):
            sys.exit("--sp needs --bd-gen and --sp-gen")
        a.tmp = a.tmp or os.path.dirname(os.path.abspath(a.out))
        keys(a)


if __name__ == "__main__":
    main()
