#!/usr/bin/env python3
"""Stage shader_convert: install the in-player shader converter into the Unity project.

The player converts the game's shaders itself at first start (setup/runtime_shader_sources/convert: Switch NVN programs -> pinned
Ryujinx translator -> GLSL -> URP edits -> SPIR-V -> Unity 7 Shader objects). This stage puts what that needs into
Assets/Plugins/LustreShaderConvert:

  Sources/            the converter, the GLSL compiler wrapper and the Unity 7 program codecs, compiled into Lustre.Player
                      (Lustre.Player.asmref); Registration.cs only once Player has the PcConvert.ShaderRewriters hook,
                      Fallback.cs only once it has PcConvert.IShaderRewriterFallback (mod imports leave out what fails)
  Lustre.ShaderXlate.dll                       the pinned Ryujinx shader translator (managed, every platform)
  Linux/x86_64/liblustre_shader_compiler.so    shaderc/glslang/SPIRV-Tools behind the owned C ABI (Linux player + editor)
  Windows/x86_64/lustre_shader_compiler.dll    the same for Windows x64
  macOS/arm64/liblustre_shader_compiler.dylib  the same for Macs with Apple silicon
  .../lustre_shader_msl                        SPIRV-Cross behind an owned C ABI, for the three: Metal shaders for a Mac or an iPhone
  Notices/                                     the licences of the above

Metas get stable GUIDs (uuid5 of the path), so re-running changes nothing. Nothing is downloaded or built here.

Setup stage `converter` runs it with no binary arguments: it installs the builds this checkout pins in
setup/data/shader_converter.json (committed under tools/shader_xlate/prebuilt and native/shader_compiler/prebuilt; each SHA-256
is checked), for Linux and Windows. --check only says whether the installed converter is the one this checkout would install.
To try a new build, name it (--translator / --linux-lib / --windows-lib); to ship it, commit it under
prebuilt/ and update the pin.

  python3 -I setup/stages/shader_convert.py [--project <Unity project>] [--check]
  python3 -I setup/stages/shader_convert.py --translator <Lustre.ShaderXlate.dll> --linux-lib <liblustre_shader_compiler.so>
          [--windows-lib <lustre_shader_compiler.dll>] [--project <Unity project>]
"""
import argparse
import hashlib
import json
import os
import shutil
import sys
import uuid
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
TARGET = 'Assets/Plugins/LustreShaderConvert'
CONVERT = REPO / 'setup/runtime_shader_sources/convert'
COMPILER = [REPO / 'setup/runtime_shader_sources/compiler/GlslCompiler.cs']
# only for a Mac's shaders: not in the identity, so a change here does not make Linux and Windows players convert their game again
METAL = [CONVERT / 'MetalPrograms.cs', REPO / 'setup/runtime_shader_sources/compiler/MetalTranslator.cs']
CODECS = [REPO / 'setup/runtime_shader_sources/codec' / n for n in ('Smolv.cs', 'OpcodeTables.g.cs', 'Unity7Parameters.cs', 'Unity7Program.cs')]
PLAYER_ASMDEF = 'Assets/Scripts/_Ours/Player/Lustre.Player.asmdef'
HOOK_FILE = 'Assets/Scripts/_Ours/Player/Converter/IShaderRewriter.cs'
PIN = REPO / 'setup/data/shader_converter.json'
REGISTRATION_FILE = 'Sources/Registration.cs'

