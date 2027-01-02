#!/usr/bin/env python3
"""Stage wwise: install the Wwise Unity Integration 2019.2.5.1831 files from the user's own Launcher integration
(Audiokinetic's files are not shipped with this repository).

Source = the Unity project the Audiokinetic Launcher integrated Wwise 2019.2.5 into (config key `wwise`). Copied into Assets/Wwise:
the integration the game ships (`wanted`: no Android, no 32-bit Linux, no plugin .pdb files, not the DSP plugins the game does not
load, not the editor cache Editor/ProjectData). A file or folder that has no .meta here gets the Launcher's .meta with this
project's own GUID, the MD5 of "lustre-product:<.meta path>" (the rule product.py applies too): the same on every machine, so the
export's Wwise script references (stage normalise, after this one) resolve to the same identities everywhere. A .meta already here
is never replaced. Preserve local ScriptableObjects/*.asset and any LauncherInfo.json; fresh settings are made later by
wwise_settings.py. Then the shipped game's two public methods: AkInitializer.LateUpdate and AkGameObj.SetPosition (2019.2.5 made
them private; shipped game code calls them).

  python -I setup/stages/wwise.py [--source <Unity project with Assets/Wwise>]
                               [--destination-project <Unity project> | --check-windows-android]
"""
import argparse
import hashlib
import json
import os
import re
import shutil
import struct
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib"))
import paths  # noqa: E402

OURS = ("ScriptableObjects/", "LauncherInfo.json", "InstallConfig.json", "Editor/ProjectData/")
# Folders and files of the integration the game does not ship: the DSP plugins it does not load, by file name (lib prefix and
# extension dropped)
LEFT_OUT_DSP = {"AkRouterMixer", "ASIO", "CrankcaseAudioREVModelPlayer", "gmesdk", "MasteringSuite", "ResonanceAudio", "TencentGME"}
LEFT_OUT = ("Deployment/Plugins/Linux/x86/", "Documentation/Linux/", "Editor/WwiseMenu/Linux/")
# made here when the Launcher's integration has no .meta for them (folders the integration fills only at edit time, its records)
OWN_METAS = ("ScriptableObjects", "Editor/ProjectData", "InstallConfig.json")
FOLDER_META = ("fileFormatVersion: 2\nguid: {guid}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n"
               "  assetBundleName: \n  assetBundleVariant: \n")
FILE_META = ("fileFormatVersion: 2\nguid: {guid}\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n"
             "  assetBundleVariant: \n")


def wanted(rel):
    """Whether the integration's file or folder `rel` (relative to Assets/Wwise, /-separated) belongs to the project."""
    parts = rel.split("/")
    if rel.startswith(OURS) or rel + "/" in OURS or rel.endswith(".pdb") or "Android" in parts:
        return False
    if (rel + "/").startswith(LEFT_OUT):
        return False
    if "DSP" in parts[:-1]:
        stem = os.path.splitext(parts[-1])[0]
        if (stem[3:] if stem.startswith("lib") else stem) in LEFT_OUT_DSP:
            return False
    return True


DESKTOP_PLATFORMS = {"win64": "Windows", "linux64": "Linux", "macos": "Mac"}
EDITOR_PLATFORMS = {"win32": "Windows", "linux": "Linux", "darwin": "Mac"}


def needs_integration_file(relative, target, editor):
    """Check all common files, plus the platforms used by this Editor and its selected player."""
    if target == "android" and editor == "win32":
        optional = {"Linux", "Mac", "iOS"}  # Windows-hosted Android uses the existing Android and Windows checks.
    else:
        selected, host = DESKTOP_PLATFORMS.get(target), EDITOR_PLATFORMS.get(editor)
        optional = set(DESKTOP_PLATFORMS.values()) - {selected, host} if selected and host else set()
    return optional.isdisjoint(relative.split("/"))


def own_guid(rel):
    """This project's GUID for Assets/Wwise/<rel>: the MD5 of "lustre-product:Assets/Wwise/<rel>.meta" (product.py's rule)."""
    return hashlib.md5(("lustre-product:Assets/Wwise/" + rel + ".meta").encode("utf-8")).hexdigest()


