#!/usr/bin/env python3
"""dvt/make_literals.py: the DebugViewTable's literal list in the game's own metadata order (Lustre, 2026-12-05).

The clean-room Pml.DebugViewTable (batch 9) fills its six name arrays from PcPlatform.PcDebugViewTableData. Their texts are game
data: the player reads them at its first start from the user's own global-metadata.dat (PcDebugViewText, Lustre.Player), by the
indices this file lists - nothing of the text is here. dvt_runs.json (from the Cpp2IL harness's batch 9 notes: runs of
[first, count] in Il2CppDumper's stringliteral.json order, taken from the shipped static constructor) is turned into indices of
the metadata's own string literal table (any literal of the same text serves), run-length encoded, with the metadata's SHA-256:

  python3 -I make_literals.py <stringliteral.json> <global-metadata.dat> <dvt_runs.json> <out dvt_literals.txt>
Output lines: `metadata <sha256>`, `sizes 1623 494 2010 527 268 827`, then per array `array <k>` + `<first> <count>` runs.
"""
import hashlib, json, struct, sys

SIZES = [1623, 494, 2010, 527, 268, 827]


def main():
    slp, mdp, runp, out = sys.argv[1:5]
    sl = json.load(open(slp, encoding="utf-8"))
    md = open(mdp, "rb").read()
    sanity, version, off, size, doff, _ = struct.unpack_from("<IiIIII", md, 0)
    if sanity != 0xFAB11BAF or version != 24:
        sys.exit("not an IL2CPP v24 global-metadata.dat")
    first = {}
    for i in range(size // 8):
        n, d = struct.unpack_from("<Ii", md, off + 8 * i)
        first.setdefault(md[doff + d:doff + d + n].decode("utf-8"), i)
    runs = json.load(open(runp))
    arrays = [[s + j for s, n in r for j in range(n)] for r in runs]
    if [len(a) for a in arrays] != SIZES:
        sys.exit("dvt_runs.json: counts %s" % [len(a) for a in arrays])
    lines = ["metadata " + hashlib.sha256(md).hexdigest(), "sizes " + " ".join(map(str, SIZES))]
    for k, a in enumerate(arrays):
        idx = [first[sl[i]["value"]] for i in a]
        lines.append("array %d" % k)
        s, c = idx[0], 1
        for x in idx[1:]:
            if x == s + c:
                c += 1
            else:
                lines.append("%d %d" % (s, c)); s, c = x, 1
        lines.append("%d %d" % (s, c))
    open(out, "w").write("\n".join(lines) + "\n")
    print("dvt_literals: %d elements, %d lines -> %s" % (sum(SIZES), len(lines), out))


main()
