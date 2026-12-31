#!/usr/bin/env python3
"""PR #1305 mutation checks for the OFF identity guard (audit internal-audit-pr1305-06bf54a9, m-1).

Each mutant is applied to a fresh local clone of the given commit (never to the working tree), then the relevant
tests of research.test_exp_warmup_prefix are run. A mutant is KILLED when the tests fail.
Usage: python3 research/mutation/pr1305_off_identity/run_mutants.py [COMMIT] [OUTDIR]
"""
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
TEST = "research/test_exp_warmup_prefix.py"
EVAL = "research/mxm_wave2_custody_eval.py"
PROG = "research/wave2eval/Program.cs"

OFF = "research.test_exp_warmup_prefix.OffIdentityVsMain"
M1 = "research.test_exp_warmup_prefix.M1OffSourcePinSeparated"
E568 = "research.test_exp_warmup_prefix.E568ProvenanceAndOutputKeys"


def sub(path, old, new, count=1):
    p = Path(path)
    s = p.read_text()
    if s.count(old) < 1:
        raise SystemExit("MUTANT_ANCHOR_MISSING:%s:%r" % (path, old))
    p.write_text(s.replace(old, new, count))


def m6(d):  # one extra space in a comment of Program.cs: changes only the source hash
    sub(d / PROG, "// EXP-Q1 arms C'/D: opt-in, exact identity when absent", "// EXP-Q1 arms C'/D:  opt-in, exact identity when absent")


def m7(d):  # provenance["plan"] gains auditMutantMarker (native path)
    p = d / EVAL
    s = p.read_text()
    anchor = '    provenance["sources"] = source_provenance(repo)\n    provenance["plan"] = plan\n    active_days = set()'
    if s.count(anchor) != 1:
        raise SystemExit("M7_ANCHOR")
    p.write_text(s.replace(anchor, '    provenance["sources"] = source_provenance(repo)\n    provenance["plan"] = plan\n    provenance["plan"]["auditMutantMarker"] = "M7"\n    active_days = set()'))


def t1(d):  # widen the test exclusion: drop the whole provenance block from the behavioural comparison
    sub(d / TEST, "        rep, recorded = _normalize_off_report(rep)\n",
        "        rep, recorded = _normalize_off_report(rep)\n        rep.pop(\"provenance\", None)  # T1\n")


def basename(d):  # E568: collector keyed by basename again
    sub(d / TEST, 'key = label + "/" + q.relative_to(root).as_posix()', "key = q.name")
    sub(d / TEST, 'if "out/wave2_custody_evaluation.json" not in files:', 'if "wave2_custody_evaluation.json" not in files:')


def m4(d):  # custody_eval: delete fail-closed RUN_IDS_WITHOUT_OPT_IN (audit M4); file not in provenance.sources
    sub(d / EVAL, '            _wp_fail("RUN_IDS_WITHOUT_OPT_IN")\n', "            pass  # M4\n")


def m6_silent_repin(d):  # M6 plus silently rewriting the pin to the mutated hash (no reason change) -- still a source change
    m6(d)
    import hashlib, json
    pin = d / "research" / "exp_warmup_prefix_off_source_pin.json"
    j = json.loads(pin.read_text())
    j["sources"][PROG] = hashlib.sha256((d / PROG).read_bytes()).hexdigest()
    pin.write_text(json.dumps(j, indent=2) + "\n")


MUTANTS = [
    ("CTRL", "nemodificat", [], [OFF, M1, E568]),
    ("M6", "Program.cs: un spatiu in plus intr-un comentariu (doar hash-ul)", [m6], [OFF, M1]),
    ("M7", "custody_eval: provenance.plan primeste auditMutantMarker", [m7], [OFF, M1]),
    ("T1", "test: rep.pop(\"provenance\", None) dupa normalizare", [t1], [OFF, M1]),
    ("T1+M7", "T1 + M7", [t1, m7], [OFF, M1]),
    ("BASENAME", "E568: colector pe basename (key = q.name)", [basename], [E568, OFF]),
    ("M4", "custody_eval: sters fail-closed RUN_IDS_WITHOUT_OPT_IN", [m4], [OFF, M1]),
    ("M6+REPIN", "M6 + pin rescris la hash-ul mutant (informativ: re-ancorare explicita, nedetectabila prin hash)", [m6_silent_repin], [OFF, M1]),
]


def main():
    commit = sys.argv[1] if len(sys.argv) > 1 else "HEAD"
    outdir = Path(sys.argv[2] if len(sys.argv) > 2 else tempfile.mkdtemp(prefix="pr1305-mut-"))
    outdir.mkdir(parents=True, exist_ok=True)
    rows = []
    for name, desc, fns, tests in MUTANTS:
        d = outdir / name.replace("+", "_")
        if d.exists():
            shutil.rmtree(d)
        subprocess.run(["git", "clone", "-q", "--shared", str(ROOT), str(d)], check=True)
        subprocess.run(["git", "-C", str(d), "checkout", "-q", commit], check=True)
        for f in fns:
            f(d)
        p = subprocess.run([sys.executable, "-m", "unittest", *tests], cwd=str(d), capture_output=True, text=True)
        log = p.stdout + p.stderr
        (outdir / (name.replace("+", "_") + ".log")).write_text(log)
        fails = [l for l in log.splitlines() if l.startswith(("FAIL:", "ERROR:"))]
        ran = [l for l in log.splitlines() if l.startswith("Ran ")]
        pin = "OFF_SOURCE_PIN_CHANGED" in log
        verdict = "CTRL_OK" if name == "CTRL" and p.returncode == 0 else ("KILLED" if p.returncode != 0 else "SURVIVED")
        rows.append((name, desc, verdict, ran[-1] if ran else "?", len(fails), pin, "; ".join(x.split(" (")[0] for x in fails)))
        print(" | ".join(str(x) for x in rows[-1]), flush=True)
        shutil.rmtree(d, ignore_errors=True)
    print("commit", commit)


if __name__ == "__main__":
    main()
