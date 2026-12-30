#!/usr/bin/env python3
"""The menus' symbols (PcMenuGlyphs.cs), drawn here as SVG paths on a 24 x 24 grid: own drawings, nothing of a game's.
Writes them as outlines the player fills itself, sharp at any size.

    python3 -I tools/icon/menu_glyphs.py            writes Assets/Scripts/_Ours/PcPlatform/PcMenuGlyphs.cs
"""
import math
import pathlib
import re

PATHS = {
    'grass': 'M4 20c1-7 3-10 5-13 0 5 0 8-1 13zM10 20c0-8 2-13 5-17 1 6-1 12-2 17zM15 20c1-5 3-8 6-10 0 4-2 7-3 10z',
    'vs': 'M3 5h4l3 9 3-9h4l-5 14H8zM18 10h4v2h-4v2h4v5h-6v-2h4v-1h-4v-6z',
    'rival': 'M8 3a4 4 0 1 1 0 8 4 4 0 0 1 0-8zM2 21c0-6 3-9 6-9s6 3 6 9zM17 3l1.6 4H23l-3.5 2.6L21 14l-4-2.6L13.500 14z',
    'badge': 'M12 2l8 4v8l-8 8-8-8V6zM12 7l-4 5 4 5 4-5z',
    'elite': 'M12 2l3 7h7l-5.500 4.500L18.500 21 12 16.500 5.500 21l2-7.500L2 9h7z',
    'crown': 'M2 7l5 5 5-8 5 8 5-5-2 13H4z',
    'g': 'M12 2a10 10 0 1 0 10 10h-9v4h4a6 6 0 1 1-1-8l3-3a10 10 0 0 0-7-3z',
    'boss': 'M13 1L4 14h6l-2 9 11-14h-7z',
    'leg': 'M12 2c2 5 5 8 10 10-5 2-8 5-10 10-2-5-5-8-10-10 5-2 8-5 10-10z',
    'cup': 'M6 3h12v3h4c0 5-2 7-5 7-1 2-2 3-3 3v3h4v3H6v-3h4v-3c-1 0-2-1-3-3-3 0-5-2-5-7h4z',
    'town': 'M12 2l10 9h-3v10h-5v-6h-4v6H5V11H2z',
    'route': 'M11 1h2v2h6l3 3-3 3h-6v2h3v6h-3v6h-2v-6H5l-3-3 3-3h6V9H8V3h3z',
    'cave': 'M2 21L9 5l4 6 3-4 6 14h-7c0-4-1-6-3-6s-3 2-3 6z',
    'build': 'M4 2h16v20h-6v-5h-4v5H4zM7 5v3h3V5zM14 5v3h3V5zM7 11v3h3v-3zM14 11v3h3v-3z',
    'pc': 'M9 3h6v6h6v6h-6v6H9v-6H3V9h6z',
    'bike': 'M6 11a5 5 0 1 0 .1 0zM18 11a5 5 0 1 0 .1 0zM9 5h5l5 11h-2.500L14 10H9.500L7 16H5l4-8z',
    'title': 'M3 4h18v13H3zM10 7v7l6-3.500zM7 19h10v2H7z',
    'note': 'M9 4l12-2v14a3.500 3 0 1 1-2.500-2.800V7L11.500 8.300V19A3.500 3 0 1 1 9 16.200z',
    'folder': 'M2 5h7l2 2h11v13H2z',
    'down': 'M10 2h4v9h5l-7 8-7-8h5zM3 20h18v2.500H3z',
    'gear': 'M10 2h4l.6 3 2.600 1.500 3-1 2 3.500-2.300 2v3l2.300 2-2 3.500-3-1L14.600 19l-.6 3h-4l-.6-3-2.600-1.500-3 1-2-3.500 2.300-2v-3L1.800 9l2-3.500 3 1L9.400 5zM12 8.500a3.500 3.500 0 1 0 .1 0z',
    'next': 'M4 4l10 8-10 8zM15 4h4v16h-4z',
    'game': 'M7 6h10a6 6 0 0 1 6 7l-1 5c-1 3-4 3-5 1l-2-3H9l-2 3c-1 2-4 2-5-1l-1-5a6 6 0 0 1 6-7zM6 9v2H4v2h2v2h2v-2h2v-2H8V9zM16 9.500a1.500 1.500 0 1 0 .1 0zM18.500 12a1.500 1.500 0 1 0 .1 0z',
    'puzzle': 'M4 7h4.500C7 4 9 2 11 2s4 2 2.500 5H18v4.500c3-1.500 5 .5 5 2.500s-2 4-5 2.500V22h-5c1.500-3-.5-4.500-2-4.500S7.500 19 9 22H4z',
    'person': 'M12 2a5 5 0 1 0 .1 0zM3 22c0-7 4-9 9-9s9 2 9 9z',
    'people': 'M8 4a4 4 0 1 0 .1 0zM1 21c0-6 3-8 7-8s7 2 7 8zM17 5a3.500 3.500 0 1 0 .1 0zM16.500 21c0-3-.5-5-2-7 5-1.500 8.500 1 8.500 7z',
    'up': 'M12 2l8 9h-5v8H9v-8H4zM4 20.500h16V23H4z',
    'turn': 'M11 4V0L4 6l7 6V8a5 5 0 1 1-6 7H1a9 9 0 1 0 10-11z',
    'power': 'M10.500 2h3v10h-3zM7 5l1.500 2.500a6.500 6.500 0 1 0 7 0L17 5a9.500 9.500 0 1 1-10 0z',
    'antenna': 'M10.700 11h2.600l3 11h-3l-.7-3h-1.200l-.7 3h-3zM12 5.500a2.500 2.500 0 1 0 .1 0zM6 2.500A9 9 0 0 0 6 14l1.800-1.500a6.500 6.500 0 0 1 0-8.500zM18 2.500a9 9 0 0 1 0 11.500l-1.800-1.500a6.500 6.500 0 0 0 0-8.500z',
    'door': 'M10 2h11v20H10v-6h2.500v3.500h6v-15h-6V8H10zM2 10.500h8V7l6 5-6 5v-3.500H2z',
    'tag': 'M3 3h9l10 10-9 9L3 12zM7.500 5.500a2 2 0 1 0 .1 0z',
    'play': 'M6 3l15 9-15 9z',
    'sword': 'M20 2l2 2-1 5-9.500 8.500 1.500 2-2 1.500-3-3-3.500 4L2 19.500l4-3.500-3-3L4.500 11l2 1.500L15 3z',
    'skull': 'M12 2c6 0 9 4 9 8 0 3-1 5-4 6v5H7v-5c-3-1-4-3-4-6 0-4 3-8 9-8zM8.500 9a2 2 0 1 0 .1 0zM15.500 9a2 2 0 1 0 .1 0z',
    'heart': 'M12 21C4 15 2 11 2 8c0-6 8-7 10-2 2-5 10-4 10 2 0 3-2 7-10 13z',
    'sun': 'M12 7a5 5 0 1 0 .1 0zM11 1h2v4h-2zM11 19h2v4h-2zM1 11h4v2H1zM19 11h4v2h-4zM4 5.500L5.500 4l2.800 2.800-1.500 1.500zM15.700 17.200l1.500-1.500L20 18.500 18.500 20zM18.500 4L20 5.500l-2.800 2.800-1.500-1.500zM4 18.500l2.800-2.800 1.500 1.500L5.500 20z',
    'dna': 'M5 2h3c0 5 8 6 8 12 0 3-1 5-1 8h-3c0-4 1-5 1-8 0-4-8-6-8-12zM16 2h3c0 3-1 5-3 7l-2-2c1-1 2-3 2-5zM5 22c0-3 1-5 3-7l2 2c-1 1-2 3-2 5z',
    'z': 'M4 3h16v4l-9 10h9v4H4v-4l9-10H4z',
    'gem': 'M7 3h10l5 6-10 13L2 9z',
    'lock': 'M6 10V8a6 6 0 0 1 12 0v2h2v12H4V10zM9 10h6V8a3 3 0 0 0-6 0z',
    'star': 'M12 2l3 7h7l-5.500 4.500L18.500 21 12 16.500 5.500 21l2-7.500L2 9h7z',
    'file': 'M5 2h9l5 5v15H5zM13 3.500V8h4.500zM8 12v2h8v-2zM8 16v2h8v-2z',
    'home': 'M12 2l10 9h-3v10H5V11H2z',
    'disk': 'M2 6h20v12H2zM17 13a2 2 0 1 0 .1 0zM5 9v2h8V9z',
    'check': 'M3 13l3-3 4 4 8-9 3 3L10 21z',
    'pause': 'M5 4h5v16H5zM14 4h5v16h-5z',
    'phone': 'M8 1h8a2.500 2.500 0 0 1 2.500 2.500v17a2.500 2.500 0 0 1-2.500 2.500H8a2.500 2.500 0 0 1-2.500-2.500v-17A2.500 2.500 0 0 1 8 1zM7.500 4v14h9V4zM12 19.200a1.200 1.200 0 1 0 .1 0z',
    'info': 'M12 2a10 10 0 1 0 .1 0zM10.500 6h3v3h-3zM10.500 10.500h3V18h-3z',
}


