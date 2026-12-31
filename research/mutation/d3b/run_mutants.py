#!/usr/bin/env python3
"""Reproducible mutation runner for the D3b public contract terms guards (PR #1303 + dynamicLeverageStatus).

Run from the repository root:  python research/mutation/d3b/run_mutants.py [--out result.json]
Each mutant is applied to its target file (default research/mxm_public_contract_terms.py; dynamicLeverageStatus
mutants may target research/mxm_wave2_readonly_collect.py), the unit test module is run, and every target is
restored byte-for-byte (sha256 checked) even on interruption. Exit 0 only if the baseline is green and every
mutant is applied and KILLED. Network-free; uses only the repository's synthetic test fixtures.
"""
from __future__ import annotations

import argparse, hashlib, json, subprocess, sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from mutants import MUTANTS, TARGET, TEST_MODULE  # noqa: E402


def _tests(root: Path) -> bool:
    r = subprocess.run([sys.executable, "-m", "unittest", TEST_MODULE], cwd=root, capture_output=True, text=True,
                       timeout=900)
    return r.returncode == 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", default=".")
    ap.add_argument("--out", default="")
    args = ap.parse_args(argv)
    root = Path(args.root).resolve()
    muts = [m if len(m) == 5 else (*m, TARGET) for m in MUTANTS]
    targets = sorted({m[4] for m in muts})
    orig = {t: (root / t).read_bytes() for t in targets}
    digest = {t: hashlib.sha256(b).hexdigest() for t, b in orig.items()}
    if not _tests(root):
        print("BASELINE_RED: unit tests fail on the unmutated targets", file=sys.stderr)
        return 2
    results = []
    try:
        for mid, desc, old, new, tgt in muts:
            text = orig[tgt].decode("utf-8")
            if text.count(old) < 1:
                results.append({"id": mid, "target": tgt, "mutant": desc, "result": "NOT_APPLIED"})
            else:
                (root / tgt).write_text(text.replace(old, new), encoding="utf-8")
                try:
                    res = "SURVIVED" if _tests(root) else "KILLED"
                finally:
                    (root / tgt).write_bytes(orig[tgt])
                results.append({"id": mid, "target": tgt, "mutant": desc, "result": res})
            print("%-8s %-10s %s" % (mid, results[-1]["result"], desc), flush=True)
    finally:
        for t, b in orig.items():
            (root / t).write_bytes(b)
    if any(hashlib.sha256((root / t).read_bytes()).hexdigest() != digest[t] for t in targets):
        print("RESTORE_FAILED", file=sys.stderr)
        return 3
    killed = sum(r["result"] == "KILLED" for r in results)
    summary = {"targets": digest, "total": len(results), "killed": killed, "results": results}
    if args.out:
        Path(args.out).write_text(json.dumps(summary, indent=1) + "\n", encoding="utf-8")
    print("KILLED %d/%d (targets restored: %s)" % (killed, len(results),
                                                  ", ".join("%s %s" % (t, digest[t][:12]) for t in targets)))
    return 0 if killed == len(results) else 1


if __name__ == "__main__":
    sys.exit(main())
