#!/usr/bin/env python3
"""check_battle_rows.py <Message folder>...: no line of any language's btl_set / btl_std has more than two rows on a page,
or a row that holds nothing but punctuation.

A folder holds one bundle a language (.../AssetAssistant/Message of a mod layer or of the game's data). A page starts at a page break
(event 3); a scrolled row (event 4) takes the place of one, so only plain breaks (event 1) add rows. Needs UnityPy. Exit 1 = a line fails."""
import os
import sys

import UnityPy

failed = seen = 0
for folder in sys.argv[1:]:
    for language in sorted(os.listdir(folder)):
        for obj in UnityPy.load(os.path.join(folder, language)).objects:
            if obj.type.name != "MonoBehaviour":
                continue
            tree = obj.read_typetree()
            if not tree.get("m_Name", "").endswith(("_ss_btl_set", "_ss_btl_std")):
                continue
            for line in tree["labelDataArray"]:
                seen += 1
                rows = most = 1
                row = ""
                for word in line["wordDataArray"]:
                    row += ("x" if word["tagIndex"] >= 0 else "") + word["str"]
                    if word["eventID"] in (1, 3, 4, 7):
                        if (rows > 1 or word["eventID"] != 7) and row and not row.strip(" !?:;»"):
                            failed += 1
                            print("%s %s: a row of marks only" % (language, line["labelName"]))
                        row = ""
                    rows = rows + 1 if word["eventID"] == 1 else 1 if word["eventID"] == 3 else rows
                    most = max(most, rows)
                if most > 2:
                    failed += 1
                    print("%s %s: %d rows" % (language, line["labelName"], most))
print("%d lines, %d fail" % (seen, failed))
sys.exit(1 if failed or not seen else 0)