def arc(x0, y0, rx, ry, large, sweep, x, y):
    """The points of an SVG arc (no rotation), after the first."""
    dx, dy = (x0 - x) / 2, (y0 - y) / 2
    if dx == dy == 0:
        return []
    k = dx * dx / (rx * rx) + dy * dy / (ry * ry)
    if k > 1:
        rx, ry, k = rx * math.sqrt(k), ry * math.sqrt(k), 1
    c = math.sqrt(max(0, 1 / k - 1)) * (-1 if large == sweep else 1)
    cx1, cy1 = c * rx * dy / ry, -c * ry * dx / rx
    cx, cy = cx1 + (x0 + x) / 2, cy1 + (y0 + y) / 2
    a = math.atan2((dy - cy1) / ry, (dx - cx1) / rx)
    d = math.atan2((-dy - cy1) / ry, (-dx - cx1) / rx) - a
    if sweep and d < 0:
        d += 2 * math.pi
    if not sweep and d > 0:
        d -= 2 * math.pi
    n = max(2, int(abs(d) / 0.3) + 1)
    return [(cx + rx * math.cos(a + d * i / n), cy + ry * math.sin(a + d * i / n)) for i in range(1, n + 1)]


def outlines(path):
    tokens = re.findall(r'[a-zA-Z]|-?(?:\d+\.\d+|\.\d+|\d+)', path)
    shapes, shape, x, y, i, cmd, bend = [], [], 0.0, 0.0, 0, None, None

    def num():
        nonlocal i
        i += 1
        return float(tokens[i - 1])

    while i < len(tokens):
        if tokens[i].isalpha():
            cmd = tokens[i]
            i += 1
        rel, c = cmd.islower(), cmd.upper()
        ox, oy = (x, y) if rel else (0, 0)
        if c == 'Z':
            if shape:
                x, y = shape[0]
                shapes.append(shape)
            shape = []
            continue
        if not shape and c != 'M':
            shape = [(x, y)]
        if c == 'M':
            if len(shape) > 1:
                shapes.append(shape)
            x, y = ox + num(), oy + num()
            shape = [(x, y)]
            cmd = 'l' if rel else 'L'
        elif c == 'L':
            x, y = ox + num(), oy + num()
            shape.append((x, y))
        elif c == 'H':
            x = ox + num()
            shape.append((x, y))
        elif c == 'V':
            y = oy + num()
            shape.append((x, y))
        elif c in 'CS':
            p = [(ox + num(), oy + num()) for _ in range(3 if c == 'C' else 2)]
            if c == 'S':
                p.insert(0, (2 * x - bend[0], 2 * y - bend[1]) if bend else (x, y))
            for k in range(1, 9):
                t, u = k / 8, 1 - k / 8
                shape.append(tuple(u ** 3 * q0 + 3 * u * u * t * a + 3 * u * t * t * b + t ** 3 * e for q0, a, b, e in zip((x, y), *p)))
            x, y = p[2]
            bend = p[1]
            continue
        elif c == 'A':
            rx, ry, _, large, sweep = num(), num(), num(), num(), num()
            tx, ty = ox + num(), oy + num()
            shape += arc(x, y, rx, ry, large, sweep, tx, ty)
            x, y = tx, ty
        else:
            raise SystemExit('no such command: ' + cmd)
        bend = None
    if len(shape) > 2:
        shapes.append(shape)
    return shapes


def main():
    root = pathlib.Path(__file__).resolve().parents[2]
    lines = [
        '#if !SWITCH',
        "// The menus' symbols (PcMenuKit): outlines on a 240 x 240 grid, y down. Written by tools/icon/menu_glyphs.py; change them there.",
        'using System.Collections.Generic;',
        '',
        'namespace PcPlatform',
        '{',
        '    static class PcMenuGlyphs',
        '    {',
        '        public static readonly Dictionary<string, string> Shapes = new Dictionary<string, string>',
        '        {',
    ]
    for name, path in PATHS.items():
        text = ';'.join(' '.join(f'{round(x * 10)},{round(y * 10)}' for x, y in s) for s in outlines(path))
        lines.append(f'            {{ "{name}", "{text}" }},')
    lines += ['        };', '    }', '}', '#endif', '']
    (root / 'Assets/Scripts/_Ours/PcPlatform/PcMenuGlyphs.cs').write_text('\n'.join(lines), encoding='utf-8')


if __name__ == '__main__':
    main()
