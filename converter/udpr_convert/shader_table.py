"""Shader table (report): Switch shader path IDs -> the path IDs of OUR shaders, by shader name.

The converter does NOT rewrite references through this table: it keeps the Switch path IDs and puts our shader bytes into
the Switch objects (shaderpack.py), because objects other than materials point into the shader containers too. The table
remains the check that every Switch shader has a build of ours. Background:

The player ships our own compiled Dpr/shaders bundle (the converter never converts that one). Its CAB name is the Switch
one (CAB-1dc8d26be8722a766953ce9d8a444e8c), so references from converted bundles reach it, but Unity gave our shaders
other path IDs: a converted material's m_Shader (file ID of the shaders CAB + Switch path ID) is rewritten through this
table. Both halves are read at conversion time - ours from the player's shipped bundle (never stale), the Switch half
from the Dpr/shaders of the top layer that has one (the dump, or a mod that replaces it).

Measured 2026-11-20: vanilla 63 Switch shaders -> 63 mapped (ours: 64, + URP's ObjectMotionVectorFallback). Our path IDs
are the same in the vanilla and the Luminescent build. Luminescent 2.2F's bundle puts byte-identical copies of UI/Custom
on vanilla's Custom/DepthOfField and Custom/Fxaa IDs (its way to switch both effects off); mapping by name keeps that.

  python -m udpr_convert.shader_table <switch Dpr/shaders> <our a20 Dpr/shaders> [report.json]
"""
import json
import sys

import UnityPy
from UnityPy.files.SerializedFile import SerializedFile

from . import sf28


class ShaderTableError(ValueError):
    pass


def switch_shaders(path):
    env = UnityPy.load(path)
    bf = list(env.files.values())[0]
    out = {}
    cab = None
    for n, f in bf.files.items():
        if not isinstance(f, SerializedFile):
            continue
        cab = n
        for pid, o in f.objects.items():
            if o.type.name == 'Shader':
                out[pid] = o.read_typetree(check_read=False)['m_ParsedForm']['m_Name']
    return cab, out


def our_shaders(path):
    sf = sf28.read_bundle(path)[0]
    out = {}
    for pid, o in sf.objects.items():
        if o.type_name == 'Shader':
            name = o.read()['m_ParsedForm']['m_Name']
            if name in out:
                raise ShaderTableError(f'two shaders named {name} in {path}')
            out[name] = pid
    return sf.name, out


def table(sw_path, our_path):
    """-> (CAB name, {Switch path ID: our path ID}). Raises ShaderTableError when a Switch shader has no build of ours."""
    rep = report(sw_path, our_path)
    if rep['missing']:
        raise ShaderTableError(f'no build of these shaders in {our_path}: {rep["missing"]}')
    return rep['cab'], {int(k): v for k, v in rep['map'].items()}


def report(sw_path, our_path):
    sw_cab, sw = switch_shaders(sw_path)
    our_cab, ours = our_shaders(our_path)
    if sw_cab != our_cab:
        raise ShaderTableError(f'CAB names differ: Switch {sw_cab}, ours {our_cab}')
    names = {}
    for pid, n in sw.items():
        names.setdefault(n, []).append(pid)
    dup = {n: p for n, p in names.items() if len(p) > 1}
    mapping = {str(pid): ours[n] for pid, n in sw.items() if n in ours}
    missing = sorted({n for n in sw.values() if n not in ours})
    extra = sorted(set(ours) - set(sw.values()))
    return {'cab': our_cab, 'ours': ours, 'switch': {str(k): v for k, v in sw.items()}, 'map': mapping,
            'missing': missing, 'extra': extra, 'switch_duplicates': dup}


def main(argv):
    rep = report(argv[0], argv[1])
    if len(argv) > 2:
        with open(argv[2], 'w') as f:
            json.dump(rep, f, indent=1, sort_keys=True)
    print(f'{rep["cab"]}: Switch {len(rep["switch"])} shaders, ours {len(rep["ours"])}, mapped {len(rep["map"])}')
    print('missing (Switch shaders without our build):', rep['missing'])
    print('extra (ours only):', rep['extra'])
    if rep['switch_duplicates']:
        print('Switch names used twice:', rep['switch_duplicates'])
    return 1 if rep['missing'] else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
