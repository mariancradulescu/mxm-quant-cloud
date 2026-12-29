#!/usr/bin/env python3
"""Reproducible mutation runner for the D3b public contract terms guards (PR #1303).

Run from the repository root:  python research/mutation/d3b/run_mutants.py [--out result.json]
Each mutant is applied to research/mxm_public_contract_terms.py, the unit test module is run, and the original
file is restored byte-for-byte (sha256 checked) even on interruption. Exit 0 only if the baseline is green and
every mutant is applied and KILLED. Network-free; uses only the repository's synthetic test fixtures.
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
    target = root / TARGET
    orig = target.read_bytes()
    digest = hashlib.sha256(orig).hexdigest()
    text = orig.decode("utf-8")
    if not _tests(root):
        print("BASELINE_RED: unit tests fail on the unmutated target", file=sys.stderr)
        return 2
    results = []
    try:
        for mid, desc, old, new in MUTANTS:
            if text.count(old) < 1:
                results.append({"id": mid, "mutant": desc, "result": "NOT_APPLIED"})
            else:
                target.write_text(text.replace(old, new), encoding="utf-8")
                results.append({"id": mid, "mutant": desc, "result": "SURVIVED" if _tests(root) else "KILLED"})
            print("%-8s %-10s %s" % (mid, results[-1]["result"], desc), flush=True)
    finally:
        target.write_bytes(orig)
    if hashlib.sha256(target.read_bytes()).hexdigest() != digest:
        print("RESTORE_FAILED", file=sys.stderr)
        return 3
    killed = sum(r["result"] == "KILLED" for r in results)
    summary = {"target": TARGET, "targetSha256": digest, "total": len(results), "killed": killed,
               "results": results}
    if args.out:
        Path(args.out).write_text(json.dumps(summary, indent=1) + "\n", encoding="utf-8")
    print("KILLED %d/%d (target sha256 %s restored)" % (killed, len(results), digest))
    return 0 if killed == len(results) else 1


if __name__ == "__main__":
    sys.exit(main())
