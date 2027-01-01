#!/usr/bin/env python3
"""Makes every icon and logo file from the SVG drawings beside this script (README.md there).

  python3 tools/icon/make_icon.py [--extra <folder> | --android-res <folder>]

Writes the files the repository uses:
  Assets/_Ours/Icon/icon_<size>.png          Unity's player icon (ProjectSettings names them by GUID)
  native/windows_launcher/lustre.ico         Lustre.exe's icon: run native/windows_launcher/build.sh afterwards
  docs/images/logo_for_{light,dark}.png      the picture at the top of README.md
--extra also writes what other places need: every size, Lustre.icns, the full square for iOS, the logo on several grounds.
--android-res uses the repository's existing PNGs and needs only Pillow.
The SVG rendering modes need rsvg-convert (librsvg) and Pillow. The files hold pixels only: no names, dates or tool texts.
"""
import argparse
import io
import os
import struct
import subprocess
import xml.etree.ElementTree as ET

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
UNITY_SIZES = (16, 32, 48, 64, 128, 256, 512, 1024)       # Unity's sizes for desktop players
ICO_SIZES = (16, 24, 32, 48, 64, 128, 256)
ALL_SIZES = (16, 24, 32, 48, 64, 128, 180, 256, 512, 1024)
LIGHT, DARK = "#ffffff", "#0d1117"


def render(svg, width, height=None):
    args = ["rsvg-convert", "-w", str(width)] + (["-h", str(height)] if height else [])
    out = subprocess.run(args, input=svg.encode("utf-8"), stdout=subprocess.PIPE, check=True).stdout
    return Image.open(io.BytesIO(out)).convert("RGBA")


def drawing(name):
    with open(os.path.join(HERE, name), encoding="utf-8") as f:
        return f.read()


def small(kind, size):
    """The drawing for a size: 16 and 32 pixels have their own, 24 is the 32 one made smaller."""
    return "%s%s.svg" % (kind, "_16" if size <= 16 else "_32" if size <= 32 else "")


def icon(size):
    return render(drawing(small("icon", size)), size)


def square(size):
    return render(drawing(small("icon_square", size)), size).convert("RGB")


def mac(size):
    """The square with the corners cut. Large sizes keep macOS' margin (824 of 1024), 16 and 32 fill the frame."""
    svg = drawing(small("icon_square", size))
    box = int(svg.split('viewBox="0 0 ', 1)[1].split(" ", 1)[0])
    x, w = (0, 1024) if size <= 32 else (100, 824)
    inner = svg.replace("<svg ", '<svg x="%d" y="%d" width="%d" height="%d" ' % (x, x, w, w), 1)
    assert 'viewBox="0 0 %d %d"' % (box, box) in inner
    return render('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1024 1024"><defs><clipPath id="tile">'
                  '<rect x="%d" y="%d" width="%d" height="%d" rx="%g"/></clipPath></defs><g clip-path="url(#tile)">%s</g></svg>'
                  % (x, x, w, w, w * .225, inner), size)


def on(ground, picture):
    out = Image.new("RGBA", picture.size, ground)
    out.alpha_composite(picture)
    return out.convert("RGB")


def png(picture):
    """PNG bytes with the picture and nothing else."""
    clean = Image.frombytes(picture.mode, picture.size, picture.tobytes())
    out = io.BytesIO()
    clean.save(out, "PNG", optimize=True)
    return out.getvalue()


