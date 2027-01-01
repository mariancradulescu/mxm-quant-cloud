#!/usr/bin/env python3
"""Per-symbol diff of the PUBLIC lot fields between two D3c public terms tables (DIRECTOR ask-d22ht4).

Compares a roster-incomplete labelled table (published before research/universe_reference_roster.json exists)
with a later complete table. Only public lot fields are compared:
  minVolume, stepVolume, maxVolume, lotSize, minVolumeUnits, stepVolumeUnits, maxVolumeUnits, lotUnits,
  microContract, minLotUnitsClass, minLotFractionOfLot
Expected result: 0 differences. Any difference, or a symbol present on only one side, is a finding (exit 1).
Reads clear public files only; refuses anything that is not an accepted public terms table.
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

from research import mxm_universe_collect as u

LOT_FIELDS = ("minVolume", "stepVolume", "maxVolume", "lotSize", "minVolumeUnits", "stepVolumeUnits",
              "maxVolumeUnits", "lotUnits", "microContract", "minLotUnitsClass", "minLotFractionOfLot")


def _load(path: Path) -> dict:
    doc = json.loads(Path(path).read_text(encoding="utf-8"))
    if not isinstance(doc, dict) or doc.get("lane") != u.LANE_TERMS or not isinstance(doc.get("symbols"), list):
        raise SystemExit("MXM_LOT_DIFF_NOT_A_PUBLIC_TERMS_TABLE")
    labelled = doc.get("rosterStatus") == u.ROSTER_STATUS_REFERENCE_ABSENT and doc.get("complete") is False
    if not (doc.get("complete") is True or labelled):
        raise SystemExit("MXM_LOT_DIFF_TABLE_NOT_COMPLETE_OR_LABELLED")
    if labelled and doc.get("incompleteReasons") != ["ROSTER_DRIFT_UNEXPLAINED"]:
        raise SystemExit("MXM_LOT_DIFF_LABEL_WITH_OTHER_REASON")
    return doc


def diff_lot_fields(before: dict, after: dict) -> dict:
    a = {r["symbolId"]: r for r in before["symbols"]}
    b = {r["symbolId"]: r for r in after["symbols"]}
    changes = []
    for sid in sorted(set(a) | set(b)):
        if sid not in a or sid not in b:
            changes.append({"symbolId": sid, "field": None, "before": "PRESENT" if sid in a else "ABSENT",
                            "after": "PRESENT" if sid in b else "ABSENT"})
            continue
        for f in LOT_FIELDS:
            if a[sid].get(f) != b[sid].get(f):
                changes.append({"symbolId": sid, "field": f, "before": a[sid].get(f), "after": b[sid].get(f)})
    return {"schema": "mxm.broker.universe-lot-diff.v1", "comparedFields": list(LOT_FIELDS),
            "symbolsBefore": len(a), "symbolsAfter": len(b), "differenceCount": len(changes),
            "differences": changes, "finding": len(changes) != 0}


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("before")
    ap.add_argument("after")
    ap.add_argument("--out", default="")
    args = ap.parse_args(argv)
    res = diff_lot_fields(_load(Path(args.before)), _load(Path(args.after)))
    text = json.dumps(res, sort_keys=True, indent=1) + "\n"
    if args.out:
        Path(args.out).write_text(text, encoding="utf-8")
    print("MXM_LOT_DIFF differences=%d finding=%s" % (res["differenceCount"], str(res["finding"]).lower()))
    return 1 if res["finding"] else 0


if __name__ == "__main__":
    sys.exit(main())
