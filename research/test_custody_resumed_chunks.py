#!/usr/bin/env python3
"""Adversarial unit tests: cryptographically verified resumed collection chunks in the custody verifier.

Real schema (run 51848628701, resumed from 51803373440):
  chunk-manifest.json: resumedFromPriorArtifact (bool), chunks[].resumed (bool); no runId / priorRunId at top level.
  chunk-NNN/manifest.json: runId of the sealing run (51803373440 for chunk-000..010, 51848628701 for chunk-011..012).
No decryption is performed: envelopes are inspected only through their plaintext JSON header, and the
staging tests use a fake unseal that enforces the same run-bound AAD rule as research.custody.unseal_new.
"""
from __future__ import annotations

import base64
import copy
import hashlib
import json
import os
import shutil
import tempfile
import unittest
from pathlib import Path

from research import mxm_wave2_custody_eval as w2e

R1 = "51803373440"   # prior run
R2 = "51848628701"   # dispatched resume run
R3 = "51803493962"   # foreign run
SYMS = ["NZDUSD", "AUDUSD"]
REAL_RESUME = Path(os.environ.get("MXM_REAL_RESUME_ARTIFACT", "/tmp/rc-51848628701"))
REAL_NORMAL = Path(os.environ.get("MXM_REAL_NORMAL_ARTIFACT", "/tmp/rc-51803493962"))

BOUNDS = [
    "2024-10-01T00:00:00Z", "2024-10-31T00:00:00Z", "2024-11-30T00:00:00Z", "2024-12-30T00:00:00Z",
    "2025-01-29T00:00:00Z", "2025-02-28T00:00:00Z", "2025-03-30T00:00:00Z", "2025-04-29T00:00:00Z",
    "2025-05-29T00:00:00Z", "2025-06-28T00:00:00Z", "2025-07-28T00:00:00Z", "2025-08-27T00:00:00Z",
    "2025-09-26T00:00:00Z", "2025-10-01T00:00:00Z",
]


def sha(b: bytes) -> str:
    return hashlib.sha256(b).hexdigest()


def envelope(plain: bytes, run_id: str) -> bytes:
    return json.dumps({
        "version": 2,
        "namespace": "MXM_NEW_PEPPERSTONE_READ_ONLY_SOURCE",
        "workflowRunId": run_id,
        "recipient": "0" * 64,
        "wrapped": "",
        "nonce": "",
        "ciphertext": base64.b64encode(plain).decode("ascii"),
    }, sort_keys=True).encode("ascii")


class FakeUnseal:
    """Mirrors unseal_new's run binding: rejects when the AAD run id differs from the envelope workflowRunId."""

    def __init__(self):
        self.calls = []

    def __call__(self, data: bytes, key: bytes, run_id: str) -> bytes:
        env = json.loads(data)
        if env.get("workflowRunId") != run_id:
            raise ValueError("CUSTODY_NEW_CROSS_RUN_REPLAY_BLOCKED")
        self.calls.append(run_id)
        return base64.b64decode(env["ciphertext"])


def specs(symbols):
    rows = []
    for s in symbols:
        rows.append({
            "symbol": s, "status": "CAPTURED", "quoteAsset": "USD", "minVolume": 100, "stepVolume": 100,
            "maxVolume": 100000, "lotSize": 100, "commissionType": 2, "preciseTradingCommissionRate": 0,
            "minCommissionType": 1, "preciseMinCommission": 0, "pnlConversionFeeRate": 0,
            "swapCalculationType": 0, "swapLong": 0.0, "swapShort": 0.0, "pipPosition": 2, "swapPeriod": 24,
            "swapTime": 0, "swapRollover3Days": 3, "chargeSwapAtWeekends": False, "skipSWAPPeriods": 0,
            "digits": 2, "expectedMarginAtMinVolume": {"buyMargin": "1.0", "sellMargin": "1.0"},
        })
    return {"schema": "mxm.wave2.contract-specs.v2", "termsStatus": "TERMS_CAPTURED", "termsComplete": True,
            "observedAtMs": w2e.ANNUAL_FROM,
            "account": {"swapFree": False, "accountType": "HEDGED", "moneyDigits": 2, "depositAsset": "EUR"},
            "symbols": rows}


