"""Ad-hoc code signature of a macOS app, without a Mac: the last step of a Mac build made on Linux or Windows.

Apple silicon runs only signed code; an ad-hoc signature (no certificate) is enough to run it. Unity signs the app it builds, but the
steps after it (first-run marker, edit layer, converter packs, licences) add files, and a downloaded app whose seal does not match its
files is reported as damaged ("Open Anyway" is offered only for an app whose signature holds). So is one with a library that holds
another kind of signature than a library's: one taken out of a framework still says it has an Info.plist and sealed resources beside
it. sign_app() signs every library again (its Apple silicon code only, without the build folder's path as its name), also the ones that come
with Unity's certificate: a signature by somebody with a certificate but without Apple's ticket, inside an app signed by nobody, is not
one macOS lets through. Then it writes the seal (_CodeSignature/CodeResources) and the main program's signature.
Formats: Apple's published cs_blobs.h and the CodeResources rules Unity's own signer writes. No hardened runtime, no entitlements: .NET may
compile code at run time only without the one or with the other. This is not notarisation: macOS still asks about a downloaded app.
"""
import hashlib
import os
import plistlib
import struct

LC_SEGMENT_64, LC_CODE_SIGNATURE, LC_ID_DYLIB = 0x19, 0x1D, 0x0D
MACHO, FAT = b"\xcf\xfa\xed\xfe", b"\xca\xfe\xba\xbe"
PAGE, ADHOC, SHA256 = 4096, 2, 2
ARM64 = 0x0100000C
REQUIREMENTS = struct.pack(">III", 0xFADE0C01, 12, 0)             # no requirements
WRAPPER = struct.pack(">II", 0xFADE0B01, 8)                       # no certificate
CODE_FOLDERS = ("Frameworks", "SharedFrameworks", "PlugIns", "Plug-ins", "XPCServices", "Helpers", "MacOS")
RULES = {"^Resources/": True, "^Resources/.*\\.lproj/": {"optional": True, "weight": 1000.0},
         "^Resources/.*\\.lproj/locversion.plist$": {"omit": True, "weight": 1100.0}, "^Resources/Base\\.lproj/": {"weight": 1010.0},
         "^version.plist$": True}
RULES2 = {".*\\.dSYM($|/)": {"weight": 11.0}, "^(.*/)?\\.DS_Store$": {"omit": True, "weight": 2000.0},
          "^(Frameworks|SharedFrameworks|PlugIns|Plug-ins|XPCServices|Helpers|MacOS|Library/(Automator|Spotlight|LoginItems))/":
              {"nested": True, "weight": 10.0},
          "^.*": True, "^Info\\.plist$": {"omit": True, "weight": 20.0}, "^PkgInfo$": {"omit": True, "weight": 20.0},
          "^Resources/": {"weight": 20.0}, "^Resources/.*\\.lproj/": {"optional": True, "weight": 1000.0},
          "^Resources/.*\\.lproj/locversion.plist$": {"omit": True, "weight": 1100.0}, "^Resources/Base\\.lproj/": {"weight": 1010.0},
          "^[^/]+$": {"nested": True, "weight": 10.0}, "^embedded\\.provisionprofile$": {"weight": 20.0}, "^version\\.plist$": {"weight": 20.0}}


class SignError(Exception):
    pass


def commands(data, base=0):
    """(offset, command, size) of every load command of the 64-bit Mach-O at `base`."""
    if data[base:base + 4] != MACHO:
        raise SignError("not a 64-bit Mach-O file")
    count = struct.unpack_from("<I", data, base + 16)[0]
    at = base + 32
    for _ in range(count):
        cmd, size = struct.unpack_from("<II", data, at)
        yield at, cmd, size
        at += size


def arm64_slice(data):
    """(offset, size) of the Apple silicon code in a Mach-O file, thin or universal; None when it has none."""
    if data[:4] == MACHO:
        return (0, len(data)) if struct.unpack_from("<I", data, 4)[0] == ARM64 else None
    if data[:4] == FAT:
        for i in range(struct.unpack_from(">I", data, 4)[0]):
            cpu, _, offset, size, _ = struct.unpack_from(">IIIII", data, 8 + 20 * i)
            if cpu == ARM64:
                return offset, size
    return None


