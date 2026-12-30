"""xcode_fix.py <exported Xcode project folder> [--xcode 2730] [--icon <1024 px PNG>]: what Unity 7000.0.0b2's export leaves for Xcode 27 to complain
about. Runs after every export (build_ios.sh), changes nothing twice, and reads the project file back at the end.

  1. "Update to recommended settings": the project says it was checked by this Xcode version. Script sandboxing stays off on purpose: Unity's
     il2cpp step writes thousands of files that cannot be declared.
  2. "Accent color is not present": an AccentColor set in the catalog the setting names.
  3. "A 1024x1024 app store icon is required": all icon sizes from one picture, without an alpha channel.
  4. "Run script build phase will be run during every build": marked as meant. Its inputs are a whole source tree; if they were declared incompletely,
     Xcode would keep an old library after a new export. The step itself only compiles what changed.
  5. "'x.o' has no symbols" (source files that are empty on iOS): this one message is dropped from the il2cpp step's output, everything else and
     the exit code stay.
  6. Memory of the Mac: il2cpp starts as many compilers as there are processor cores, the largest of our files take 0.9 GB each. One compiler for every 2 GB.
     With 8 GB: four, which leaves room for Xcode and macOS.
  7. The library of Burst names every part by its whole path on the machine that made it: only the file's name stays, in the same room.
  8. Only with --more-memory: the app asks for the entitlement increased-memory-limit. Off by default: not every Apple ID may be allowed to sign it."""
import json, os, re, sys
from PIL import Image, ImageDraw

MORE_MEMORY = """<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
	<key>com.apple.developer.kernel.increased-memory-limit</key>
	<true/>
</dict>
</plist>
"""

def icon(size=1024):
    """Our own drawing: a cut stone with a light edge."""
    s = 4; n = size * s; im = Image.new('RGB', (n, n), (18, 24, 38)); d = ImageDraw.Draw(im); p = lambda x, y: (x * n, y * n)
    for y in range(n):
        t = y / n; d.line([(0, y), (n, y)], fill=(int(20 + 26 * t), int(28 + 34 * t), int(48 + 60 * t)))
    a, b, c, e, f, g = p(.5, .14), p(.82, .36), p(.72, .80), p(.28, .80), p(.18, .36), p(.5, .46)
    for poly, col in (((a, b, g), (150, 214, 255)), ((b, c, g), (74, 140, 226)), ((c, e, g), (44, 92, 178)), ((e, f, g), (90, 164, 240)), ((f, a, g), (206, 238, 255))): d.polygon(poly, fill=col)
    for u, v in ((a, b), (b, c), (c, e), (e, f), (f, a), (a, g), (b, g), (c, g), (e, g), (f, g)): d.line([u, v], fill=(236, 248, 255), width=int(n * .006))
    return im.resize((size, size), Image.LANCZOS)

def openstep(text):
    """The project file's own format (old-style property list), strictly enough to notice anything broken."""
    i = 0; n = len(text)
    def skip():
        nonlocal i
        while i < n:
            if text[i].isspace(): i += 1
            elif text.startswith('/*', i): i = text.index('*/', i) + 2
            elif text.startswith('//', i): i = text.index('\n', i)
            else: return
    def value():
        nonlocal i
        skip(); c = text[i]
        if c == '{':
            i += 1; r = {}
            while True:
                skip()
                if text[i] == '}': i += 1; return r
                k = value(); skip(); assert text[i] == '=', text[i - 40:i + 40]; i += 1; r[k] = value(); skip(); assert text[i] == ';', text[i - 80:i + 40]; i += 1
        if c == '(':
            i += 1; r = []
            while True:
                skip()
                if text[i] == ')': i += 1; return r
                r.append(value()); skip()
                if text[i] == ',': i += 1
        if c == '"':
            j = i + 1
            while text[j] != '"': j += 2 if text[j] == '\\' else 1
            r = text[i + 1:j]; i = j + 1; return r
        m = re.compile(r'[A-Za-z0-9_./$:\-]+').match(text, i); assert m, text[i - 40:i + 40]; i = m.end(); return m.group(0)
    r = value(); skip(); assert i == n, 'text after the end'; return r

def short_names(path):
    """Member names of a static library (the BSD form: "#1/<length>", the name before the data) without their folders; the number changed."""
    n = 0
    with open(path, 'r+b') as f:
        assert f.read(8) == b'!<arch>\n', path
        size = os.path.getsize(path); at = 8
        while at < size:
            f.seek(at); head = f.read(60); assert head[58:] == b'`\n', (path, at); length = int(head[48:58])
            if head.startswith(b'#1/'):
                room = int(head[3:16]); name = f.read(room).rstrip(b'\0')
                if b'/' in name: f.seek(at + 60); f.write(name.rsplit(b'/', 1)[1].ljust(room, b'\0')); n += 1
            at += 60 + length + length % 2
    return n