def write_meta(src, dst, rel, folder):
    """Assets/Wwise/<rel>.meta when there is none: the Launcher's own (importer settings) with this project's GUID."""
    meta = os.path.join(dst, rel + ".meta")
    if os.path.exists(meta):
        return 0
    guid = own_guid(rel)
    launcher = os.path.join(src, rel + ".meta")
    if os.path.isfile(launcher):
        with open(launcher, encoding="utf-8", newline="") as file:
            text = file.read()
        text, n = re.subn(r"(?m)^guid: [0-9a-f]{32}(\r?)$", lambda m: "guid: " + guid + m.group(1), text)   # LF or CRLF
        if n != 1:
            sys.exit("the Launcher's %s.meta has no single GUID" % rel)
    else:
        text = (FOLDER_META if folder else FILE_META).format(guid=guid)
    os.makedirs(os.path.dirname(meta), exist_ok=True)
    with open(meta, "w", encoding="utf-8", newline="") as f:
        f.write(text)
    return 1


# Patched files carry a comment tagged TAG. A copy patched before the rename carries OLD_TAG and still counts as patched.
TAG, OLD_TAG = "// Lustre:", "// uDPR:"
PATCHES = [("Deployment/Components/AkInitializer.cs", "private void LateUpdate()", "public void LateUpdate()"),
           ("Deployment/Components/AkGameObj.cs", "private void SetPosition()", "public void SetPosition()"),
           # Wwise 2019.2 activates editor plugins for the Windows and macOS editors only; on Linux it would switch the Linux
           # plugins (Plugins/Linux/x86_64/<config>) off at every editor start. Same rule as Windows, for the Linux editor only.
           ("Editor/WwiseSetupWizard/AkPluginActivator.cs",
            '\t\t\t\t\teditorOS = "Windows";\r\n\t\t\t\t\tbreak;\r\n',
            '\t\t\t\t\teditorOS = "Windows";\r\n\t\t\t\t\tbreak;\r\n#if UNITY_EDITOR_LINUX\r\n\r\n\t\t\t\tcase "Linux":\r\n'
            '\t\t\t\t\teditorCPU = splitPath[5];\r\n\t\t\t\t\tpluginConfig = splitPath[6];\r\n\t\t\t\t\teditorOS = "Linux";\r\n'
            '\t\t\t\t\tbreak;\r\n#endif\r\n'),
           # UNITY_64 is deprecated from Unity 6.7 (Unity's CoreCLR-readiness warning UAC0008): the same test at run time
           ("Deployment/API/Handwritten/Common/AkCommonPlatformSettings.cs",
            '#if UNITY_64\r\n\t\tarchitectureName += "_64";\r\n#endif\r\n',
            '\t\tif (System.IntPtr.Size == 8)\t// Lustre: was #if UNITY_64 (deprecated from Unity 6.7)\r\n'
            '\t\t\tarchitectureName += "_64";\r\n')]
# Unity 7000.0.0a22 compiles with C# 14, where `field` is a keyword inside a property accessor (error CS9273): Wwise's
# DefaultHandles.Hidden names a local `field` in its get and set. `@field` is the same identifier in every C# version.
_HIDDEN = ('\t\t\tvar field = type.GetField("s_Hidden",\r\n'
           '\t\t\t\tSystem.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);\r\n')
for _use in ('\t\t\treturn (bool) field.GetValue(null);\r\n', '\t\t\tfield.SetValue(null, value);\r\n'):
    PATCHES.append(("Editor/WwiseComponents/AkGameObjectInspector.cs", _HIDDEN + _use,
                    _HIDDEN.replace("var field", "var @field") + _use.replace("field.", "@field.")))
LINUX_GUARD_OLD = b"#if UNITY_STANDALONE_LINUX && ! UNITY_EDITOR"
LINUX_GUARD_NEW = b"#if (UNITY_STANDALONE_LINUX && ! UNITY_EDITOR) || UNITY_EDITOR_LINUX"