def write_sums(root: Path) -> None:
    lines = []
    for p in sorted(root.rglob("*")):
        if p.is_file() and p != root / "SHA256SUMS":
            lines.append(f"{sha(p.read_bytes())}  ./{p.relative_to(root).as_posix()}")
    (root / "SHA256SUMS").write_text("\n".join(lines) + "\n", encoding="utf-8")


def build(art: Path, dispatched: str, *, resumed_count: int = 0, prior: str = R1, n_chunks: int = 13,
          top_flag=None, chunk_run_ids: dict | None = None, entry_resumed: dict | None = None,
          symbols=None) -> None:
    """Build a unified artifact. resumed_count leading chunks are sealed by `prior` and marked resumed."""
    symbols = list(symbols or SYMS)
    art.mkdir(parents=True, exist_ok=True)
    entries = []
    for idx in range(n_chunks):
        dname = f"chunk-{idx:03d}"
        cdir = art / dname
        cdir.mkdir()
        resumed = idx < resumed_count
        seal_run = prior if resumed else dispatched
        if chunk_run_ids and idx in chunk_run_ids:
            seal_run = chunk_run_ids[idx]
        s_ms, e_ms = w2e.parse_utc(BOUNDS[idx]), w2e.parse_utc(BOUNDS[idx + 1])
        files = {}

        def add(rel, plain: bytes):
            sealed_rel = "sealed/" + rel.replace("/", "__") + ".sealed"
            blob = envelope(plain, seal_run)
            dst = cdir / sealed_rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            dst.write_bytes(blob)
            files[rel] = {"plainBytes": len(plain), "plainSha256": sha(plain), "sealed": sealed_rel,
                          "sealedSha256": sha(blob)}

        for s in symbols:
            h1 = "open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c\n" \
                 f"{s_ms},1.1,1.2,1.0,1.15,1.11,1.21,1.01,1.16\n{e_ms - w2e.HOUR},1.1,1.2,1.0,1.15,1.11,1.21,1.01,1.16\n"
            m5 = "open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c\n" \
                 f"{s_ms},1.1,1.2,1.0,1.15,1.11,1.21,1.01,1.16\n{e_ms - w2e.M5},1.1,1.2,1.0,1.15,1.11,1.21,1.01,1.16\n"
            add(f"bars/{s}-H1.csv", h1.encode())
            add(f"bars/{s}-M5.csv", m5.encode())
            add(f"bars/{s}-coverage.json", json.dumps({"bid": [[s_ms, e_ms, "VERIFIED_COMPLETE_PAGE"]],
                                                      "ask": [[s_ms, e_ms, "VERIFIED_COMPLETE_PAGE"]]}).encode())
        if idx == 0:
            add("contract_specs.json", json.dumps(specs(symbols)).encode())
        cs = {"termsComplete": True, "termsStatus": "TERMS_CAPTURED"} if idx == 0 else \
            {"reason": "CAPTURED_ONCE_PER_SESSION", "skipped": True}
        man = {"runId": seal_run, "sealed": True, "files": files, "status": {
            "complete": True, "orders": 0, "readOnly": True, "contractSpecs": cs,
            "plan": {"mode": "h1_m5_bid_ask", "symbols": symbols, "startMs": s_ms, "endMs": e_ms, "readOnly": True},
            "windowUtc": [BOUNDS[idx], BOUNDS[idx + 1]]}}
        (cdir / "manifest.json").write_text(json.dumps(man, indent=2), encoding="utf-8")
        write_sums(cdir)
        flag = resumed
        if entry_resumed and idx in entry_resumed:
            flag = entry_resumed[idx]
        entries.append({"chunkIndex": idx, "startUtc": BOUNDS[idx], "endUtc": BOUNDS[idx + 1], "dir": dname,
                        "resumed": flag, "complete": True})
    cm = {"lane": "D1_h1_m5_bid_ask", "mode": "h1_m5_bid_ask", "symbols": symbols,
          "tokenLane": "manual_view_readonly", "readOnly": True, "orderExecutionAllowed": False,
          "gapAuditDerivedFromH1M5": False,
          "resumedFromPriorArtifact": (resumed_count > 0) if top_flag is None else top_flag,
          "plannedChunks": n_chunks, "completedChunks": n_chunks, "complete": True, "failedChunkIndex": None,
          "failedSymbols": [], "incompleteChunks": [], "chunks": entries}
    (art / "chunk-manifest.json").write_text(json.dumps(cm, indent=2), encoding="utf-8")
    (art / "revision.txt").write_text("0" * 40 + "\n")
    write_sums(art)


