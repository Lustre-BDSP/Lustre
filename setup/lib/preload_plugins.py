"""Adds native plugins to a built player's BuildSettings.preloadedPlugins (Lustre_Data/globalgamemanagers).

Unity 6.7's players load the plugins named there at start-up, before the graphics device exists (BuildSettings ->
FindAndLoadUnityPlugin + PluginsSetGraphicsDevice) - the only way a plugin can catch Vulkan's initialisation
(IUnityGraphicsVulkanV2::AddInterceptInitialization). The editor does not always fill the list for Linux builds for a plugin
set to "Load on startup" (6000.7.0b9: the subset players had none, the full player had it), so the build makes sure here. The
file is patched in place, byte for byte: the names are inserted into the BuildSettings object and the offsets of the objects
after it (and the file size) moved along; UnityPy only reads it (its writer does not reproduce the file).

usage: preload_plugins.py <globalgamemanagers> <plugin name> [...]     (name as for DllImport: lustre_fsr4 for liblustre_fsr4.so / lustre_fsr4.dll)
"""
import os
import shutil
import struct
import sys
import tempfile

import UnityPy


def patch(path, names):
    data = bytearray(open(path, "rb").read())
    env = UnityPy.load(bytes(data))
    sf = env.file
    if sf.header.version < 22:
        raise SystemExit("preload_plugins: serialized file version %d not handled" % sf.header.version)
    objs = sorted(sf.objects.values(), key=lambda o: o.byte_start)
    bs = [o for o in objs if o.type.name == "BuildSettings"]
    if len(bs) != 1:
        raise SystemExit("preload_plugins: no BuildSettings in " + path)
    bs = bs[0]
    data_offset = sf.header.data_offset
    b = bytes(data[bs.byte_start:bs.byte_start + bs.byte_size])
    # m_Scenes (string array), then preloadedPlugins (string array)
    n, = struct.unpack_from("<i", b, 0)
    off = 4
    for _ in range(n):
        l, = struct.unpack_from("<i", b, off)
        off = (off + 4 + l + 3) & ~3
    count, = struct.unpack_from("<i", b, off)
    old = []
    p = off + 4
    for _ in range(count):
        l, = struct.unpack_from("<i", b, p)
        old.append(b[p + 4:p + 4 + l].decode())
        p = (p + 4 + l + 3) & ~3
    # (a name with or without "lib" is the same library to the player: listed once - the editor itself lists the plugin in some
    # builds, as "liblustre_fsr4")
    def norm(x):
        return x[3:] if x.startswith("lib") else x
    want = []
    for x in old + list(names):
        if norm(x) not in [norm(w) for w in want]:
            want.append(x)
    if want == old:
        print("preload_plugins: already listed: " + ", ".join(old))
        return
    blob = struct.pack("<i", len(want))
    for x in want:
        e = x.encode()
        blob += struct.pack("<i", len(e)) + e + b"\0" * ((-len(e)) % 4)
    grow = len(blob) - (p - off)
    pad = (-grow) % 16              # keep the following objects on their alignment
    newb = b[:off] + blob + b[p:] + b"\0" * pad
    grow += pad
    start = bs.byte_start
    # the object table (metadata, before data_offset): entries are path id (int64, 4-aligned in the table), byteStart
    # (uint64, relative to data_offset), byteSize (uint32), type id (int32)
    meta = data[:data_offset]
    def entry_pos(o):
        key = struct.pack("<qQ", o.path_id, o.byte_start - data_offset)
        i = meta.find(key)
        if i < 0 or meta.find(key, i + 1) >= 0:
            raise SystemExit("preload_plugins: object table entry of %d not found once" % o.path_id)
        return i
    for o in objs:
        i = entry_pos(o)
        if o is bs:
            struct.pack_into("<I", data, i + 16, len(newb))
        elif o.byte_start > start:
            struct.pack_into("<Q", data, i + 8, o.byte_start - data_offset + grow)
    data[start:start + bs.byte_size] = newb
    # header (big endian, version >= 22): u32 metadata size, u32 file size (legacy), u32 version, u32 data offset, u8 endian,
    # 3 reserved, then u32 metadata size, u64 file size, u64 data offset
    new_size = len(data)
    struct.pack_into(">Q", data, 24, new_size)
    # written beside it and checked whole before it replaces the player's file: a failed write keeps the original
    handle = tempfile.NamedTemporaryFile(dir=os.path.dirname(os.path.abspath(path)), prefix=".preload_plugins.", delete=False)
    try:
        with handle:
            handle.write(bytes(data))
            handle.flush()
            os.fsync(handle.fileno())
        with open(handle.name, "rb") as stream:
            written = stream.read()
        if written != bytes(data) or UnityPy.load(written).file.header.file_size != new_size:
            raise SystemExit("preload_plugins: the patched file did not read back; " + path + " is unchanged")
        shutil.copymode(path, handle.name)
        os.replace(handle.name, path)
    finally:
        if os.path.exists(handle.name):
            os.unlink(handle.name)
    print("preload_plugins: preloaded " + ", ".join(want))


if __name__ == "__main__":
    if len(sys.argv) < 3:
        raise SystemExit(__doc__)
    patch(sys.argv[1], sys.argv[2:])