def code_hashes(data):
    """The cdhashes (hex) of a signed Mach-O file: one per slice, by which the seal names nested code."""
    if data[:4] == FAT:
        slices = [struct.unpack_from(">IIIII", data, 8 + 20 * i)[2] for i in range(struct.unpack_from(">I", data, 4)[0])]
    else:
        slices = [0]
    out = []
    for base in slices:
        for at, cmd, _ in commands(data, base):
            if cmd != LC_CODE_SIGNATURE:
                continue
            blob = base + struct.unpack_from("<I", data, at + 8)[0]
            best = None
            for i in range(struct.unpack_from(">I", data, blob + 8)[0]):
                slot, offset = struct.unpack_from(">II", data, blob + 12 + 8 * i)
                if slot == 0 or 0x1000 <= slot < 0x1005:           # (the directory, or a second one with a newer hash)
                    d = blob + offset
                    length, kind = struct.unpack_from(">I", data, d + 4)[0], data[d + 37]
                    if best is None or kind > best[0]:
                        best = (kind, d, length)
            if best is None:
                raise SignError("a signature without a code directory")
            kind, d, length = best
            digest = {1: hashlib.sha1, 2: hashlib.sha256, 3: hashlib.sha256, 4: hashlib.sha384}[kind](data[d:d + length]).digest()
            out.append(digest[:20].hex())
    if len(out) != len(slices):
        raise SignError("unsigned code")
    return out


def signature(data, base=0):
    """(offset of the signature, code directory, the CMS part's size) of the signed 64-bit Mach-O at `base`; None when unsigned."""
    at = next((a for a, c, _ in commands(data, base) if c == LC_CODE_SIGNATURE), None)
    if at is None:
        return None
    start = struct.unpack_from("<I", data, at + 8)[0]
    blob = base + start
    slots = dict(struct.unpack_from(">II", data, blob + 12 + 8 * i) for i in range(struct.unpack_from(">I", data, blob + 8)[0]))
    if 0 not in slots:                                               # (room for a signature, and none in it)
        return None
    d = blob + slots[0]
    cms = struct.unpack_from(">I", data, blob + slots[0x10000] + 4)[0] if 0x10000 in slots else 0
    return start, bytes(data[d:d + struct.unpack_from(">I", data, d + 4)[0]]), cms


def special_slot(directory, n):
    """Hash -n of a code directory (1: Info.plist, 3: the sealed resources); None when it holds none."""
    hashes, _, count = struct.unpack_from(">3I", directory, 16)
    size = directory[36]
    value = directory[hashes - n * size:hashes - (n - 1) * size] if n <= count else b""
    return value if any(value) else None


def library_problems(data):
    """What macOS would find wrong with a library's own signature: every slice's pages, and promises only a bundle can keep."""
    out = []
    slices = ([struct.unpack_from(">IIIII", data, 8 + 20 * i)[2:4] for i in range(struct.unpack_from(">I", data, 4)[0])]
              if data[:4] == FAT else [(0, len(data))])
    for base, size in slices:
        found = signature(data, base)
        if found is None:
            out.append("not signed")
            continue
        start, d, certificate = found
        if certificate > len(WRAPPER):
            out.append("signed with a certificate, which does not belong into an ad-hoc signed app")
        hashes, _, _, pages, limit = struct.unpack_from(">5I", d, 16)
        length, page = d[36], 1 << d[39]
        make = {1: hashlib.sha1, 2: hashlib.sha256, 3: hashlib.sha256, 4: hashlib.sha384}[d[37]]
        if limit != start or pages != (start + page - 1) // page or any(
                d[hashes + i * length:hashes + (i + 1) * length] != make(data[base + i * page:base + min(limit, (i + 1) * page)]).digest()[:length]
                for i in range(pages)):
            out.append("its pages do not match its signature")
        link = next(struct.unpack_from("<QQ", data, a + 40) for a, c, _ in commands(data, base)
                    if c == LC_SEGMENT_64 and bytes(data[a + 8:a + 24]).rstrip(b"\0") == b"__LINKEDIT")
        if sum(link) != size:
            out.append("bytes after its signature")
        if special_slot(d, 3) or (special_slot(d, 1) and b"__info_plist" not in data[base:base + 0x4000]):
            out.append("signed as part of a framework (its Info.plist and sealed resources are not here)")
    return out


def neutral_name(data, name):
    """A library whose own name (LC_ID_DYLIB) is a folder of the machine that built it, named @rpath/<name> instead."""
    data = bytearray(data)
    for at, cmd, size in commands(data):
        if cmd == LC_ID_DYLIB:
            offset = struct.unpack_from("<I", data, at + 8)[0]
            old = bytes(data[at + offset:at + size]).split(b"\0")[0]
            new = b"@rpath/" + name.encode("utf-8")
            if not old.startswith(b"@") and len(new) < size - offset:
                data[at + offset:at + size] = new.ljust(size - offset, b"\0")
    return bytes(data)


