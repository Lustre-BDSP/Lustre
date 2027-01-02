"""The Android app from the Gradle project Unity exported (setup/stages/product.py, docs/PORTING_ANDROID.md):

  finish(project, ...)   what Unity does not know about: native/android_app (the log, "Share log", the file chooser), the permissions
  build(project, ...)    the APK, with Unity's own Gradle, NDK and SDK; offline, aligned and signed
  check(apk, ...)        what is wrong with an APK, or []: libraries, 16 KB pages, permissions, the game's files, this machine's names
"""
import getpass
import hashlib
import os
import re
import shutil
import socket
import struct
import subprocess
import sys
import zipfile
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import kraken  # noqa: E402
from tween_inputs import legacy_tween_input  # noqa: E402
OWN = os.path.join(HERE, "..", "..", "native", "android_app")
ANDROID = "http://schemas.android.com/apk/res/android"
TOOLS = "http://schemas.android.com/tools"
T = "{%s}" % TOOLS
A = "{%s}" % ANDROID
ABI = "arm64-v8a"
API = 29                                         # (LustreProductAndroid's minSdkVersion)
# INTERNET: multiplayer. The Wi-Fi ones: sessions on the same network announce themselves by broadcast, which Android drops for an app without the lock
# (MpAndroidLan). Nothing else: the game file comes through Android's file chooser, the log leaves through its share menu.
# (ACCESS_NETWORK_STATE: Unity asks for it itself, its network package looks which kind of network there is. Android asks nobody about any of the four.)
PERMISSIONS = {"android.permission.INTERNET", "android.permission.ACCESS_NETWORK_STATE", "android.permission.ACCESS_WIFI_STATE", "android.permission.CHANGE_WIFI_MULTICAST_STATE"}
LIBRARIES = {"libunity.so", "libil2cpp.so", "libAkSoundEngine.so", "libAkFlanger.so", "liblustre_phone.so",
             "liblustre_shader_compiler.so", "liblustre_kraken.so", "lib_burst_generated.so"}
METADATA = re.compile(r"libil2cpp-(global-metadata|[\w.]+-resources)\.dat\.so$")          # (IL2CPP's data: Unity names it like a library, no code in it)


def player_folder(unity):
    return os.path.join(os.path.dirname(unity), "Data", "PlaybackEngines", "AndroidPlayer")


def native_tool(folder, name):
    return os.path.join(folder, name + (".exe" if os.name == "nt" else ""))


def ndk_clang(unity):
    host = "windows-x86_64" if os.name == "nt" else "linux-x86_64"
    toolchain = os.path.join(player_folder(unity), "NDK", "toolchains", "llvm", "prebuilt", host, "bin")
    target = "aarch64-linux-android%d" % API
    if os.name == "nt":
        return [native_tool(toolchain, "clang"), "--target=" + target]
    return [native_tool(toolchain, target + "-clang")]


def apk_signer(tools, java):
    if os.name == "nt":
        return [native_tool(os.path.join(java, "bin"), "java"), "-jar", os.path.join(tools, "lib", "apksigner.jar")]
    return [os.path.join(tools, "apksigner")]


def newest(folder):
    return os.path.join(folder, sorted(os.listdir(folder), key=lambda n: [int(x) for x in re.findall(r"\d+", n)])[-1])


def run(cmd, **more):
    r = subprocess.run(cmd, capture_output=True, text=True, errors="replace", **more)
    if r.returncode:
        sys.exit("android_app: %s failed (%d)\n%s" % (os.path.basename(cmd[0]), r.returncode, "\n".join((r.stdout + r.stderr).splitlines()[-60:])))
    return r.stdout


def manifest(path, change):
    ET.register_namespace("android", ANDROID)
    ET.register_namespace("tools", TOOLS)
    tree = ET.parse(path)
    change(tree.getroot())
    tree.write(path, encoding="utf-8", xml_declaration=True)