def load(p: Path):
    return json.loads(p.read_text(encoding="utf-8"))


def save(p: Path, obj) -> None:
    p.write_text(json.dumps(obj, indent=2), encoding="utf-8")


def reseal_root(art: Path) -> None:
    write_sums(art)


def verify_all(art: Path, rid: str):
    """Run the verifier exactly as stage_supplemental_dev_collections does, without unsealing."""
    w2e._verify_supplemental_root_completeness(art)
    out = []
    for cdir, c_rid, _h, _m in w2e._expand_collection_chunks(art, rid, None):
        out.append(w2e._verify_chunk_manifest(cdir, c_rid))
    return out


class Base(unittest.TestCase):
    def setUp(self):
        self.td = tempfile.TemporaryDirectory()
        self.root = Path(self.td.name)

    def tearDown(self):
        self.td.cleanup()

    def art(self, name="art", **kw) -> Path:
        a = self.root / name
        build(a, R2, **kw)
        return a

    def assertRejected(self, art: Path, rid: str = R2, code: str | None = None):
        with self.assertRaises(SystemExit) as ctx:
            verify_all(art, rid)
        if code:
            self.assertIn(code, str(ctx.exception))
        return str(ctx.exception)

    def stage(self, art: Path, rid: str = R2):
        work = self.root / ("work-" + art.name)
        (work / "plain").mkdir(parents=True, exist_ok=True)
        fake = FakeUnseal()
        m = w2e.stage_supplemental_dev_collections([(art, rid, None)], work, fake, b"k")
        return m, fake


class NormalRun(Base):
    def test_normal_accepts_matching_run(self):
        a = self.art(resumed_count=0)
        self.assertEqual(len(verify_all(a, R2)), 13)
        m, fake = self.stage(a)
        self.assertEqual(m["oosRowsSeen"], 0)
        self.assertEqual(set(fake.calls), {R2})

    def test_normal_rejects_foreign_chunk_run(self):
        a = self.art(resumed_count=0, chunk_run_ids={3: R1})
        self.assertRejected(a, code="MXM_WAVE2_COLLECTION_MANIFEST_NOT_SEALED_FOR_RUN")

    def test_normal_top_flag_false_with_foreign_rejected(self):
        a = self.art(resumed_count=0, top_flag=False, chunk_run_ids={0: R1})
        self.assertRejected(a, code="MXM_WAVE2_COLLECTION_MANIFEST_NOT_SEALED_FOR_RUN")

    def test_flat_legacy_foreign_rejected_unchanged(self):
        d = self.root / "flat"
        d.mkdir()
        (d / "manifest.json").write_text(json.dumps({"sealed": True, "runId": R1, "status": {"complete": True}}))
        write_sums(d)
        with self.assertRaises(SystemExit) as ctx:
            w2e._verify_chunk_manifest(d, R2)
        self.assertIn("NOT_SEALED_FOR_RUN", str(ctx.exception))


class LegitimateResume(Base):
    def test_resumed_51848628701_like_accepted_and_staged(self):
        a = self.art(resumed_count=11)
        res = verify_all(a, R2)
        self.assertEqual(len(res), 13)
        m, fake = self.stage(a)
        self.assertEqual(m["runs"][0]["runId"], R2)
        self.assertEqual(m["runs"][0]["chunkCount"], 13)
        self.assertEqual(m["oosRowsSeen"], 0)
        # resumed chunks unsealed under the prior sealing run id, fresh chunks under the dispatched run id
        self.assertIn(R1, fake.calls)
        self.assertIn(R2, fake.calls)
        self.assertEqual(set(fake.calls), {R1, R2})

    def test_declared_prior_run_id_matching_accepted(self):
        a = self.art(resumed_count=11)
        cm = load(a / "chunk-manifest.json")
        cm["priorRunId"] = R1
        save(a / "chunk-manifest.json", cm)
        reseal_root(a)
        self.assertEqual(len(verify_all(a, R2)), 13)


