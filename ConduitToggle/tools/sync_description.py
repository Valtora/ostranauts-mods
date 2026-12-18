"""Sync WORKSHOP.bbcode into mod_info.json's strNotes.

Steam renders strNotes as the Workshop item description (BBCode), so
WORKSHOP.bbcode is the editable source of truth and this keeps the two
identical. Run after any description edit, then redeploy.
"""

import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..")

bb = open(os.path.join(ROOT, "WORKSHOP.bbcode"), encoding="utf-8").read().strip()
path = os.path.join(ROOT, "mod_info.json")
info = json.load(open(path, encoding="utf-8"))
info[0]["strNotes"] = bb
with open(path, "w", encoding="utf-8", newline="\n") as f:
    json.dump(info, f, ensure_ascii=False, indent=2)
    f.write("\n")
print(f"synced {len(bb)} chars into strNotes (strWorkshopID untouched: "
      f"{info[0].get('strWorkshopID', '')!r})")
