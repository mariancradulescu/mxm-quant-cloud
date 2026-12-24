#!/usr/bin/env python3
"""EXP-Q1 passive attribution: fail-closed reconciliation against the NATIVE Wave2Eval ledger.

No economics are computed here: every EUR figure is the native Mxm.Core/Wave2Eval value. The checks only assert that
the passive registry is a lossless, exactly-summing re-keying of cycles.csv / native_summary.json.
Usage: python3 -m research.expq1_reconcile <native_out_dir> <attribution_dir>
"""
import csv
import hashlib
import json
import sys
from decimal import Decimal
from pathlib import Path


def _rows(p):
    with open(p, newline="") as f:
        return list(csv.DictReader(f))


def _find(d, key):
    if isinstance(d, dict):
        if key in d:
            return d[key]
        for v in d.values():
            r = _find(v, key)
            if r is not None:
                return r
    return None


def reconcile(native_dir, attr_dir):
    native_dir, attr_dir = Path(native_dir), Path(attr_dir)
    summ = json.loads((native_dir / "native_summary.json").read_text())
    man = json.loads((attr_dir / "exp_q1_manifest.json").read_text())
    cyc = _rows(native_dir / "cycles.csv")
    ex = _rows(attr_dir / "exp_q1_executed.csv")
    op = _rows(attr_dir / "exp_q1_opportunities.csv")
    errs = []

    def chk(ok, msg):
        if not ok:
            errs.append(msg)

    chk(man.get("schema") == "mxm.expq1.passive_attribution.v1", "schema")
    chk(man.get("passive") is True and man.get("decisionChanging") is False, "passive flags")
    chk(man.get("economicVerdict") == "UNDEMONSTRATED", "verdict must stay UNDEMONSTRATED")
    chk(man.get("hookFaults") == 0, "hook faults %r" % man.get("hookFaults"))
    for name, sha in man.get("files", {}).items():
        chk(hashlib.sha256((attr_dir / name).read_bytes()).hexdigest() == sha, "sha256 " + name)
    chk(man.get("nativeDecisionDigestSha256") == _find(summ, "decisionDigestSha256"), "digest copy")
    chk(man.get("closedLegs") == len(cyc), "closed legs %s vs %s" % (man.get("closedLegs"), len(cyc)))
    ids = {r["id"] for r in cyc}
    chk({r["position_id"] for r in ex} == ids, "position id set")
    chk(len(ex) == len(ids), "one executed row per position id")
    for col_c, col_e in (("net_eur", "net_eur"), ("gross_mid_eur", "gross_mid_eur"), ("swap_eur", "swap_eur"),
                         ("spread_cost_eur", "spread_eur"), ("commission_eur", "commission_eur"), ("slippage_eur", "slippage_eur")):
        a = sum(Decimal(r[col_c]) for r in cyc)
        b = sum(Decimal(r[col_e]) for r in ex)
        chk(abs(a - b) <= Decimal("1e-8"), "sum %s native=%s registry=%s" % (col_c, a, b))
    by_id = {}
    for r in cyc:
        by_id.setdefault(r["id"], Decimal(0))
        by_id[r["id"]] += Decimal(r["net_eur"])
    for r in ex:
        chk(abs(by_id[r["position_id"]] - Decimal(r["net_eur"])) <= Decimal("1e-8"), "per-id net " + r["position_id"])
        chk(r["opp_key"] != "", "executed without opportunity link " + r["position_id"])
        if r["mfe_bps"] and r["mae_bps"]:
            chk(Decimal(r["mfe_bps"]) >= Decimal(r["mae_bps"]), "mfe>=mae " + r["position_id"])
        chk(Decimal(r["cost_eur"]) == Decimal(r["spread_eur"]) + Decimal(r["commission_eur"]) + Decimal(r["slippage_eur"]) or
            abs(Decimal(r["cost_eur"]) - Decimal(r["spread_eur"]) - Decimal(r["commission_eur"]) - Decimal(r["slippage_eur"])) <= Decimal("1e-8"),
            "cost decomposition " + r["position_id"])
    filled = [r for r in op if r["position_id"]]
    chk(len(filled) == len(ids), "filled opportunities %d vs positions %d" % (len(filled), len(ids)))
    chk(all(r["reason_trail"].split("|")[-1].startswith("FILLED:") for r in filled), "filled trail ends in FILLED")
    sr = summ.get("shadowReplay") or {}
    chk(man.get("shadowMatured") == sr.get("maturedEpisodes"), "shadow matured %s vs native %s" % (man.get("shadowMatured"), sr.get("maturedEpisodes")))
    chk(man.get("shadowEnqueued") == sr.get("enqueuedEpisodes"), "shadow enqueued %s vs native %s" % (man.get("shadowEnqueued"), sr.get("enqueuedEpisodes")))
    mat = [float(r["shadow_net_bps"]) for r in op if r["shadow_matured"] == "1"]
    chk(len(mat) == sr.get("maturedEpisodes"), "matured rows %d vs native %s" % (len(mat), sr.get("maturedEpisodes")))
    if mat:
        mean = sum(mat) / len(mat)
        chk(abs(mean - float(sr.get("meanNetShadowBps", 0.0))) <= 1e-6 * max(1.0, abs(mean)), "mean shadow net bps %r vs native %r" % (mean, sr.get("meanNetShadowBps")))
    chk(man.get("shadowMaturedUnlinked") == 0, "unlinked matured shadow episodes")
    return errs, {"positions": len(ids), "legs": len(cyc), "opportunities": len(op),
                  "netEurNative": str(sum(Decimal(r["net_eur"]) for r in cyc)),
                  "shadowMatured": man.get("shadowMatured"), "digest": man.get("nativeDecisionDigestSha256")}


if __name__ == "__main__":
    e, info = reconcile(sys.argv[1], sys.argv[2])
    print(json.dumps({"ok": not e, "errors": e[:20], **info}))
    sys.exit(1 if e else 0)