def signed_library(data, name):
    """A library or plug-in (its bytes, its file name) signed ad hoc for a place of its own in an app. One without Apple silicon code stays as
    it is."""
    part = arm64_slice(data)
    if part is None:
        return data
    code = data[part[0]:part[0] + part[1]]
    if signature(code) is None:
        raise SignError("%s: unsigned code" % name)
    return sign_code(neutral_name(code, name), os.path.splitext(name)[0])


def sign_library(path):
    """signed_library in place. Returns whether the file changed."""
    with open(path, "rb") as f:
        data = f.read()
    new = signed_library(data, os.path.basename(path))
    if new != data:
        replace(path, new)
    return new != data


def replace(path, data):
    mode = os.stat(path).st_mode
    with open(path + ".new", "wb") as f:                          # (a new file: macOS remembers a changed one by its old signature)
        f.write(data)
    os.chmod(path + ".new", mode | 0o755)
    os.replace(path + ".new", path)


def requirement(hashes):
    return " or ".join('cdhash H"%s"' % h for h in hashes)


def seal(contents, program):
    """The CodeResources plist of an app's Contents folder; program: the main program's path in it (not listed)."""
    files, files2 = {}, {}
    for root, dirs, names in os.walk(contents):
        dirs.sort()
        links = [d for d in dirs if os.path.islink(os.path.join(root, d))]
        for name in sorted(names + links):
            path = os.path.join(root, name)
            rel = os.path.relpath(path, contents).replace(os.sep, "/")
            if rel.startswith("_CodeSignature/") or rel in ("Info.plist", "PkgInfo", program) or name == ".DS_Store":
                continue
            if os.path.islink(path):
                files2[rel] = {"symlink": os.readlink(path)}
                continue
            with open(path, "rb") as f:
                data = f.read()
            if rel.split("/")[0] in CODE_FOLDERS and data[:4] in (MACHO, FAT):
                try:
                    hashes = code_hashes(data)
                except SignError as e:
                    raise SignError("%s: %s" % (rel, e))
                files2[rel] = {"cdhash": bytes.fromhex(hashes[0]), "requirement": requirement(hashes)}
                continue
            files2[rel] = {"hash2": hashlib.sha256(data).digest()}
            if rel.startswith("Resources/"):
                files[rel] = hashlib.sha1(data).digest()          # (the older list, for older systems)
    return plistlib.dumps({"files": files, "files2": files2, "rules": RULES, "rules2": RULES2}, sort_keys=False)


def sign_program(data, identifier, info, resources):
    """The main program (a signed or linker-signed arm64 Mach-O) with a new ad-hoc signature over it, its Info.plist and the seal."""
    return sign_code(data, identifier, (resources, info))