class AdversarialResume(Base):
    def test_foreign_third_run_rejected_even_if_resumed(self):
        a = self.art(resumed_count=11)
        cm = load(a / "chunk-manifest.json")
        cm["priorRunId"] = R1
        save(a / "chunk-manifest.json", cm)
        cdir = a / "chunk-003"
        man = load(cdir / "manifest.json")
        man["runId"] = R3
        save(cdir / "manifest.json", man)
        write_sums(cdir)
        reseal_root(a)
        self.assertRejected(a, code="MXM_WAVE2_RESUMED_CHUNK_RUN_ID_NOT_DECLARED_PRIOR")

    def test_foreign_third_run_without_declared_prior_rejected_when_envelope_differs(self):
        # Real schema has no priorRunId: a manifest runId rewritten to R3 no longer matches the
        # run-bound envelope header (workflowRunId = sealing run) -> rejected.
        a = self.art(resumed_count=11, chunk_run_ids={3: R3})
        cdir = a / "chunk-003"
        man = load(cdir / "manifest.json")
        man["runId"] = "51809999999"
        save(cdir / "manifest.json", man)
        write_sums(cdir)
        reseal_root(a)
        self.assertRejected(a, code="MXM_WAVE2_RESUMED_CHUNK_ENVELOPE_RUN_MISMATCH")

    def test_top_flag_false_missing_or_non_bool_rejected(self):
        for bad in (False, None, "true", 1, "True"):
            with self.subTest(bad=bad):
                a = self.art(name=f"art-{bad!r}", resumed_count=11, top_flag=False)
                cm = load(a / "chunk-manifest.json")
                if bad is None:
                    cm.pop("resumedFromPriorArtifact")
                else:
                    cm["resumedFromPriorArtifact"] = bad
                save(a / "chunk-manifest.json", cm)
                reseal_root(a)
                msg = self.assertRejected(a)
                self.assertTrue("NOT_SEALED_FOR_RUN" in msg or "TOP_FLAG_INVALID" in msg, msg)

    def test_declared_prior_missing_empty_or_equal_dispatched_rejected(self):
        for bad in ("", R2, 51803373440, "abc", None):
            with self.subTest(bad=bad):
                a = self.art(name=f"p-{bad!r}", resumed_count=11)
                cm = load(a / "chunk-manifest.json")
                cm["priorRunId"] = bad
                save(a / "chunk-manifest.json", cm)
                reseal_root(a)
                self.assertRejected(a, code="MXM_WAVE2_RESUMED_PRIOR_RUN_ID_INVALID")

    def test_declared_prior_different_from_chunk_rejected(self):
        a = self.art(resumed_count=11)
        cm = load(a / "chunk-manifest.json")
        cm["priorRunId"] = R3
        save(a / "chunk-manifest.json", cm)
        reseal_root(a)
        self.assertRejected(a, code="MXM_WAVE2_RESUMED_CHUNK_RUN_ID_NOT_DECLARED_PRIOR")

    def test_tampered_chunk_manifest_rejected(self):
        a = self.art(resumed_count=11)
        p = a / "chunk-002" / "manifest.json"
        p.write_text(p.read_text() + " ")
        self.assertRejected(a, code="SHA256SUMS_MISMATCH")

    def test_tampered_payload_rejected(self):
        a = self.art(resumed_count=11)
        p = sorted((a / "chunk-004" / "sealed").iterdir())[0]
        p.write_bytes(p.read_bytes() + b"x")
        self.assertRejected(a, code="SHA256SUMS_MISMATCH")

    def test_tampered_top_manifest_rejected(self):
        a = self.art(resumed_count=11)
        p = a / "chunk-manifest.json"
        p.write_text(p.read_text().replace('"resumed": false', '"resumed": true', 1))
        self.assertRejected(a, code="SHA256SUMS_MISMATCH")

    def test_missing_root_sums_entry_for_payload_rejected(self):
        a = self.art(resumed_count=11)
        victim = sorted((a / "chunk-005" / "sealed").iterdir())[0].relative_to(a).as_posix()
        lines = [l for l in (a / "SHA256SUMS").read_text().splitlines() if not l.endswith("./" + victim)]
        (a / "SHA256SUMS").write_text("\n".join(lines) + "\n")
        self.assertRejected(a, code="MXM_WAVE2_RESUMED_CHUNK_NOT_COVERED_BY_ROOT_SHA256SUMS")

    def test_missing_root_sums_entry_for_chunk_manifest_rejected(self):
        a = self.art(resumed_count=11)
        lines = [l for l in (a / "SHA256SUMS").read_text().splitlines() if not l.endswith("./chunk-006/manifest.json")]
        (a / "SHA256SUMS").write_text("\n".join(lines) + "\n")
        self.assertRejected(a, code="SHA256SUMS_MISMATCH")

    def test_top_level_run_id_mismatch_rejected(self):
        a = self.art(resumed_count=11)
        cm = load(a / "chunk-manifest.json")
        cm["runId"] = R1
        save(a / "chunk-manifest.json", cm)
        reseal_root(a)
        self.assertRejected(a, code="MXM_WAVE2_COLLECTION_TOP_MANIFEST_NOT_SEALED_FOR_RUN")

    def test_dispatched_run_id_mismatch_rejected(self):
        # verifier invoked for a different dispatched run: fresh chunks carry R2 != R3 and are not resumed
        a = self.art(resumed_count=11)
        # rejected fail-closed (fresh chunks carry R2, which is neither R3 nor marked resumed)
        self.assertRejected(a, rid=R3)

    def test_resumed_chunk_incomplete_rejected(self):
        a = self.art(resumed_count=11)
        cdir = a / "chunk-001"
        man = load(cdir / "manifest.json")
        man["status"]["complete"] = False
        save(cdir / "manifest.json", man)
        write_sums(cdir)
        reseal_root(a)
        self.assertRejected(a, code="MXM_WAVE2_COLLECTION_NOT_COMPLETE_D1_OR_D2")

    def test_resumed_chunk_entry_incomplete_rejected(self):
        a = self.art(resumed_count=11)
        cm = load(a / "chunk-manifest.json")
        cm["chunks"][1]["complete"] = False
        save(a / "chunk-manifest.json", cm)
        reseal_root(a)
        self.assertRejected(a, code="INCOMPLETE")

    def test_resumed_chunk_oos_window_rejected(self):
        a = self.art(resumed_count=11)
        cdir = a / "chunk-010"
        man = load(cdir / "manifest.json")
        man["status"]["plan"]["endMs"] = w2e.ANNUAL_UNTIL + w2e.HOUR
        save(cdir / "manifest.json", man)
        write_sums(cdir)
        reseal_root(a)
        work = self.root / "w-oos"
        (work / "plain").mkdir(parents=True)
        with self.assertRaises(SystemExit) as ctx:
            w2e.stage_supplemental_dev_collections([(a, R2, None)], work, FakeUnseal(), b"k")
        self.assertIn("OOS", str(ctx.exception))

    def test_resumed_chunk_oos_rows_seen_rejected(self):
        for bad in (1, False, "0"):
            with self.subTest(bad=bad):
                a = self.art(name=f"oos-{bad!r}", resumed_count=11)
                cdir = a / "chunk-007"
                man = load(cdir / "manifest.json")
                man["status"]["oos_rows_seen"] = bad
                save(cdir / "manifest.json", man)
                write_sums(cdir)
                reseal_root(a)
                self.assertRejected(a, code="OOS_BOUNDARY_VIOLATION")

    def test_chunk_marked_not_resumed_carrying_prior_run_rejected(self):
        a = self.art(resumed_count=11, entry_resumed={4: False})
        self.assertRejected(a, code="MXM_WAVE2_RESUMED_CHUNK_NOT_MARKED_RESUMED")

    def test_chunk_resumed_flag_non_bool_rejected(self):
        for bad in ("true", 1, None):
            with self.subTest(bad=bad):
                a = self.art(name=f"e-{bad!r}", resumed_count=11, entry_resumed={4: bad})
                self.assertRejected(a, code="MXM_WAVE2_RESUMED_CHUNK_NOT_MARKED_RESUMED")

    def test_fresh_chunk_marked_resumed_but_sealed_by_dispatched_is_normal(self):
        # resumed flag true with runId == dispatched is not a foreign chunk: normal path, accepted.
        a = self.art(resumed_count=11, entry_resumed={12: True})
        self.assertEqual(len(verify_all(a, R2)), 13)

    def test_envelope_bound_to_other_run_rejected(self):
        a = self.art(resumed_count=11)
        cdir = a / "chunk-008"
        man = load(cdir / "manifest.json")
        rel, meta = sorted(man["files"].items())[0]
        sp = cdir / meta["sealed"]
        env = json.loads(sp.read_bytes())
        env["workflowRunId"] = R3
        sp.write_bytes(json.dumps(env, sort_keys=True).encode())
        meta["sealedSha256"] = sha(sp.read_bytes())
        save(cdir / "manifest.json", man)
        write_sums(cdir)
        reseal_root(a)
        self.assertRejected(a, code="MXM_WAVE2_RESUMED_CHUNK_ENVELOPE_RUN_MISMATCH")

    def test_chunk_run_id_non_string_or_malformed_rejected(self):
        for bad in (51803373440, "5180337344a", ""):
            with self.subTest(bad=bad):
                a = self.art(name=f"r-{bad!r}", resumed_count=11)
                cdir = a / "chunk-009"
                man = load(cdir / "manifest.json")
                man["runId"] = bad
                save(cdir / "manifest.json", man)
                write_sums(cdir)
                reseal_root(a)
                self.assertRejected(a, code="MXM_WAVE2_RESUMED_CHUNK_RUN_ID_INVALID")

    def test_unsealed_resumed_chunk_rejected(self):
        a = self.art(resumed_count=11)
        cdir = a / "chunk-000"
        man = load(cdir / "manifest.json")
        man["sealed"] = False
        save(cdir / "manifest.json", man)
        write_sums(cdir)
        reseal_root(a)
        self.assertRejected(a, code="NOT_SEALED_FOR_RUN")