# Unity 6.7 made Object.GetInstanceID() and EditorUtility.InstanceIDToObject(int) compile errors: Unity objects are named by
# a 64-bit EntityId. Each Wwise file that uses them becomes "#if UNITY_6000_7_OR_NEWER <EntityId version> #else <shipped file>
# #endif" - unchanged in older editors. Wwise names a Unity object by a 64-bit AkGameObjectID, so the EntityId's raw value
# (EntityId.ToULong) takes the place of the instance ID; lists and dictionaries keyed by instance ID are keyed by EntityId.
ENTITY_MARK = TAG + " Unity 6.7 EntityId version above, shipped Wwise code below"
ENTITY_RULES = [
    (r"\(ulong\)\s*(\w+(?:\[\w+\])?\.)?GetInstanceID\(\)", r"UnityEngine.EntityId.ToULong(\1GetEntityId())"),
    (r"\bGetInstanceID\(\)", "GetEntityId()"),
    (r"UnityEditor\.EditorUtility\.InstanceIDToObject\(\(int\)\s*([\w.]+)\)",
     r"UnityEditor.EditorUtility.EntityIdToObject(UnityEngine.EntityId.FromULong(\1))"),
    (r"var instanceIds = new System\.Collections\.Generic\.List<int>\(\);",
     "var instanceIds = new System.Collections.Generic.List<UnityEngine.EntityId>();"),
    (r"System\.Collections\.Generic\.Dictionary<int, System\.Collections\.Generic\.List<AkEnvironment>>",
     "System.Collections.Generic.Dictionary<UnityEngine.EntityId, System.Collections.Generic.List<AkEnvironment>>"),
]


def applied(text, new):
    """True when the patch text `new` is already in the file, with either comment tag."""
    return text.count(new) == 1 or text.count(new.replace(TAG, OLD_TAG)) == 1


def entity_id_versions(dst):
    done = 0
    for dp, dn, fn in os.walk(dst):
        for f in fn:
            if not f.endswith(".cs"):
                continue
            p = os.path.join(dp, f)
            raw = open(p, "rb").read()
            if b"GetInstanceID()" not in raw and b"InstanceIDToObject(" not in raw:
                continue
            bom = raw.startswith(b"\xef\xbb\xbf")
            text = raw.decode("utf-8-sig")
            if ENTITY_MARK in text or ENTITY_MARK.replace(TAG, OLD_TAG) in text:
                continue
            nl = "\r\n" if "\r\n" in text else "\n"
            new = text
            for pat, rep in ENTITY_RULES:
                new = re.sub(pat, rep, new)
            left = [m for m in ("GetInstanceID()", "InstanceIDToObject(") if m in new]
            if left:
                sys.exit("cannot make the Unity 6.7 version of %s: %s left" % (os.path.relpath(p, dst), ", ".join(left)))
            body = text if text.endswith(nl) else text + nl
            new = new if new.endswith(nl) else new + nl
            out = "#if UNITY_6000_7_OR_NEWER" + nl + new + "#else " + ENTITY_MARK + nl + body + "#endif" + nl
            open(p, "wb").write((b"\xef\xbb\xbf" if bom else b"") + out.encode("utf-8"))
            done += 1
            print("Unity 6.7 EntityId version: %s" % os.path.relpath(p, dst).replace("\\", "/"))
    return done


def check_android(src, version, *, windows_host):
    """Check Android inputs and, for the Windows editor, its native host integration."""
    from android_app import segments

    if "Unity Integration Bundle: 2019.2.5.1831" not in version:
        sys.exit("the source integration must be Unity bundle 2019.2.5.1831")
    deployment = os.path.join(src, "Deployment")
    api = ("API/Generated/Android", "API/Handwritten/Android")
    if windows_host:
        api += ("API/Generated/Windows", "API/Handwritten/Windows")
    for folder in api:
        path = os.path.join(deployment, folder)
        if not os.path.isdir(path) or not any(name.endswith(".cs") for name in os.listdir(path)):
            sys.exit("Wwise C# platform files are missing: " + path)
    required = (
        "Plugins/Android/arm64-v8a/Release/libAkSoundEngine.so",
        "Plugins/Android/arm64-v8a/DSP/libAkFlanger.so",
    )
    if windows_host:
        required += ("Plugins/Windows/x86_64/Release/AkSoundEngine.dll",
                     "Plugins/Windows/x86_64/DSP/AkFlanger.dll")
    for relative in required:
        path = os.path.join(deployment, relative)
        try:
            with open(path, "rb") as f:
                blob = f.read()
            if relative.endswith(".dll"):
                pe, = struct.unpack_from("<I", blob, 0x3c)
                machine, = struct.unpack_from("<H", blob, pe + 4)
                compatible = blob[:2] == b"MZ" and blob[pe:pe + 4] == b"PE\0\0" and machine == 0x8664
            else:
                machine, = struct.unpack_from("<H", blob, 18)
                compatible = blob[:6] == b"\x7fELF\x02\x01" and machine == 183
                aligned = segments(blob) if compatible else []
                compatible = bool(aligned) and min(aligned) >= 16384
        except (OSError, struct.error) as error:
            sys.exit(f"cannot check Wwise platform library {path}: {error}")
        if not compatible:
            sys.exit("Wwise library has the wrong machine or page alignment: " + path)
        print(f"{hashlib.sha256(blob).hexdigest()}  {relative}")
    print("Wwise " + ("Windows x64 and " if windows_host else "") + "Android ARM64 integration OK")