def sign_code(data, identifier, bundle=None):
    """A signed or linker-signed arm64 Mach-O with a new ad-hoc signature; bundle: (the seal, Info.plist) of the app whose main
    program it is, None for a library."""
    data = bytearray(data)
    main = struct.unpack_from("<I", data, 12)[0] == 2              # (MH_EXECUTE: the app's program, or a helper program in it)
    found, linkedit, text = None, None, None
    for at, cmd, _ in commands(data):
        if cmd == LC_CODE_SIGNATURE:
            found = at
        elif cmd == LC_SEGMENT_64:
            name = bytes(data[at + 8:at + 24]).rstrip(b"\0")
            if name == b"__LINKEDIT":
                linkedit = at
            elif name == b"__TEXT":
                text = at
    if found is None or linkedit is None or text is None:
        raise SignError("no signature to replace")
    start = struct.unpack_from("<I", data, found + 8)[0]
    del data[start:]
    pages = (start + PAGE - 1) // PAGE
    name = identifier.encode("utf-8") + b"\0"
    wanted = hashlib.sha256(REQUIREMENTS).digest()
    special = [hashlib.sha256(bundle[0]).digest(), wanted, hashlib.sha256(bundle[1]).digest()] if bundle else [wanted, bytes(32)]    # slots (-3,) -2, -1
    header = 88
    hashes_at = header + len(name) + 32 * len(special)
    directory_size = hashes_at + 32 * pages
    total = 12 + 8 * 3 + directory_size + len(REQUIREMENTS) + len(WRAPPER)
    size = (total + 15) // 16 * 16
    fileoff = struct.unpack_from("<Q", data, linkedit + 40)[0]
    struct.pack_into("<I", data, found + 12, size)
    struct.pack_into("<Q", data, linkedit + 48, start + size - fileoff)                             # __LINKEDIT's file size
    struct.pack_into("<Q", data, linkedit + 32, (start + size - fileoff + 0x3FFF) // 0x4000 * 0x4000)     # and memory size
    text_offset, text_size = struct.unpack_from("<QQ", data, text + 40)
    directory = struct.pack(">9I4BII", 0xFADE0C02, directory_size, 0x20400, ADHOC, hashes_at, header, len(special), pages, start,
                            32, SHA256, 0, 12, 0, 0)
    directory += struct.pack(">I", 0) + struct.pack(">I", 0) + struct.pack(">Q", 0)                 # team, spare, 64-bit limit
    directory += struct.pack(">QQQ", text_offset, text_size, 1 if main else 0)                      # (1: a program, not a library)
    if len(directory) != header:
        raise SignError("internal: code directory header of %d bytes" % len(directory))
    directory += name + b"".join(special)
    directory += b"".join(hashlib.sha256(data[i:i + PAGE]).digest() for i in range(0, start, PAGE))
    offset = 12 + 8 * 3
    index = b""
    for slot, blob in ((0, directory), (2, REQUIREMENTS), (0x10000, WRAPPER)):
        index += struct.pack(">II", slot, offset)
        offset += len(blob)
    signature = struct.pack(">III", 0xFADE0CC0, total, 3) + index + directory + REQUIREMENTS + WRAPPER
    return bytes(data) + signature + b"\0" * (size - total)


def libraries(contents, program):
    """Every Mach-O file of an app besides its main program."""
    out = []
    for root, dirs, names in os.walk(contents):
        dirs.sort()
        for name in sorted(names):
            path = os.path.join(root, name)
            if os.path.islink(path) or os.path.relpath(path, contents).replace(os.sep, "/") == program:
                continue
            with open(path, "rb") as f:
                if f.read(4) in (MACHO, FAT):
                    out.append(path)
    return out


def sign_app(app):
    """Seals and signs <app> (a .app folder) in place. Returns the number of files in the seal."""
    contents = os.path.join(app, "Contents")
    with open(os.path.join(contents, "Info.plist"), "rb") as f:
        info = f.read()
    plist = plistlib.loads(info)
    program = "MacOS/" + plist["CFBundleExecutable"]
    for path in libraries(contents, program):
        sign_library(path)
    resources = seal(contents, program)
    path = os.path.join(contents, *program.split("/"))
    with open(path, "rb") as f:
        signed = sign_program(f.read(), plist["CFBundleIdentifier"], info, resources)
    os.makedirs(os.path.join(contents, "_CodeSignature"), exist_ok=True)
    with open(os.path.join(contents, "_CodeSignature", "CodeResources"), "wb") as f:
        f.write(resources)
    replace(path, signed)
    return len(plistlib.loads(resources)["files2"])


def check_app(app):
    """What is wrong with an app's ad-hoc signature, as macOS would find it: [] when nothing is."""
    contents = os.path.join(app, "Contents")
    problems = []
    with open(os.path.join(contents, "Info.plist"), "rb") as f:
        info = f.read()
    program = "MacOS/" + plistlib.loads(info)["CFBundleExecutable"]
    with open(os.path.join(contents, "_CodeSignature", "CodeResources"), "rb") as f:
        resources = f.read()
    listed, now = plistlib.loads(resources)["files2"], plistlib.loads(seal(contents, program))["files2"]
    problems += ["not in the seal: " + n for n in sorted(set(now) - set(listed))]
    problems += ["sealed but missing: " + n for n in sorted(set(listed) - set(now))]
    problems += ["changed: " + n for n in sorted(set(now) & set(listed)) if now[n] != listed[n]]
    for path in libraries(contents, program):
        with open(path, "rb") as f:
            problems += ["%s: %s" % (os.path.relpath(path, contents), x) for x in library_problems(f.read())]
    with open(os.path.join(contents, *program.split("/")), "rb") as f:
        data = f.read()
    at = next((a for a, c, _ in commands(data) if c == LC_CODE_SIGNATURE), None)
    if at is None:
        return problems + ["the main program is not signed"]
    start = struct.unpack_from("<I", data, at + 8)[0]
    slots = {s: start + o for s, o in (struct.unpack_from(">II", data, start + 12 + 8 * i) for i in range(struct.unpack_from(">I", data, start + 8)[0]))}
    d = slots[0]
    hashes, _, special, pages, limit = struct.unpack_from(">5I", data, d + 16)
    slot = lambda n: data[d + hashes + 32 * n:d + hashes + 32 * n + 32]
    if limit != start or pages != (start + PAGE - 1) // PAGE or any(slot(i) != hashlib.sha256(data[i * PAGE:min(limit, (i + 1) * PAGE)]).digest() for i in range(pages)):
        problems.append("the main program's pages do not match its signature")
    if special < 3 or slot(-1) != hashlib.sha256(info).digest():
        problems.append("Info.plist is not the signed one")
    if special < 3 or slot(-3) != hashlib.sha256(resources).digest():
        problems.append("the seal is not the signed one")
    return problems