def main():
    top = os.path.abspath(sys.argv[1]); opt = lambda n, d: sys.argv[sys.argv.index(n) + 1] if n in sys.argv else d; version = opt('--xcode', '2730'); done = []
    proj = next(os.path.join(top, f) for f in os.listdir(top) if f.endswith('.xcodeproj')); pbx = proj + '/project.pbxproj'; s = open(pbx, encoding='utf-8').read(); before = openstep(s)
    s = re.sub(r'(LastSwiftUpdateCheck|LastUpgradeCheck) = \d+;', lambda m: '%s = %s;' % (m.group(1), version), s)
    def phase(m):
        b = m.group(0)
        if 'alwaysOutOfDate' not in b: b = b.replace('isa = PBXShellScriptBuildPhase;', 'isa = PBXShellScriptBuildPhase;\n\t\t\talwaysOutOfDate = 1;', 1)
        jobs = r'JOBS=$(( $(sysctl -n hw.memsize) / 2147483648 )); CORES=$(sysctl -n hw.ncpu); [ \"$JOBS\" -le \"$CORES\" ] || JOBS=$CORES\nARGS+=(--jobs=$JOBS)\n'
        old = r'\"$IL2CPP\" \"${ARGS[@]}\"\nif [ $? -ne 0 ]; then'
        if old in b: b = b.replace(old, jobs + r"\"$IL2CPP\" \"${ARGS[@]}\" 2>&1 | sed '/has no symbols/d'\nif [ ${PIPESTATUS[0]} -ne 0 ]; then"); b = b.replace('shellPath = /bin/sh;', 'shellPath = /bin/bash;'); done.append('il2cpp output filter')
        return b
    s = re.sub(r'\t\t[0-9A-F]{24} /\* [^\n]* \*/ = \{\n\t\t\tisa = PBXShellScriptBuildPhase;.*?\n\t\t\};', phase, s, flags=re.S)
    if '--more-memory' in sys.argv:
        with open(top + '/Lustre.entitlements', 'w', encoding='utf-8') as f: f.write(MORE_MEMORY)
        if 'CODE_SIGN_ENTITLEMENTS' not in s:
            s, n = re.subn(r'(\n\t*)(PRODUCT_BUNDLE_IDENTIFIER = org\.lustre\.lustre;)', r'\1CODE_SIGN_ENTITLEMENTS = Lustre.entitlements;\1\2', s); assert n, 'the app is not in the project'
    after = openstep(s); assert set(after['objects']) == set(before['objects'])
    if s != open(pbx, encoding='utf-8').read(): open(pbx, 'w', encoding='utf-8').write(s); done.append('project file')
    for d, _, fs in os.walk(proj):
        for f in fs:
            if f.endswith('.xcscheme'):
                p = os.path.join(d, f); t = open(p, encoding='utf-8').read(); u = re.sub(r'LastUpgradeVersion="\d+"', 'LastUpgradeVersion="%s"' % version, t)
                if u != t: open(p, 'w', encoding='utf-8').write(u); done.append('scheme')
    cat = next(d for d in (top + '/MainApp/Images.xcassets', top + '/Unity-iPhone/Images.xcassets') if os.path.isdir(d + '/AppIcon.appiconset')); accent = cat + '/AccentColor.colorset'; os.makedirs(accent, exist_ok=True); info = {'author': 'xcode', 'version': 1}
    json.dump({'colors': [{'idiom': 'universal', 'color': {'color-space': 'srgb', 'components': {'red': '0.290', 'green': '0.549', 'blue': '0.886', 'alpha': '1.000'}}}], 'info': info}, open(accent + '/Contents.json', 'w'), indent=2)
    if not os.path.exists(cat + '/Contents.json'): json.dump({'info': info}, open(cat + '/Contents.json', 'w'), indent=2)
    ic = cat + '/AppIcon.appiconset'; j = json.load(open(ic + '/Contents.json')); big = Image.open(opt('--icon', None)).convert('RGB') if '--icon' in sys.argv else icon()
    if not any(x['idiom'] == 'ios-marketing' for x in j['images']): j['images'].append({'filename': 'Icon-Store-1024.png', 'idiom': 'ios-marketing', 'scale': '1x', 'size': '1024x1024'})
    for x in j['images']: px = round(float(x['size'].split('x')[0]) * int(x['scale'][0])); big.resize((px, px), Image.LANCZOS).save(ic + '/' + x['filename'])
    json.dump(j, open(ic + '/Contents.json', 'w'), indent=2)
    burst = top + '/Libraries/lib_burst_generated.a'
    if os.path.exists(burst):
        n = short_names(burst); assert not short_names(burst)
        if n: done.append('%d names in the Burst library' % n)
    # read back
    a = openstep(open(pbx, encoding='utf-8').read())['objects']; scripts = [o for o in a.values() if o.get('isa') == 'PBXShellScriptBuildPhase']
    assert all(o.get('alwaysOutOfDate') == '1' or o.get('outputPaths') for o in scripts), 'a script phase without outputs'; assert any('PIPESTATUS[0]' in o['shellScript'] for o in scripts), "the il2cpp step's call was not found"; assert any('--jobs=$JOBS' in o['shellScript'] for o in scripts)
    used = {c['buildSettings'].get(k) for c in a.values() if c.get('isa') == 'XCBuildConfiguration' for k in ('ASSETCATALOG_COMPILER_APPICON_NAME', 'ASSETCATALOG_COMPILER_GLOBAL_ACCENT_COLOR_NAME')} - {None, ''}
    for u in used: assert any(os.path.isdir(cat + '/' + u + e) for e in ('.appiconset', '.colorset')), u + ' is in no catalog'
    for x in j['images']: im = Image.open(ic + '/' + x['filename']); px = round(float(x['size'].split('x')[0]) * int(x['scale'][0])); assert im.size == (px, px) and im.mode == 'RGB', x
    print('xcode_fix: %s; %d objects, %d script phases, icon %d sizes' % (', '.join(done) or 'nothing new', len(a), len(scripts), len(j['images'])))
main()