def finish(project, unity, app_id, debuggable=False):
    library, launcher = (os.path.join(project, n, "src", "main") for n in ("unityLibrary", "launcher"))
    shutil.copytree(os.path.join(OWN, "java"), os.path.join(library, "java"), dirs_exist_ok=True)
    for d, _, fs in os.walk(os.path.join(OWN, "res")):
        for f in fs:
            to = os.path.join(launcher, "res", os.path.relpath(d, os.path.join(OWN, "res")), f)
            os.makedirs(os.path.dirname(to), exist_ok=True)
            with open(os.path.join(d, f), encoding="utf-8") as i, open(to, "w", encoding="utf-8", newline="\n") as o:
                o.write(i.read().replace("APPLICATION_ID", app_id))
    icon_tool = os.path.join(HERE, "..", "..", "tools", "icon", "make_icon.py")
    run([sys.executable, "-B", icon_tool, "--android-res", os.path.join(launcher, "res")])
    libs = os.path.join(library, "jniLibs", ABI)
    os.makedirs(libs, exist_ok=True)
    run([*ndk_clang(unity), "-std=c11", "-O2", "-Wall", "-Wextra", "-Werror", "-fPIC", "-shared", "-funwind-tables", "-fvisibility=hidden",
         "-Wl,-z,max-page-size=16384", "-Wl,--build-id=none", "-o", os.path.join(libs, "liblustre_phone.so"), "lustre_phone.c"], cwd=OWN)

    def of_library(root):
        starts = [a for a in root.iter("activity") if any(c.get(A + "name") == "android.intent.category.LAUNCHER" for c in a.iter("category"))]
        if len(starts) != 1:
            sys.exit("android_app: %d activities start the app" % len(starts))
        starts[0].set(A + "name", "org.lustre.app.LustreActivity")
        if not any(m.get(A + "name") == "android.app.shortcuts" for m in starts[0].iter("meta-data")):
            ET.SubElement(starts[0], "meta-data", {A + "name": "android.app.shortcuts", A + "resource": "@xml/lustre_shortcuts"})
        application = root.find("application")
        have = {a.get(A + "name") for a in application.iter("activity")}
        turns = "orientation|screenSize|smallestScreenSize|screenLayout|keyboard|keyboardHidden|uiMode|density"
        if "org.lustre.app.LustrePicker" not in have:
            ET.SubElement(application, "activity", {A + "name": "org.lustre.app.LustrePicker", A + "exported": "false", A + "theme": "@android:style/Theme.Translucent.NoTitleBar",
                                                    A + "configChanges": turns})
            ET.SubElement(application, "activity", {A + "name": "org.lustre.app.LustreFolder", A + "exported": "false", A + "theme": "@android:style/Theme.Translucent.NoTitleBar",
                                                    A + "configChanges": turns})
            ET.SubElement(application, "activity", {A + "name": "org.lustre.app.LustreCopy", A + "exported": "false", A + "theme": "@android:style/Theme.Translucent.NoTitleBar",
                                                    A + "configChanges": turns})
            ET.SubElement(application, "activity", {A + "name": "org.lustre.app.LustreAgain", A + "exported": "false", A + "process": ":again", A + "excludeFromRecents": "true",
                                                    A + "taskAffinity": "", A + "theme": "@android:style/Theme.Translucent.NoTitleBar"})
            # (exported: the launcher opens it from the icon's menu; all it does is to put the log into Downloads and offer to send it)
            ET.SubElement(application, "activity", {A + "name": "org.lustre.app.LustreShare", A + "exported": "true", A + "process": ":share", A + "excludeFromRecents": "true",
                                                    A + "taskAffinity": "", A + "theme": "@android:style/Theme.Translucent.NoTitleBar", A + "configChanges": turns})
    manifest(os.path.join(library, "AndroidManifest.xml"), of_library)

    def of_launcher(root):
        application = root.find("application")
        application.set(A + "name", "org.lustre.app.LustreApp")
        application.set(A + "icon", "@mipmap/lustre_launcher")
        application.set(A + "roundIcon", "@mipmap/lustre_launcher_round")
        application.set(A + "allowBackup", "false")            # (the game file is far over Android's limit, and a save should not leave the phone unasked)
        application.set(A + "hasFragileUserData", "true")      # (removing the app asks whether its data, the saves among them, shall stay)
        application.set(T + "replace", "android:allowBackup")
        if debuggable:
            application.set(A + "debuggable", "true")
            application.set(T + "ignore", "HardcodedDebugMode")
        else:                                                  # (a project that was a test build before)
            application.attrib.pop(A + "debuggable", None)
            application.attrib.pop(T + "ignore", None)
        for name in sorted(PERMISSIONS - {p.get(A + "name") for p in root.iter("uses-permission")}):
            root.insert(0, ET.Element("uses-permission", {A + "name": name}))
    manifest(os.path.join(launcher, "AndroidManifest.xml"), of_launcher)

    # Unity's template signs with ~/.android/debug.keystore, a key of whoever builds; build() signs with the key it is given
    gradle = os.path.join(launcher, "..", "..", "build.gradle")
    with open(gradle, encoding="utf-8") as f:
        text = f.read()
    with open(gradle, "w", encoding="utf-8", newline="\n") as f:
        f.write(re.sub(r"(?m)^\s*signingConfig signingConfigs\.debug\n", "", text))

    # IL2CPP's sources name their own file in messages: without this machine's folders in front (they lie where the build's compiler is)
    gradle = os.path.join(project, "unityLibrary", "build.gradle")
    with open(gradle, encoding="utf-8") as f:
        text = f.read()
    changed = remap_il2cpp_paths(text)
    if changed != text:
        with open(gradle, "w", encoding="utf-8", newline="\n") as f:
            f.write(changed)

    properties = os.path.join(project, "gradle.properties")
    with open(properties, encoding="utf-8") as f:
        text = f.read()
    for line in ("android.builtInKotlin=false", "android.newDsl=false"):       # (else Gradle's Android plugin wants Kotlin's library, from the network)
        if line.split("=")[0] + "=" not in text:
            text = text.rstrip("\n") + "\n" + line + "\n"
    with open(properties, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("android_app: %s finished%s" % (project, " (debuggable: a test build)" if debuggable else ""), flush=True)


def remap_il2cpp_paths(text):
    flags = "-fno-strict-aliasing"
    compiler = re.search(r'def command = "((?:\$\{workingDir\}/)?[^"$]+?)/(?:il2cpp/bin/Release/|build/deploy)', text)
    if compiler is None or text.count(flags) != 1:
        sys.exit("android_app: this Unity writes unityLibrary/build.gradle differently")
    if "-DIL2CPP_ENABLE_PLATFORM_THREAD_STACKSIZE=1" not in text:      # (ProjectSettings: else IL2CPP ignores the stack a thread asks for on Android, and the code generator's big methods end the app)
        sys.exit("android_app: the threads' stack sizes are off (ProjectSettings, additionalIl2CppArgs)")
    prefix = compiler.group(1)
    maps = [f"-ffile-prefix-map={prefix}=il2cpp", "-ffile-prefix-map=${workingDir}=app"]
    plain = " ".join(maps)
    if os.name == "nt" or prefix.startswith("${workingDir}/") or any(c.isspace() for c in prefix):
        # The absolute runtime path and the Gradle working directory can both contain spaces.
        maps = [r'\"' + argument + r'\"' for argument in maps]
    mapped = " ".join(maps)
    changed = text.replace(flags + " " + plain, flags + " " + mapped) if "-ffile-prefix-map" in text else (
        text.replace(flags, flags + " " + mapped))
    return changed


def test_key(path, java):
    """A key of our own for test builds. A release needs one that is kept safe: every update must have the same one."""
    if not os.path.isfile(path):
        os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
        run([native_tool(os.path.join(java, "bin"), "keytool"), "-genkeypair", "-keystore", path, "-storepass", "lustre-test", "-alias", "lustre-test", "-keyalg", "RSA", "-keysize", "3072",
             "-validity", "10000", "-dname", "CN=Lustre test build"])
        if os.name != "nt":
            os.chmod(path, 0o600)
    return path


def signing(key, password_file, java):
    """What apksigner is told: the test key, or a release key whose password stays in its file (never printed, never in the list of running programs)."""
    if password_file is None:
        return ["--ks", test_key(key, java), "--ks-pass", "pass:lustre-test"]
    for path in (key, password_file):
        if not os.path.isfile(path):
            sys.exit("android_app: not there: %s (a release key is never made here)" % path)
    return ["--ks", key, "--ks-pass", "file:" + password_file]


def assemble(project, unity, *, gradle_home=None, hydrate=False):
    base = player_folder(unity)
    java = os.path.join(base, "OpenJDK")
    gradle_lib = os.path.join(base, "Tools", "gradle", "lib")
    launcher = next(os.path.join(gradle_lib, n) for n in os.listdir(gradle_lib) if n.startswith("gradle-launcher-"))
    env = dict(os.environ, JAVA_HOME=java, ANDROID_HOME=os.path.join(base, "SDK"), ANDROID_SDK_ROOT=os.path.join(base, "SDK"),
               ANDROID_USER_HOME=os.path.join(project, "build", "android_home"))
    if gradle_home is not None:
        env["GRADLE_USER_HOME"] = os.path.abspath(gradle_home)
    elif os.name == "nt":
        env.setdefault("GRADLE_USER_HOME", os.path.join(project, "build", "gradle_home"))
    os.makedirs(env["ANDROID_USER_HOME"], exist_ok=True)
    cmd = [native_tool(os.path.join(java, "bin"), "java"), "-cp", launcher, "org.gradle.launcher.GradleMain",
           "--no-daemon", "--console=plain"]
    if hydrate:
        cmd.extend(["--write-verification-metadata", "sha256"])
    else:
        cmd.extend(["--offline", "--dependency-verification", "strict"])
        if os.name != "nt" and shutil.which("bwrap"):
            cmd = ["bwrap", "--dev-bind", "/", "/", "--unshare-net"] + cmd
    cmd.append(":launcher:assembleRelease")
    # (built before, for another key say: from the start, since Unity's script moves files away that a second run would look for)
    for part in ("launcher", "unityLibrary"):
        shutil.rmtree(os.path.join(project, part, "build"), ignore_errors=True)
    linked = os.path.join(project, "unityLibrary", "src", "main", "jniLibs", ABI, "libil2cpp.so")
    if os.path.exists(linked):
        os.remove(linked)
    log = os.path.join(project, "gradle_hydrate.log" if hydrate else "gradle_build.log")
    with open(log, "w") as f:
        rc = subprocess.run(cmd, cwd=project, env=env, stdin=subprocess.DEVNULL, stdout=f, stderr=subprocess.STDOUT).returncode
    if rc:
        with open(log, errors="replace") as f:
            sys.exit("android_app: Gradle failed (%d), %s\n%s" % (rc, log, "".join(f.readlines()[-60:])))
    made = [os.path.join(d, f) for d, _, fs in os.walk(os.path.join(project, "launcher", "build", "outputs", "apk", "release")) for f in fs if f.endswith(".apk")]
    if len(made) != 1:
        sys.exit("android_app: %d APKs in the project" % len(made))
    return made[0]


def build(project, unity, out, key, password_file=None, *, gradle_home=None):
    out = os.fspath(out)
    base = player_folder(unity)
    java = os.path.join(base, "OpenJDK")
    tools = newest(os.path.join(base, "SDK", "build-tools"))
    made = assemble(project, unity, gradle_home=gradle_home)
    signer = apk_signer(tools, java)
    env = dict(os.environ, JAVA_HOME=java)
    aligned = out + ".aligned"
    run([native_tool(tools, "zipalign"), "-f", "-P", "16", "4", made, aligned])
    run([*signer, "sign", *signing(key, password_file, java), "--out", out, aligned], env=env)
    os.remove(aligned)
    if os.path.exists(out + ".idsig"):
        os.remove(out + ".idsig")
    certs = run([*signer, "verify", "--print-certs", out], env=env)
    digest = re.search(r"certificate SHA-256 digest: ([0-9a-f]+)", certs)
    print("android_app: %s, %.1f MB, signed with the %s key, certificate SHA-256 %s" % (out, os.path.getsize(out) / 1e6, "TEST" if password_file is None else "release",
          digest.group(1) if digest else "?"), flush=True)


def segments(blob):
    """The alignment of an ELF file's loaded parts."""
    at, size, n = struct.unpack_from("<Q", blob, 32)[0], *struct.unpack_from("<HH", blob, 54)
    return [struct.unpack_from("<Q", blob, at + i * size + 48)[0] for i in range(n) if struct.unpack_from("<I", blob, at + i * size)[0] == 1]


# What the phone converts the game with (product.py, phone_converter): our edit layer, and the assemblies without their code. Never one of the game's.
CONVERTER = re.compile(r"assets/Lustre/(editlayer/(patch/Assembly-CSharp|DOTween\.Modules|DOTweenPro\.Scripts)|references/(?!(Assembly-CSharp|AssetAssistant|nn|DebugLog)\.dll$)[\w.-]+)\.dll$")


# An app for tests in an Android emulator that translates ARM code has a changed garbage collector with this mark in it (docs/PORTING_ANDROID.md). No app with it
# passes the check, a test build neither.
TEST_COLLECTOR = b"LUSTRE TEST COLLECTOR, EMULATOR ONLY"


MANIFEST = "assets/Lustre/editlayer/manifest.tsv"


def free_tweens(z):
    """The app's converter was built with the free DOTween (EditLayer.cs)."""
    return MANIFEST in z.namelist() and "dotween\tfree" in z.read(MANIFEST).decode("utf-8", "replace").splitlines()


def foreign(name, free=False):
    """A file of this name does not belong into the app: a game's, or a program of another system; with the free DOTween (free) also Pro's."""
    if free and legacy_tween_input(name.rsplit("/", 1)[-1]):
        return True
    if CONVERTER.match(name) or "/Managed/Metadata/global-metadata.dat" in name:
        return False
    return bool(re.search(r"\.(dll|dylib|exe|lustre|bnk|wem|bundle|nso|nca)$|global-metadata\.dat$|/AssetAssistant/", name))


def machine_names():
    """What names this machine or its user in a file: the home folder and this checkout anywhere; the login and the computer's name only where they stand for one (a folder, user@computer,
    a "Built-By: user"). By themselves they can be ordinary words: `root`, `user` and `test` are in the shader compiler."""
    home, login, computer = os.path.expanduser("~"), getpass.getuser(), socket.gethostname()
    names = {os.path.realpath(os.path.join(HERE, "..", ".."))} | ({home} if len(home) > 3 and home != "/root" else set())
    for n in (login, computer):
        if len(n) > 3 and n != "localhost":
            names |= {"/%s/" % n, "\\%s\\" % n, "-by: %s" % n}
    return {n.encode() for n in names | {"%s@%s" % (login, computer)}}


def leak(blob, names):
    """Where the file names this machine or its user, or None. Every place counts, not only the first: a licence that names its author and a public GitHub address are
    no leak, and must not hide one that follows."""
    low = blob.lower()
    for n in names:
        for form in (n.lower(), n.decode("utf-8", "replace").lower().encode("utf-16le")):
            at = low.find(form)
            while at >= 0:
                before = low[max(0, at - 24):at]
                if b"(c) " not in before and not before.endswith(b"github.com"):
                    return at
                at = low.find(form, at + 1)
    return None


def check(apk, unity, debuggable=False):
    tools, bad = newest(os.path.join(player_folder(unity), "SDK", "build-tools")), []
    names = machine_names()
    tree = run([native_tool(tools, "aapt2"), "dump", "xmltree", "--file", "AndroidManifest.xml", apk])
    extracted = bool(re.search(r"extractNativeLibs\([^)]*\)=true", tree))      # (Android copies the libraries out when it installs: where they lie in the APK does not matter)
    with zipfile.ZipFile(apk) as z:
        libs, free = [i for i in z.infolist() if i.filename.startswith("lib/")], free_tweens(z)
        bad += ["library not expected: " + i.filename for i in libs
                if i.filename.split("/")[1] != ABI or i.filename.split("/")[-1] not in LIBRARIES and not METADATA.match(i.filename.split("/")[-1])]
        have = {i.filename.split("/")[-1] for i in libs}
        bad += ["library missing: " + n for n in sorted((LIBRARIES | {"libil2cpp-global-metadata.dat.so"}) - {"lib_burst_generated.so"} - have)]
        for i in z.infolist():
            blob = z.read(i)
            if TEST_COLLECTOR in blob:
                bad.append(i.filename + " has the garbage collector made for tests in an emulator: this app is never given to anyone")
            if i in libs and METADATA.match(i.filename.split("/")[-1]):
                if blob[:4] == b"\x7fELF" or not extracted:
                    bad.append(i.filename + " is not IL2CPP's data, or the libraries are not copied out (it has to be a file)")
            elif i in libs:
                if i.filename.endswith("/liblustre_kraken.so") and hashlib.sha256(blob).hexdigest() not in kraken.wanted("android"):
                    bad.append(i.filename + " is not the build setup/data/kraken.json names")
                if min(segments(blob)) < 16384:
                    bad.append(i.filename + " is built for pages of 4 KB")
                with open(apk, "rb") as f:
                    f.seek(i.header_offset + 26)
                    start = i.header_offset + 30 + sum(struct.unpack("<HH", f.read(4)))
                if not extracted and (i.compress_type != zipfile.ZIP_STORED or start % 16384):
                    bad.append(i.filename + " cannot be used where it lies (compressed, or not at a page of 16 KB)")
            if foreign(i.filename, free):
                bad.append("a file that does not belong into the app: " + i.filename)
            if blob[:4] != b"\x7fELF" and b"Lustre.Player" in blob and b"AssetAssistant.dll" in blob and i.filename.endswith((".tsv", ".txt")):
                bad.append("a list with game names: " + i.filename)
            at = leak(blob, names)
            if at is not None:
                bad.append("%s names this machine or its user: %r" % (i.filename, blob[max(0, at - 30):at + 50]))
    text = run([native_tool(tools, "aapt2"), "dump", "badging", apk])
    asked = set(re.findall(r"uses-permission: name='([^']+)'", text))
    bad += ["permission not expected: " + p for p in sorted(asked - PERMISSIONS)]
    if ("application-debuggable" in text) != debuggable:
        bad.append("the app is %sdebuggable" % ("" if not debuggable else "not "))
    return bad


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for b in iter(lambda: f.read(1 << 20), b""):
            h.update(b)
    return h.hexdigest()


if __name__ == "__main__":                       # android_app.py check <apk> <unity> [debuggable]
    problems = check(sys.argv[2], sys.argv[3], "debuggable" in sys.argv[4:])
    print("\n".join(problems) or "android_app: nothing wrong with " + sys.argv[2])
    sys.exit(bool(problems))