def add_unity_dependencies(project):
    """Use the main project's package pins when preparing an independent Unity project."""
    packages = ("com.unity.timeline", "com.unity.modules.timelinefoundation", "com.unity.modules.physics",
                "com.unity.modules.unitywebrequest", "com.unity.modules.uielements")
    refs = os.path.join(paths.PROJECT, "Packages", "manifest.json")
    target = os.path.join(project, "Packages", "manifest.json")
    with open(refs, encoding="utf-8-sig") as file:
        pinned = json.load(file)["dependencies"]
    with open(target, encoding="utf-8-sig") as file:
        manifest = json.load(file)
    current = manifest.setdefault("dependencies", {})
    # Keep explicit choices in existing projects. The Lustre versions fill missing entries.
    missing = {name: pinned[name] for name in packages if name not in current}
    if missing:
        current.update(missing)
        with open(target, "w", encoding="utf-8", newline="\n") as file:
            json.dump(manifest, file, indent=2)
            file.write("\n")
        print("Wwise Unity dependencies: " + ", ".join(missing))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--source", default=paths.CFG.get("wwise"))
    mode = ap.add_mutually_exclusive_group()
    mode.add_argument("--destination-project", help="stage the integration in this existing Unity project")
    mode.add_argument("--check-windows-android", action="store_true", help="verify the platform inputs without staging them")
    a = ap.parse_args()
    if not a.source:
        sys.exit("no Wwise source project configured (setup.py --wwise <project the Launcher integrated Wwise into>)")
    src = os.path.join(a.source, "Assets", "Wwise")
    with open(os.path.join(src, "Version.txt"), encoding="utf-8", errors="replace") as f:
        ver = f.read()
    if "2019.2.5 Build 7349" not in ver:
        sys.exit("the source integration is not Wwise 2019.2.5 Build 7349")
    if a.check_windows_android:
        check_android(src, ver, windows_host=True)
        return
    target_platform = (paths.CFG.get("build_target") or "").lower()
    android = target_platform == "android"
    windows_android = android and os.name == "nt"
    if android:
        check_android(src, ver, windows_host=windows_android)
    assets = paths.ASSETS
    if a.destination_project:
        if not os.path.isfile(os.path.join(a.destination_project, "ProjectSettings", "ProjectVersion.txt")):
            sys.exit("--destination-project must be an existing Unity project")
        assets = os.path.join(a.destination_project, "Assets")
    dst = os.path.join(assets, "Wwise")
    if os.path.normcase(os.path.realpath(src)) == os.path.normcase(os.path.realpath(dst)):
        sys.exit("the Wwise source and staging destination must be separate projects")
    if a.destination_project:
        add_unity_dependencies(a.destination_project)
    copied = same = metas = 0
    for dp, dn, fn in os.walk(src):
        here = os.path.relpath(dp, src).replace("\\", "/")
        if here != "." and not wanted(here):
            dn[:] = []
            continue
        if here != ".":
            metas += write_meta(src, dst, here, True)
        for f in fn:
            rel = f if here == "." else here + "/" + f
            if f.endswith(".meta") or not wanted(rel):
                continue
            s, d = os.path.join(dp, f), os.path.join(dst, rel)
            metas += write_meta(src, dst, rel, False)
            if os.path.exists(d) and open(s, "rb").read() == open(d, "rb").read():
                same += 1
                continue
            os.makedirs(os.path.dirname(d), exist_ok=True)
            shutil.copyfile(s, d)
            copied += 1
    for rel in OWN_METAS:
        metas += write_meta(src, dst, rel, rel != "InstallConfig.json")
    top = dst + ".meta"                                       # Assets/Wwise.meta, by the same rule
    if not os.path.exists(top):
        with open(top, "w", encoding="utf-8", newline="") as f:
            f.write(FOLDER_META.format(guid=hashlib.md5(b"lustre-product:Assets/Wwise.meta").hexdigest()))
        metas += 1
    print("copied %d, already identical %d, .meta files written %d" % (copied, same, metas))
    # every Wwise file / folder we have a .meta for must now exist. Folders the integration fills only at edit time
    # (Editor/ProjectData) are created empty; InstallConfig.json is the Launcher's own record, empty in this project.
    missing = []
    for dp, dn, fn in os.walk(dst):
        for f in fn:
            if f.endswith(".meta"):
                target = os.path.join(dp, f[:-5])
                if os.path.exists(target):
                    continue
                rel = os.path.relpath(target, dst).replace("\\", "/")
                if not needs_integration_file(rel, target_platform, sys.platform):
                    continue
                if "folderAsset: yes" in open(os.path.join(dp, f), encoding="utf-8", errors="replace").read():
                    os.makedirs(target, exist_ok=True)
                elif rel == "InstallConfig.json":
                    open(target, "wb").close()
                else:
                    missing.append(rel)
    if missing:
        for m in missing[:20]:
            print("  missing: " + m)
        sys.exit("%d Wwise files are missing after the copy. Install the integration for the Editor and selected target."
                 % len(missing))
    for rel, old, new in PATCHES:
        p = os.path.join(dst, rel)
        text = open(p, encoding="utf-8-sig", newline="").read()
        bom = open(p, "rb").read(3) == b"\xef\xbb\xbf"
        if applied(text, new):              # (a patch's new text may contain its old text)
            print("patch already applied: %s" % rel)
            continue
        if text.count(old) != 1:
            sys.exit("cannot patch %s: '%s' found %d times" % (rel, old, text.count(old)))
        with open(p, "w", encoding="utf-8-sig" if bom else "utf-8", newline="") as f:
            f.write(text.replace(old, new))
        print("patched %s: %s" % (rel, new))
    # Wwise 2019.2 compiles its Linux API for Linux players only; the Linux EDITOR (UNITY_EDITOR_LINUX) gets no platform API at
    # all (the Windows one is fenced to the Windows editor) and the project does not compile. Widen the first-line guard of
    # each Linux file to the Linux editor too - a no-op in a Windows or macOS editor, where UNITY_EDITOR_LINUX is not defined.
    gen = os.path.join(dst, "Deployment", "API", "Generated", "Linux")
    for f in sorted(os.listdir(gen)) if os.path.isdir(gen) else []:
        if not f.endswith(".cs"):
            continue
        p = os.path.join(gen, f)
        raw = open(p, "rb").read()
        nl = b"\r\n" if b"\r\n" in raw[:200] else b"\n"
        first, rest = raw.split(nl, 1)
        if first.strip() == LINUX_GUARD_NEW:
            print("patch already applied: Generated/Linux/%s" % f)
            continue
        if first.strip() != LINUX_GUARD_OLD:
            sys.exit("cannot patch Generated/Linux/%s: first line is %r" % (f, first[:80]))
        open(p, "wb").write(LINUX_GUARD_NEW + nl + rest)
        print("patched Generated/Linux/%s: Linux editor included" % f)
    extensions = os.path.join(dst, "Extensions")
    if os.path.isfile(os.path.join(extensions, "AkSoundEngine.extensions.cs")):
        # Legacy integration puts sound-engine partial methods outside Deployment's assembly.
        asmref = os.path.join(extensions, "Lustre.AkWwise.Extensions.asmref")
        content = '{"reference": "AkWwise"}\n'
        if os.path.exists(asmref):
            with open(asmref, encoding="utf-8") as installed:
                if json.load(installed).get("reference") != "AkWwise":
                    sys.exit("Wwise extensions already have a conflicting assembly reference")
        else:
            with open(asmref, "w", encoding="utf-8", newline="\n") as installed:
                installed.write(content)
        write_meta(src, dst, "Extensions/Lustre.AkWwise.Extensions.asmref", False)
    entity_id_versions(dst)
    print("wwise OK")


if __name__ == "__main__":
    main()
