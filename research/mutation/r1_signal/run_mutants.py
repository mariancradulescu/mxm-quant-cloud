#!/usr/bin/env python3
"""Reproducible mutation runner for the R1 custody aggregates job (spec section 8 + Amendment A1).

Run from the repository root:  python research/mutation/r1_signal/run_mutants.py [--out result.json] [--only M1,MA2]
For each mutant: apply to its target (old text must occur exactly once), py_compile + import the mutated module
(failure => INVALID, never counted as a kill), run ONLY the named killing test; KILLED requires an assertion FAILURE
of that test. Every target is restored byte-for-byte (sha256 verified) even on interruption. Exit 0 only if the
named tests are green on the unmutated code and every mutant is KILLED. Network-free, synthetic fixtures only."""
from __future__ import annotations

import argparse, hashlib, json, os, re, shutil, subprocess, sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from mutants import MUTANTS, TEST_MODULE  # noqa: E402

# v2 (2026-12-31): byte-code caching disabled. Python validates a cached .pyc by source mtime (1 s) + size only, so a
# mutant compiled and restored within the same second with an equal-size replacement (e.g. "p1" -> "{}") left the MUTANT
# byte-code active for later runs. Rows produced by v1 are never reused.
HARNESS_VERSION = 2
NOCACHE_ENV = {**os.environ, "PYTHONDONTWRITEBYTECODE": "1"}


def _purge_bytecode(root: Path) -> None:
    for d in (root / "research").rglob("__pycache__"):
        shutil.rmtree(d, ignore_errors=True)


TEST_MODULES = (TEST_MODULE, "research.test_r1_signal_e2e", "research.test_r1_signal_hardening")   # e2e module: only its fast unit classes are named by mutants


def _test_ids(root: Path) -> dict:
    """test name -> module.Class.test (parsed from the test module sources; the aggregates module wins on a name clash)."""
    out = {}
    for mod in TEST_MODULES:
        path = root / (mod.replace(".", "/") + ".py")
        if not path.exists():
            continue
        cls = None
        for ln in path.read_text(encoding="utf-8").splitlines():
            m = re.match(r"class (\w+)\(unittest\.TestCase\)", ln)
            if m:
                cls = m.group(1)
            m = re.match(r"    def (test_\w+)\(", ln)
            if m and cls:
                out.setdefault(m.group(1), "%s.%s.%s" % (mod, cls, m.group(1)))
    return out


def _run(root: Path, *test_ids: str):
    r = subprocess.run([sys.executable, "-B", "-m", "unittest", *test_ids], cwd=root, capture_output=True, text=True,
                       timeout=1800, env=NOCACHE_ENV)
    tail = r.stderr.strip().splitlines()[-1:] if r.stderr.strip() else [""]
    return r.returncode, tail[0], r.stderr


def _importable(root: Path, target: str) -> bool:
    if target.endswith(".py"):
        mod = target[:-3].replace("/", ".")
        r = subprocess.run([sys.executable, "-B", "-c", "import importlib; compile(open(%r, encoding='utf-8').read(), %r, 'exec'); "
                            "importlib.import_module(%r)" % (target, target, mod)], cwd=root, capture_output=True, text=True,
                           env=NOCACHE_ENV)
        return r.returncode == 0
    return True


def _test_sha(root, test_id: str = ""):
    """sha256 of the test module that holds test_id (module.Class.test); default: the aggregates module."""
    mod = test_id.rsplit(".", 2)[0] if test_id else TEST_MODULE
    return hashlib.sha256((root / (mod.replace(".", "/") + ".py")).read_bytes()).hexdigest()


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", default=".")
    ap.add_argument("--out", default="")
    ap.add_argument("--only", default="")
    ap.add_argument("--jsonl", default="", help="append every finished mutant here (resumable: rows whose target sha256 "
                                                 "matches the current target are reused, never re-run)")
    args = ap.parse_args(argv)
    root = Path(args.root).resolve()
    _purge_bytecode(root)
    ids = _test_ids(root)
    sel = [m for m in MUTANTS if not args.only or m[0] in args.only.split(",")]
    originals = {t: (root / t).read_bytes() for t in {m[2] for m in sel}}
    digests = {t: hashlib.sha256(b).hexdigest() for t, b in originals.items()}
    done = {}
    if args.jsonl and Path(args.jsonl).exists():
        for line in Path(args.jsonl).read_text(encoding="utf-8").splitlines():
            row = json.loads(line)
            if row.get("harness") == HARNESS_VERSION and row.get("targetSha256") == digests.get(row.get("target")) and row.get("testFileSha256") == _test_sha(root, ids.get(row.get("test"), "")):
                done[row["id"]] = row
    todo = [m for m in sel if m[0] not in done]
    tests = sorted({m[5] for m in todo}) or sorted({m[5] for m in sel})
    unknown = [t for t in tests if t not in ids]
    if unknown:
        print("UNKNOWN_TEST %s" % ",".join(unknown), file=sys.stderr)
        return 2
    rc, tail, _ = _run(root, *[ids[t] for t in tests])          # baseline: every named test green, one invocation
    if rc != 0:
        print("BASELINE_RED %s" % tail, file=sys.stderr)
        return 2
    results = []
    try:
        for mid, desc, target, old, new, test in sel:
            if mid in done:
                results.append(done[mid])
                print("%-5s %-26s %-44s %s (reused from jsonl)" % (mid, done[mid]["result"], test, desc), flush=True)
                continue
            text = originals[target].decode("utf-8")
            row = {"id": mid, "mutant": desc, "target": target, "test": test, "harness": HARNESS_VERSION}
            if text.count(old) != 1:
                row["result"] = "NOT_APPLIED(count=%d)" % text.count(old)
            else:
                (root / target).write_text(text.replace(old, new), encoding="utf-8")
                if not _importable(root, target):
                    row["result"] = "INVALID_COMPILE_OR_IMPORT"
                else:
                    rc, tail, err = _run(root, ids[test])
                    failed = re.search(r"FAILED \((?:[^)]*\b)?failures=\d+", err) is not None
                    row["result"] = "KILLED" if (rc != 0 and failed) else ("ERROR_ONLY" if rc != 0 else "SURVIVED")
                    row["testOutcome"] = tail
                (root / target).write_bytes(originals[target])
            results.append(row)
            if args.jsonl:
                row["targetSha256"], row["testFileSha256"] = digests[target], _test_sha(root, ids[test])
                with open(args.jsonl, "a", encoding="utf-8") as fh:
                    fh.write(json.dumps(row, sort_keys=True) + "\n")
            print("%-5s %-26s %-44s %s" % (mid, row["result"], test, desc), flush=True)
    finally:
        for t, b in originals.items():
            (root / t).write_bytes(b)
    for t, d in digests.items():
        if hashlib.sha256((root / t).read_bytes()).hexdigest() != d:
            print("RESTORE_FAILED %s" % t, file=sys.stderr)
            return 3
    killed = sum(r["result"] == "KILLED" for r in results)
    summary = {"targets": digests, "total": len(results), "killed": killed, "results": results}
    if args.out:
        Path(args.out).write_text(json.dumps(summary, indent=1) + "\n", encoding="utf-8")
    print("KILLED %d/%d (targets restored, sha256 verified)" % (killed, len(results)))
    return 0 if killed == len(results) else 1


if __name__ == "__main__":
    sys.exit(main())