REGISTRATION = '''// Lustre in-player shader converter: makes it the shader writer of first start and mod imports (installed by
// setup/stages/shader_convert.py once Player has PcConvert.ShaderRewriters). Owned code.
using Lustre.ShaderCompiler;
using PcConvert;
using UnityEngine;

namespace Lustre.ShaderConvert
{
    static class Registration
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            ShaderRewriters.Default = () => new SwitchShaderRewriter();
            TrinityPresentation.CompileParticles = ParticleShaderWriter.Prepare;
            TrinityPresentation.CompilePanels = ParticleShaderWriter.PreparePanels;
            TrinityPresentation.CompileMove = ParticleShaderWriter.PrepareMove;
            ShaderTarget.Metal = PcPlatform.PcTarget.Mac;
            ShaderRewriters.DefaultIdentity = "Lustre.ShaderConvert:@IDENTITY@" + (ShaderTarget.Metal ? ":metal:@METAL@" : "");
            ShaderRewriters.Check = Check;
        }

        // one small shader through the native libraries: they are there, and they work on this system
        static string Check()
        {
            try
            {
                using (var compiler = new GlslCompiler())
                {
                    var made = compiler.Compile("#version 450\\nlayout(location = 0) out vec4 c;\\nvoid main() { c = vec4(1.0); }\\n", GlslStage.Fragment, "check");
                    if (ShaderTarget.Metal) MetalTranslator.Translate(made.CopyBytes(), GlslStage.Fragment, "check", new MetalTranslator.Slot[0]);
                }
                return null;
            }
            catch (System.Exception e) { return (e.InnerException ?? e).Message; }
        }
    }
}
'''

FALLBACK = '''// Lustre in-player shader converter: lets mod imports turn on SwitchShaderRewriter.LeaveOutFailures through Player's
// interface (installed by setup/stages/shader_convert.py once Player has PcConvert.IShaderRewriterFallback). Owned code.
namespace Lustre.ShaderConvert
{
    public sealed partial class SwitchShaderRewriter : PcConvert.IShaderRewriterFallback { }
}
'''


def guid(rel):
    return uuid.uuid5(uuid.NAMESPACE_OID, 'Lustre.ShaderConvert:' + rel).hex


def meta(rel, importer='DefaultImporter', folder=False, platforms=None):
    text = 'fileFormatVersion: 2\nguid: ' + guid(rel) + '\n'
    if folder:
        text += 'folderAsset: yes\n'
    text += importer + ':\n  externalObjects: {}\n'
    if importer == 'PluginImporter':
        text += ('  serializedVersion: 3\n  iconMap: {}\n  executionOrder: {}\n  defineConstraints: []\n'
                 '  isPreloaded: 0\n  isOverridable: 0\n  isExplicitlyReferenced: 0\n  validateReferences: 1\n  platformData:\n'
                 '    Any:\n      enabled: 0\n      settings: {}\n')
        for name, settings in platforms:
            text += '    %s:\n      enabled: 1\n      settings:\n' % name
            text += ''.join('        %s: %s\n' % kv for kv in settings) if settings else ''
            if not settings:
                text = text[:-len('      settings:\n')] + '      settings: {}\n'
    return (text + '  userData: \n  assetBundleName: \n  assetBundleVariant: \n').encode()


