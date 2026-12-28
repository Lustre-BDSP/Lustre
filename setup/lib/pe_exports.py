"""What a 64-bit Windows program or library exports, with the values of exported data: for comparing Lustre's own Lustre.exe
with the one Unity built (setup/stages/product.py). Windows and drivers look such exports up in the program that runs - which
Direct3D 12 it brings (D3D12SDKVersion, D3D12SDKPath), which graphics card it asks for - and say nothing when one is wrong."""
import struct

EXECUTABLE = 0x20000000             # (a section's flag: it holds code)
STRINGS = ("D3D12SDKPath",)         # exported as a pointer to text; every other export of data we know of is a 32-bit number


def exports(path):
    """name -> value: a number, a text (STRINGS), or None for a function. ValueError when it is no 64-bit PE file."""
    with open(path, "rb") as f:
        data = f.read()
    try:
        return _exports(data)
    except (struct.error, IndexError, UnicodeDecodeError) as e:
        raise ValueError("not a readable 64-bit Windows program or library: %s" % path) from e


def _exports(data):
    if data[:2] != b"MZ":
        raise IndexError("no MZ header")
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    optional = pe + 24
    if data[pe:pe + 4] != b"PE\0\0" or struct.unpack_from("<H", data, optional)[0] != 0x20B:
        raise IndexError("no PE32+ header")
    count, optional_size = struct.unpack_from("<H", data, pe + 6)[0], struct.unpack_from("<H", data, pe + 20)[0]
    base = struct.unpack_from("<Q", data, optional + 24)[0]
    sections = [struct.unpack_from("<8sIIII12xI", data, optional + optional_size + 40 * i) for i in range(count)]

    def place(rva):
        """(offset in the file, the section's flags)"""
        for _, _, start, size, offset, flags in sections:
            if start <= rva < start + size:
                return offset + rva - start, flags
        raise IndexError("address %x is in no section" % rva)

    def text(rva):
        at = place(rva)[0]
        return data[at:data.index(b"\0", at)].decode("utf-8")

    table = struct.unpack_from("<I", data, optional + 112)[0]
    if not table:
        return {}
    names, functions_at, names_at, ordinals_at = struct.unpack_from("<4I", data, place(table)[0] + 24)
    found = {}
    for i in range(names):
        name = text(struct.unpack_from("<I", data, place(names_at)[0] + 4 * i)[0])
        ordinal = struct.unpack_from("<H", data, place(ordinals_at)[0] + 2 * i)[0]
        at, flags = place(struct.unpack_from("<I", data, place(functions_at)[0] + 4 * ordinal)[0])
        if flags & EXECUTABLE:
            found[name] = None
        elif name in STRINGS:
            found[name] = text(struct.unpack_from("<Q", data, at)[0] - base)
        else:
            found[name] = struct.unpack_from("<I", data, at)[0]
    return found
