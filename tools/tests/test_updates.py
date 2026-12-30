"""What a player keeps from one version of Lustre to the next (docs/UPDATES.md): the real code on made-up files, without the game.
Needs a .NET SDK; downloads nothing."""
import base64
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
import zlib

ROOT = Path(__file__).resolve().parents[2]
DOTNET = shutil.which("dotnet")

# A folder as the first release leaves it, with made-up content. Until that release is out LUSTRE_MAKE_FIRST_RELEASE=1 writes it anew with the code
# as it is; from then on the file is never changed, because it is what people have.
FIRST = Path(__file__).with_name("first_release.json")


def store(folder):
    out = subprocess.run(["git", "-C", str(ROOT), "tag", "-l", "release-*"], capture_output=True, text=True).stdout
    if out.strip():
        raise SystemExit("the first release is out: first_release.json stays as it is")
    files = {}
    for path in sorted(p for p in folder.rglob("*") if p.is_file()):
        data = path.read_bytes()
        name = path.relative_to(folder).as_posix()
        files[name] = {"text": data.decode()} if b"\0" not in data else {"packed": base64.b64encode(zlib.compress(data, 9)).decode()}
    FIRST.write_text(json.dumps(files, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")


def unpack(folder):
    for name, content in json.loads(FIRST.read_text(encoding="utf-8")).items():
        path = folder / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(content["text"].encode() if "text" in content else zlib.decompress(base64.b64decode(content["packed"])))


def build(test, temp, checks, names, libraries=()):
    """The C# file `checks` with our sources `names` (and the DLLs `libraries`) as a program in `temp`:
    returns run(*arguments), or skips the test without an SDK."""
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
    run = lambda *a: subprocess.run([DOTNET, *a], env=env, capture_output=True, text=True)
    sdks = re.findall(r"^(\S+) \[(.+)\]$", run("--list-sdks").stdout, re.MULTILINE)
    if not sdks:
        test.skipTest("No installed .NET SDK")
    version, folder = sdks[-1]
    major = version.split(".")[0]
    packs = sorted((Path(folder).parent / "packs/Microsoft.NETCore.App.Ref").glob(major + ".*/ref/net*"))
    runtimes = re.findall(r"^Microsoft.NETCore.App (" + major + r"\.\S+) \[", run("--list-runtimes").stdout, re.MULTILINE)
    if not packs or not runtimes:
        test.skipTest("No installed SDK reference pack or runtime")
    sources = [Path(__file__).parent / checks] + [ROOT / "Assets/Scripts/_Ours" / (n + ".cs") for n in names]
    program = Path(temp) / (Path(checks).stem + ".dll")
    libraries = [shutil.copy(ROOT / dll, temp) for dll in libraries]
    response = Path(temp) / "compile.rsp"
    response.write_text("\n".join(["-nologo", "-nostdlib+", "-target:exe", "-define:UNITY_STANDALONE_LINUX", '-out:"%s"' % program] +
                                  ['-r:"%s"' % p for p in [*libraries, *packs[-1].glob("*.dll")]] + ['"%s"' % p for p in sources]) + "\n")
    built = run(str(Path(folder) / version / "Roslyn/bincore/csc.dll"), "@" + str(response))
    test.assertEqual(built.returncode, 0, built.stdout[:2000])
    program.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "framework": {"name": "Microsoft.NETCore.App", "version": runtimes[-1]}}}))
    return lambda *a: run(str(program), *a)


@unittest.skipUnless(DOTNET and sys.platform.startswith("linux"), "Needs Linux and an already installed .NET SDK")
class UpdateTests(unittest.TestCase):
    def test_nothing_is_lost(self):
        names = ["Multiplayer/" + n for n in ("MpWire", "MpText", "MpTradeJournal", "MpIdentity", "MpKnownPlayers", "MpProfiles", "MpProtocol", "MpJoinCode", "MpSavedSessions")] + [
            "Player/PcPlatform/" + n for n in ("PcFileMode", "RiftRules", "RiftTable", "PcFolder", "PcSettingsIni", "PcMove")] + [
            "Player/Converter/" + n for n in ("DataPlaces", "PackFile", "PackFiles", "MountedCopy", "PackUpdate", "HeldFiles", "InPlace", "SetupLock")] + ["Species/ZukanFormEx", "PcPlatform/PcSaveVersions"]
        with tempfile.TemporaryDirectory() as temp:
            run = build(self, temp, "UpdateChecks.cs", names)
            first = Path(temp) / "first release"
            if os.environ.get("LUSTRE_MAKE_FIRST_RELEASE") == "1":
                self.assertEqual(run(str(Path(temp) / "work"), str(first), "make").stdout, "ok")
                store(first)
                shutil.rmtree(first)
            unpack(first)
            result = run(str(Path(temp) / "work"), str(first))
        self.assertEqual((result.returncode, result.stdout), (0, "ok"), result.stderr[:2500])


if __name__ == "__main__":
    unittest.main()