def write(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    if not path.exists() or path.read_bytes() != data:
        path.write_bytes(data)


# The translator and the native compiler exist for desktop Linux and Windows only. Lustre.Player is also built for phones
# (HybridCLR), where these sources would not compile; there no rewriter is registered and prepare reads shaders.pack.
PLATFORMS = b'UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_WIN || UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX'


def guard(source):
    return b'#if ' + PLATFORMS + b'\n' + source.rstrip(b'\n') + b'\n#endif\n'


def build_paths(data):
    """Home or removable-media paths, or this machine's login or home folder, in a binary (as UTF-8 or UTF-16). The login
    counts only as a path component (/<login>/ or \\<login>\\): a bare login such as `user` or `test` is an ordinary word in a
    binary (the pinned translator has `userDefinedMap`)."""
    import getpass
    import os
    wanted = {w: w for w in ('/run/media/', '/home/', '/Users/', 'C:\\Users\\', 'C:/Users/')}
    try:
        login = getpass.getuser()
    except Exception:
        login = ''
    if login:
        for sep in ('/', '\\'):
            wanted[sep + login + sep] = 'login'
    home = os.path.expanduser('~')
    if home not in ('~', '/', '/root') and len(home) > 4:
        wanted[home.rstrip('/\\') + ('\\' if '\\' in home else '/')] = 'home folder'
    return sorted({label for w, label in wanted.items() if w.encode() in data or w.encode('utf-16-le') in data})


# the pinned builds beside the three that decide what Linux and Windows players write: pin key -> place under TARGET
MORE = {'mac_lib': 'macOS/arm64/liblustre_shader_compiler.dylib', 'mac_metal': 'macOS/arm64/liblustre_shader_msl.dylib',
        'linux_metal': 'Linux/x86_64/liblustre_shader_msl.so', 'windows_metal': 'Windows/x86_64/lustre_shader_msl.dll'}


def pinned(pin=PIN, repo=REPO, keys=('translator', 'linux_lib', 'windows_lib')):
    """(translator, linux library, windows library): this checkout's pinned builds, each checked against its SHA-256; keys: others."""
    man = json.loads(Path(pin).read_text(encoding='utf-8'))
    out = []
    for key in keys:
        entry = man[key]
        f = Path(repo) / entry['path']
        if not f.is_file():
            sys.exit('shader_convert: the pinned %s %s is missing from this checkout' % (key, entry['path']))
        have = hashlib.sha256(f.read_bytes()).hexdigest()
        if have != entry['sha256']:
            sys.exit('shader_convert: %s is %s, but setup/data/shader_converter.json pins %s' % (entry['path'], have[:16],
                                                                                                    entry['sha256'][:16]))
        out.append(f)
    return tuple(out)


def checked_binaries(binaries):
    for f in binaries:
        if not f.is_file():
            sys.exit('shader_convert: missing ' + str(f))
        named = build_paths(f.read_bytes())
        if named:
            sys.exit('shader_convert: %s names its build machine (%s): rebuild it with the paths mapped '
                     '(tools/shader_xlate/prepare.py, native/shader_compiler)' % (f, ', '.join(named)))


def sources():
    """The converter's sources that decide what a Linux or Windows player writes (the identity is made of these)."""
    return [f for f in sorted(CONVERT.glob('*.cs')) if f not in METAL] + COMPILER + CODECS


def converter_identity(translator, linux_lib, windows_lib=None):
    """The shader writer's identity (ShaderRewriters.DefaultIdentity after 'Lustre.ShaderConvert:'): a digest of this checkout's
    converter sources and the binaries installed with them. Lustre.Player keeps converted data under it, and release.py checks
    a package's identity against its own binaries."""
    return hashlib.sha256(b''.join(hashlib.sha256(f.read_bytes()).digest() for f in
                                   sources() + [translator, linux_lib] + ([windows_lib] if windows_lib else []))).hexdigest()[:32]


def metal_identity():
    """What a Mac's prepared data also goes by: a digest of the parts only its shaders are made with."""
    return hashlib.sha256(b''.join(hashlib.sha256(f.read_bytes()).digest() for f in METAL)).hexdigest()[:8]


def plan(project, translator, linux_lib, windows_lib=None):
    """{path under TARGET: (bytes, importer)} - everything the converter install holds, besides the folder metas."""
    if not (project / PLAYER_ASMDEF).is_file():
        sys.exit('shader_convert: no %s in %s' % (PLAYER_ASMDEF, project))
    if (project / 'Assets/Plugins/LustreShaderRuntime').exists():
        sys.exit('shader_convert: Assets/Plugins/LustreShaderRuntime is installed: its codecs would be compiled twice into Lustre.Player')
    checked_binaries([translator, linux_lib] + ([windows_lib] if windows_lib else []))
    files = {}                                                     # relative path -> (bytes, meta)

    for s in sources() + METAL:
        files['Sources/' + s.name] = (guard(s.read_bytes()), 'MonoImporter')
    identity = converter_identity(translator, linux_lib, windows_lib)
    files['Sources/Lustre.Player.asmref'] = (b'{\n    "reference": "Lustre.Player"\n}\n', 'AssemblyDefinitionReferenceImporter')
    hook = project / HOOK_FILE
    if hook.is_file() and b'class ShaderRewriters' in hook.read_bytes():
        files[REGISTRATION_FILE] = (guard(REGISTRATION.replace('@IDENTITY@', identity).replace('@METAL@', metal_identity()).encode()), 'MonoImporter')
    if hook.is_file() and b'interface IShaderRewriterFallback' in hook.read_bytes():
        files['Sources/Fallback.cs'] = (guard(FALLBACK.encode()), 'MonoImporter')
    files['Lustre.ShaderXlate.dll'] = (translator.read_bytes(),
                                       ('PluginImporter', [('Editor', []), ('Linux64', []), ('Win64', []), ('OSXUniversal', [])]))
    linux = ('PluginImporter', [('Editor', [('CPU', 'x86_64'), ('OS', 'Linux')]), ('Linux64', [('CPU', 'x86_64')])])
    windows = ('PluginImporter', [('Editor', [('CPU', 'x86_64'), ('OS', 'Windows')]), ('Win64', [('CPU', 'x86_64')])])
    mac = ('PluginImporter', [('Editor', [('CPU', 'ARM64'), ('OS', 'OSX')]), ('OSXUniversal', [('CPU', 'ARM64')])])
    files['Linux/x86_64/liblustre_shader_compiler.so'] = (linux_lib.read_bytes(), linux)
    if windows_lib:
        files['Windows/x86_64/lustre_shader_compiler.dll'] = (windows_lib.read_bytes(), windows)
    more = pinned(keys=tuple(MORE))
    checked_binaries(more)
    for place, f in zip(MORE.values(), more):
        files[place] = (f.read_bytes(), {'L': linux, 'W': windows, 'm': mac}[place[0]])
    for name, f in notices(bool(windows_lib)).items():
        files['Notices/' + name] = (f.read_bytes(), 'DefaultImporter')
    return files


def notices(windows):
    """The licence texts of the shader converter's parts, by the name they get: beside the installed converter, and in every package's
    licenses folder (release.py). windows: with those of the runtime that only the Windows library contains."""
    found = {'Ryujinx-LICENSE.txt': REPO / 'tools/shader_xlate/vendor/ryujinx/LICENSE.txt',
               'Spv.Generator-LICENSE.txt': REPO / 'tools/shader_xlate/vendor/ryujinx/src/Spv.Generator/LICENSE',
               'ShaderXlate-THIRD_PARTY.md': REPO / 'tools/shader_xlate/THIRD_PARTY.md',
               'SPIRV-Cross-LICENSE.txt': REPO / 'native/shader_msl/notices/SPIRV-Cross-LICENSE.txt',
               'SMOLV-LICENSE.txt': REPO / 'setup/runtime_shader_sources/codec/SMOLV-LICENSE.txt'}
    base = REPO / 'native/shader_compiler/notices'
    for f in sorted(base.rglob('*')):
        if f.is_file() and (windows or not f.relative_to(base).parts[0] == 'llvm-mingw'):   # (MinGW runtime: Windows only)
            found[f.relative_to(base).as_posix().replace('/', '-')] = f
    for f in found.values():
        if not f.is_file():
            sys.exit('shader_convert: missing notice ' + str(f))
    return found


def layout(files):
    """{path under the project: bytes} - the files, their metas and the folder metas."""
    out = {}
    for rel, (data, imp) in files.items():
        importer, platforms = (imp, None) if isinstance(imp, str) else imp
        out[TARGET + '/' + rel] = data
        out[TARGET + '/' + rel + '.meta'] = meta(TARGET + '/' + rel, importer, platforms=platforms)
        parts = rel.split('/')
        for i in range(1, len(parts)):
            folder = '/'.join(parts[:i])
            out[TARGET + '/' + folder + '.meta'] = meta(TARGET + '/' + folder, folder=True)
    out[TARGET + '.meta'] = meta(TARGET, folder=True)
    return out


def stale(project, pin=PIN):
    """What differs between the project's converter install and the one this checkout pins ([] = up to date)."""
    project = Path(project)
    want = layout(plan(project, *pinned(pin)))
    root = project / TARGET
    have = {(TARGET + '/' + f.relative_to(root).as_posix()) for f in root.rglob('*') if f.is_file()} if root.is_dir() else set()
    if (project / (TARGET + '.meta')).is_file():
        have.add(TARGET + '.meta')
    diff = sorted(rel for rel, data in want.items() if rel not in have or (project / rel).read_bytes() != data)
    return diff + sorted(have - set(want))


def install(project, files):
    root = project / TARGET
    want = layout(files)
    # the writer's registration (its identity) goes first and comes back last: an install cut short leaves no writer (the player
    # then refuses to convert, and product.py refuses the install), never a new identity beside older binaries or sources
    # (an obsolete file counts as a change too: the registration comes back only after the old files are gone)
    registration = [TARGET + '/' + REGISTRATION_FILE + m for m in ('', '.meta')]
    keep = {rel[len(TARGET) + 1:] for rel in want if rel.startswith(TARGET + '/')}
    keep |= {k[:-len('.meta')] for k in keep if k.endswith('.meta')}     # (the folders)
    obsolete = sorted((f for f in root.rglob('*') if f.relative_to(root).as_posix() not in keep), reverse=True) \
        if root.is_dir() else []
    if obsolete or any(rel not in registration and not ((project / rel).is_file() and (project / rel).read_bytes() == data)
                       for rel, data in want.items()):
        for rel in registration:
            if (project / rel).is_file():
                (project / rel).unlink()
    for rel, data in want.items():
        if rel not in registration:
            write(project / rel, data)
    for f in obsolete:
        if f.is_dir():
            shutil.rmtree(f)
        elif f.exists():
            f.unlink()
    for rel in registration:
        if rel in want:
            write(project / rel, want[rel])
    digest = hashlib.sha256(b''.join(rel.encode() + hashlib.sha256(files[rel][0]).digest() for rel in sorted(files))).hexdigest()
    print('shader_convert: %d files in %s (%s), registration %s, mod fallback %s' % (len(files), TARGET, digest[:16],
          'on' if REGISTRATION_FILE in files else 'off (Player has no ShaderRewriters hook yet)',
          'on' if 'Sources/Fallback.cs' in files else 'off (Player has no IShaderRewriterFallback yet)'))


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--translator', type=Path)
    p.add_argument('--linux-lib', type=Path)
    p.add_argument('--windows-lib', type=Path)
    p.add_argument('--project', type=Path, default=REPO)
    p.add_argument('--check', action='store_true', help="exit 1 when the installed converter is not this checkout's pinned one")
    a = p.parse_args()
    project = a.project.resolve()
    given = [x for x in (a.translator, a.linux_lib, a.windows_lib) if x]
    if a.check:
        if given:
            p.error('--check compares with the pinned builds: give no binaries')
        diff = stale(project)
        if diff:
            print('shader_convert: the installed converter differs from the pinned one (%d files, e.g. %s)' % (len(diff), diff[0]))
            sys.exit(1)
        print('shader_convert: the installed converter is the pinned one')
        return
    if given:
        if not (a.translator and a.linux_lib):
            p.error('a build of your own needs --translator and --linux-lib (no binaries: the pinned builds)')
        binaries = (a.translator, a.linux_lib, a.windows_lib)
    else:
        binaries = pinned()
        print('shader_convert: the pinned builds (setup/data/shader_converter.json): translator %s, Linux %s, Windows %s'
              % tuple(hashlib.sha256(f.read_bytes()).hexdigest()[:8] for f in binaries))
    install(project, plan(project, *binaries))


if __name__ == '__main__':
    main()