def bitmap(picture):
    """An icon image as Windows' own bitmap (BGRA, bottom row first, then an empty mask)."""
    w, h = picture.size
    rows = [picture.crop((0, y, w, y + 1)).tobytes("raw", "BGRA") for y in reversed(range(h))]
    return struct.pack("<IiiHHIIiiII", 40, w, 2 * h, 1, 32, 0, 0, 0, 0, 0, 0) + b"".join(rows) + bytes((w + 31) // 32 * 4 * h)


def ico(pictures):
    """A .ico: bitmaps up to 64 pixels (every loader reads them), PNG above."""
    images = [bitmap(p) if p.width <= 64 else png(p) for p in pictures]
    head, at = struct.pack("<HHH", 0, 1, len(images)), 6 + 16 * len(images)
    for p, data in zip(pictures, images):
        head += struct.pack("<BBBBHHII", p.width % 256, p.height % 256, 0, 0, 1, 32, len(data), at)
        at += len(data)
    return head + b"".join(images)


def runs(data):
    """The run lengths of .icns' 24-bit images: 0-127 = that many + 1 bytes follow, 128-255 = the next byte that many - 125 times."""
    out, plain, i = bytearray(), bytearray(), 0

    def flush():
        while plain:
            out.append(len(plain[:128]) - 1)
            out.extend(plain[:128])
            del plain[:128]
    while i < len(data):
        n = 1
        while n < 130 and i + n < len(data) and data[i + n] == data[i]:
            n += 1
        if n >= 3:
            flush()
            out += bytes((n + 125, data[i]))
        else:
            plain += data[i:i + n]
        i += n
    flush()
    return bytes(out)


def icns(picture_of):
    """A .icns: 16 and 32 as 24-bit colour and mask (every macOS reads them), the rest as PNG, with the Retina doubles."""
    parts = []
    for colour, mask, size in ((b"is32", b"s8mk", 16), (b"il32", b"l8mk", 32)):
        r, g, b, a = picture_of(size).split()
        parts += [(colour, b"".join(runs(c.tobytes()) for c in (r, g, b))), (mask, a.tobytes())]
    for kind, size in ((b"ic11", 32), (b"ic12", 64), (b"ic07", 128), (b"ic13", 256), (b"ic08", 256), (b"ic14", 512), (b"ic09", 512), (b"ic10", 1024)):
        parts.append((kind, png(picture_of(size))))
    body = b"".join(kind + struct.pack(">I", 8 + len(data)) + data for kind, data in parts)
    return b"icns" + struct.pack(">I", 8 + len(body)) + body


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(data)


def repository():
    for size in UNITY_SIZES:
        write(os.path.join(ROOT, "Assets", "_Ours", "Icon", "icon_%d.png" % size), png(icon(size)))
    write(os.path.join(ROOT, "native", "windows_launcher", "lustre.ico"), ico([icon(s) for s in ICO_SIZES]))
    write(os.path.join(ROOT, "native", "mac_app", "Lustre.icns"), icns(mac))
    for ground in ("light", "dark"):
        write(os.path.join(ROOT, "docs", "images", "logo_for_%s.png" % ground), png(render(drawing("logo_wide_for_%s.svg" % ground), 1200)))


def extra(folder):
    for size in ALL_SIZES:
        write(os.path.join(folder, "icon", "icon_%d.png" % size), png(icon(size)))
        write(os.path.join(folder, "icon_square", "square_%d.png" % size), png(square(size)))
        write(os.path.join(folder, "icon_mac", "mac_%d.png" % size), png(mac(size)))
    write(os.path.join(folder, "lustre.ico"), ico([icon(s) for s in ICO_SIZES]))
    for size in (256, 512, 1024):
        logo = render(drawing("logo.svg"), size)
        for name, picture in (("transparent", logo), ("light", on(LIGHT, logo)), ("dark", on(DARK, logo))):
            write(os.path.join(folder, "logo", "logo_%s_%d.png" % (name, size)), png(picture))
    for ground, colour in (("light", LIGHT), ("dark", DARK)):
        wide = render(drawing("logo_wide_for_%s.svg" % ground), 2400)
        write(os.path.join(folder, "logo", "logo_wide_transparent_for_%s.png" % ground), png(wide))
        write(os.path.join(folder, "logo", "logo_wide_%s.png" % ground), png(on(colour, wide)))


ANDROID_DENSITIES = (("ldpi", 36, 81), ("mdpi", 48, 108), ("hdpi", 72, 162),
                     ("xhdpi", 96, 216), ("xxhdpi", 144, 324), ("xxxhdpi", 192, 432))
ANDROID_NS = "http://schemas.android.com/apk/res/android"


def android_resources(res):
    """Write legacy and adaptive Android launcher resources using the original Lustre artwork."""
    with Image.open(os.path.join(ROOT, "Assets", "_Ours", "Icon", "icon_1024.png")) as source:
        drop = source.convert("RGBA")
    drop = drop.crop(drop.getchannel("A").getbbox())
    with Image.open(os.path.join(ROOT, "native", "ios_app", "icon_1024.png")) as source:
        square_tile = source.convert("RGBA")
    circle = Image.new("L", square_tile.size)
    ImageDraw.Draw(circle).ellipse((0, 0, circle.width - 1, circle.height - 1), fill=255)
    round_tile = square_tile.copy()
    round_tile.putalpha(circle)

    for density, legacy, layer in ANDROID_DENSITIES:
        for name, tile in (("lustre_launcher", square_tile), ("lustre_launcher_round", round_tile)):
            image = tile.resize((legacy, legacy), Image.Resampling.LANCZOS)
            write(os.path.join(res, "mipmap-" + density, name + ".png"), png(image))

        # The original drop fits inside Android's 66 dp circular safe zone at 60 dp tall.
        height = round(layer * 60 / 108)
        symbol = drop.resize((round(height * drop.width / drop.height), height), Image.Resampling.LANCZOS)
        foreground = Image.new("RGBA", (layer, layer))
        foreground.alpha_composite(symbol, ((layer - symbol.width) // 2, (layer - height) // 2))
        write(os.path.join(res, "drawable-" + density, "lustre_launcher_foreground.png"), png(foreground))

    ground = ET.fromstring(drawing("icon_square.svg")).find(".//{http://www.w3.org/2000/svg}linearGradient[@id='ground']")
    start, end = [stop.attrib["stop-color"] for stop in ground]

    def resource(folder, name, xml):
        write(os.path.join(res, folder, name + ".xml"), (xml + "\n").encode("utf-8"))

    resource("drawable", "lustre_launcher_background",
             f'<shape xmlns:android="{ANDROID_NS}">\n'
             f'    <gradient android:angle="315" android:startColor="{start}" android:endColor="{end}"/>\n'
             '</shape>')
    for version in (26, 33):
        monochrome = ('    <monochrome android:drawable="@drawable/lustre_launcher_foreground"/>\n'
                      if version == 33 else "")
        for name in ("lustre_launcher", "lustre_launcher_round"):
            resource("mipmap-anydpi-v" + str(version), name,
                     f'<adaptive-icon xmlns:android="{ANDROID_NS}">\n'
                     '    <background android:drawable="@drawable/lustre_launcher_background"/>\n'
                     '    <foreground android:drawable="@drawable/lustre_launcher_foreground"/>\n'
                     + monochrome + '</adaptive-icon>')


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    modes = ap.add_mutually_exclusive_group()
    modes.add_argument("--extra", metavar="FOLDER", help="also write every size, the iOS square and the logo files there")
    modes.add_argument("--android-res", metavar="FOLDER", help="only write the Android launcher resources here")
    args = ap.parse_args()
    if args.android_res:
        android_resources(args.android_res)
    else:
        repository()
        if args.extra:
            extra(args.extra)