@unittest.skipUnless(REAL_RESUME.is_dir(), "real 51848628701 artifact not available locally")
class RealArtifact(unittest.TestCase):
    def test_real_resume_51848628701_metadata_accepted_without_decryption(self):
        cm = load(REAL_RESUME / "chunk-manifest.json")
        self.assertIs(cm["resumedFromPriorArtifact"], True)
        self.assertNotIn("priorRunId", cm)
        self.assertNotIn("runId", cm)
        self.assertEqual([e["resumed"] for e in cm["chunks"]], [True] * 11 + [False] * 2)
        res = verify_all(REAL_RESUME, R2)
        self.assertEqual(len(res), 13)
        self.assertEqual([m["runId"] for _s, m, _st in res], [R1] * 11 + [R2] * 2)
        for _s, m, _st in res:
            ch = {"rid": R2, "manifest": m}
            self.assertEqual(w2e._chunk_seal_run_id(ch), m["runId"])

    def test_real_resume_rejected_for_other_dispatched_run(self):
        with self.assertRaises(SystemExit):
            verify_all(REAL_RESUME, R3)

    @unittest.skipUnless(REAL_NORMAL.is_dir(), "real 51803493962 artifact not available locally")
    def test_real_normal_51803493962_accepted(self):
        cm = load(REAL_NORMAL / "chunk-manifest.json")
        self.assertIs(cm["resumedFromPriorArtifact"], False)
        self.assertEqual(len(verify_all(REAL_NORMAL, R3)), 13)


if __name__ == "__main__":
    unittest.main()
