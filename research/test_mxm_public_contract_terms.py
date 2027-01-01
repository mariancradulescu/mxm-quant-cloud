"""D3b public contract terms: allowlist-only clear output, whole-tree leak guard, pinned API provenance,
sealed Dev bars, OOS source guard (network-free; synthetic data and the repository test RSA key only)."""
from __future__ import annotations

import hashlib, io, json, os, shutil, sys, tempfile, unittest, zipfile
from contextlib import redirect_stderr
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import mxm_public_contract_terms as pct  # noqa: E402
from research import mxm_wave2_readonly_collect as col  # noqa: E402
from research.test_mxm_wave2_hooks import DAY, START, SY, FakeBroker, test_key as _new_test_key  # noqa: E402

_KEY = _new_test_key()  # one RSA test key per module (test_key() generates a fresh key on every call)


def test_key():
    return _KEY

ACCOUNT_ID = 44556677
H = 3_600_000
DEV_END = 1_759_276_800_000          # 2025-10-01T00:00:00Z
BAR_2300 = 1_759_273_200_000         # 2025-09-30T23:00:00Z (closes exactly at the frontier -> allowed)
BAR_2330 = 1_759_275_000_000         # 2025-09-30T23:30:00Z (closes after the frontier -> OOS)
SRC_HDR = "open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks"


def _sha(b: bytes) -> str:
    return hashlib.sha256(b).hexdigest()


def _code(cm) -> str:
    return str(cm.exception)


def _other_key() -> bytes:
    from cryptography.hazmat.primitives import serialization
    from cryptography.hazmat.primitives.asymmetric import rsa
    k = rsa.generate_private_key(public_exponent=65537, key_size=2048)
    return k.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8,
                           serialization.NoEncryption())


class LevBroker(FakeBroker):
    def roster(self):
        r = super().roster()
        self.base_asset_ids = {s: 3 for s in SY}
        return r

    def symbol_details(self, ids):
        out = super().symbol_details(ids)
        for d in out:
            d.leverageId, d.slDistance, d.tpDistance, d.distanceSetIn = 7, 10, 10, 1
        return out

    def dynamic_leverage(self, lid):
        return {"leverageId": lid, "tiers": [{"volumeWire": 1_000_000, "leverageWire": 3000}]}

    def forbidden_public_values(self):
        return [ACCOUNT_ID]


def _terms_base():
    return pct.build_public_terms({"symbols": [{"symbol": "EURUSD", "symbolId": 1, "minVolume": 100000}]})


class D3bTest(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="d3b-"))
        self.fh = self.tmp / pct.FORBIDDEN_HASHES_FILE

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _run(self, name, fake, mode="public_contract_terms"):
        from research.custody_new import emit_public
        rec = self.tmp / ("rec-" + name)
        emit_public(test_key(), rec, "987654321")
        out = self.tmp / name
        plan = {"mode": mode, "symbols": ["EURUSD", "XAUUSD"], "startMs": START, "endMs": START + DAY, "readOnly": True}
        env = {"MXM_WAVE2_PLAN": json.dumps(plan), "GITHUB_RUN_ID": "987654321", "GITHUB_ACTIONS": "true",
               "RUNNER_TEMP": str(self.tmp)}
        with mock.patch.dict(os.environ, env), mock.patch.object(col, "ReadOnlyBroker", fake), redirect_stderr(io.StringIO()):
            return col.main(["--recipient", str(rec), "--out", str(out)]), out

    def _guard(self, root, profile="collection", fh="default"):
        with redirect_stderr(io.StringIO()):
            return pct.check_tree(root, profile, self.fh if fh == "default" else fh)

    def test_d3b_emits_allowlisted_clear_terms_and_keeps_sealed_envelope(self):
        rc, out = self._run("ok", LevBroker)
        self.assertEqual(rc, 0)
        self.assertTrue((out / "sealed" / "contract_specs.json.sealed").is_file())
        doc = json.loads((out / pct.PUBLIC_TERMS_FILE).read_text())
        pct.validate_public_terms(doc, [ACCOUNT_ID])
        row = doc["symbols"][0]
        self.assertEqual(row["slDistance"], 10)
        self.assertEqual(row["baseAsset"], "EUR")
        self.assertNotIn("dynamicLeverageTiers", row)  # m-10: tiers SEALED
        self.assertEqual(doc["marginAsset"], "EUR")
        self.assertIn(pct.PUBLIC_TERMS_FILE, (out / "SHA256SUMS").read_text())
        self.assertIn(pct._fhash(ACCOUNT_ID), self.fh.read_text().split())   # hashes in RUNNER_TEMP, not in out
        self.assertFalse(any(p.name == pct.FORBIDDEN_HASHES_FILE for p in out.rglob("*")))
        self.assertEqual(self._guard(out), 0)
        # INF-1: the sealed collection-status carries no account identifier
        from research.custody import unseal_new
        st = unseal_new((out / "sealed" / "collection-status.json.sealed").read_bytes(), test_key(), "987654321")
        self.assertNotIn(b"forbiddenPublicValues", st)
        self.assertNotIn(str(ACCOUNT_ID).encode(), st)

    def test_collection_guard_requires_forbidden_hashes_when_terms_present(self):
        rc, out = self._run("nofh", LevBroker)
        self.assertEqual(rc, 0)
        self.assertEqual(self._guard(out, fh=self.tmp / "missing.txt"), 1)
        self.assertFalse((out / pct.PUBLIC_TERMS_FILE).exists())
        self.assertTrue((out / "sealed" / "contract_specs.json.sealed").is_file())  # sealed custody untouched

    def test_d3_lane_unchanged_writes_no_clear_file(self):
        rc, out = self._run("d3", LevBroker, mode="contract_specs")
        self.assertEqual(rc, 0)
        self.assertFalse((out / "public").exists())
        self.assertEqual(self._guard(out, fh=None), 0)

    def test_guard_rejects_unknown_keys_tokens_account_ids_nonfinite(self):
        base = _terms_base()
        pct.validate_public_terms(base)
        s0 = base["symbols"][0]
        bad = [dict(base, ctidTraderAccountId=1),
               dict(base, symbols=[dict(s0, balance=5)]),
               dict(base, symbols=[dict(s0, minCommissionAsset="eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.abcdefghijk")]),
               dict(base, symbols=[dict(s0, minCommissionAsset="A1b2C3d4E5f6G7h8I9j0K1l2M3")]),
               dict(base, symbols=[dict(s0, maxExposure=ACCOUNT_ID)]),
               dict(base, symbols=[dict(s0, measurementUnits="QwErTyUiOpSdFgHjKlZxCvBnMqWeRtYuIoP")]),  # MIN-6 (A3)
               dict(base, symbols=[dict(s0, swapLong=float("nan"))]),                        # INF-4 (A8)
               dict(base, symbols=[dict(s0, swapShort=float("inf"))]),
               dict(base, symbols=[dict(s0, expectedMarginAtMinVolume={"buyMargin": "abc"})]),  # P1a
               dict(base, symbols=[dict(s0, expectedMarginAtMinVolume={"buyMargin": "NaN"})]),
               dict(base, symbols=[dict(s0, holidays=[{"name": "Day %d" % ACCOUNT_ID}])])]      # A2
        for b in bad:
            with self.assertRaises(pct.PublicTermsLeak):
                pct.validate_public_terms(b, [ACCOUNT_ID])

    def _terms_file(self, doc, root=None):
        root = root or (self.tmp / "x")
        p = root / "chunk-000" / pct.PUBLIC_TERMS_FILE
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text(doc if isinstance(doc, str) else json.dumps(doc))
        self.fh.write_text("")
        return root, p

    def test_check_tree_deletes_leaking_file(self):
        root, p = self._terms_file({"schema": pct.PUBLIC_TERMS_SCHEMA, "accessToken": "x"})
        self.assertEqual(self._guard(root), 1)
        self.assertFalse(p.exists())

    def test_check_tree_fails_closed_on_any_exception(self):  # MIN-1 (P1a InvalidOperation, P1b RecursionError)
        base = _terms_base()
        base["symbols"][0]["expectedMarginAtMinVolume"] = {"buyMargin": "abc", "sellMargin": "1"}
        for payload in (json.dumps(base), "[" * 100_000 + "]" * 100_000, b"\xff\xfe".decode("latin-1")):
            root, p = self._terms_file(payload)
            self.assertEqual(self._guard(root), 1)
            self.assertFalse(p.exists())
        with mock.patch.object(pct, "validate_public_terms", side_effect=ArithmeticError("x")):
            root, p = self._terms_file(_terms_base())
            self.assertEqual(self._guard(root), 1)
            self.assertFalse(p.exists())

    def test_check_tree_identity_hashes_on_tree(self):  # MIN-3 (A1/A2) on check-tree
        for doc in (dict(_terms_base(), symbols=[dict(_terms_base()["symbols"][0], maxExposure=ACCOUNT_ID)]),
                    dict(_terms_base(), symbols=[dict(_terms_base()["symbols"][0],
                                                      holidays=[{"name": "Day %d" % ACCOUNT_ID}])])):
            root, p = self._terms_file(doc)
            pct.record_forbidden_values([ACCOUNT_ID], self.fh)
            self.assertEqual(self._guard(root), 1)
            self.assertFalse(p.exists())
        root, p = self._terms_file(_terms_base())
        pct.record_forbidden_values([ACCOUNT_ID], self.fh)
        self.assertEqual(self._guard(root), 0)

    def test_stray_public_file_rejected(self):  # T7-09
        root, p = self._terms_file(_terms_base())
        stray = root / "chunk-000" / "public" / "evil.txt"
        stray.write_text("hello")
        self.assertEqual(self._guard(root), 1)
        self.assertFalse(stray.exists())
        self.assertFalse(p.exists())

    def test_whole_tree_allowlist_public_upload(self):  # MIN-2 (P2a) + no clear bars CSV anywhere
        for name, body in (("collection-status.json", '{"ctidTraderAccountId": 1, "accessToken": "x"}'),
                           (".env", "A=1"), ("key.pem", "-----BEGIN PRIVATE KEY-----"),
                           ("public/public_dev_bars__SOLUSD-H1.csv", ",".join(pct.DEV_BARS_HEADER) + "\n"),
                           ("sealed/dev_bars__SOLUSD-H1.csv", ",".join(pct.DEV_BARS_HEADER) + "\n")):
            root = self.tmp / ("pu-" + name.replace("/", "_"))
            ok = root / "revision.txt"
            ok.parent.mkdir(parents=True)
            ok.write_text("a" * 40 + "\n")
            f = root / name
            f.parent.mkdir(parents=True, exist_ok=True)
            f.write_text(body)
            self.assertEqual(self._guard(root, "public-upload"), 1, name)
            self.assertFalse(f.exists())
            self.assertFalse(ok.exists())  # public-upload deletes everything on failure

    def test_collection_profile_matches_real_layout_and_rejects_plain(self):
        root = self.tmp / "coll"
        env = b'{"ciphertext": "QUJD", "namespace": "MXM_NEW_PEPPERSTONE_READ_ONLY_SOURCE"}'
        for rel in ("revision.txt", "SHA256SUMS", "chunk-manifest.json", "chunk-000/manifest.json",
                    "chunk-000/SHA256SUMS", "chunk-000/sealed/bars__GER40-F-H1.csv.sealed",
                    "chunk-001/sealed/bars__AAPL.US-coverage.json.sealed", "chunk-012/sealed/gaps__US500-D4.json.sealed",
                    "chunk-000/sealed/collection-status.json.sealed", "chunk-000/sealed/contract_specs.json.sealed"):
            p = root / rel
            p.parent.mkdir(parents=True, exist_ok=True)
            p.write_bytes(env if rel.endswith(".sealed") else b"x\n")
        self.assertEqual(self._guard(root, fh=None), 0)
        plain = root / "chunk-000" / "sealed" / "bars__SOLUSD-H1.csv.sealed"
        plain.write_text(SRC_HDR + "\n")
        self.assertEqual(self._guard(root, fh=None), 1)
        self.assertFalse(plain.exists())
        stray = root / "chunk-000" / "bars" / "SOLUSD-H1.csv"
        stray.parent.mkdir()
        stray.write_text(SRC_HDR + "\n")
        self.assertEqual(self._guard(root, fh=None), 1)
        self.assertFalse(stray.exists())
        self.assertTrue((root / "chunk-000" / "sealed" / "contract_specs.json.sealed").exists())


def _pin(zp: Path, run_id: int, purpose: str, **extra) -> dict:
    d = {"purpose": purpose, "name": "mxm-broker-readonly-collection", "runId": run_id, "headBranch": "main",
         "headSha": "a" * 40, "digest": _sha(zp.read_bytes())}
    d.update(extra)
    return d


class DecryptExistingTest(unittest.TestCase):
    AID = "17000000001"
    RUN = "51803212634"

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="d3b-dec-"))
        from research.custody_new import derive_recipient
        self.key = test_key()
        self.public, self.fp = derive_recipient(self.key)
        self.specs = {"schema": "mxm.wave2.contract-specs.v2", "termsStatus": "TERMS_CAPTURED",
                      "account": {"depositAsset": "EUR"},
                      "symbols": [{"symbol": "EURUSD", "symbolId": 1, "minVolume": 100000}]}
        self.zip = self._zip(self.specs)
        self.fh = self.tmp / pct.FORBIDDEN_HASHES_FILE

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _zip(self, specs, name="a.zip", man_run=None, plain_sha=None, recipient=None):
        from research.custody import seal_new
        plain = json.dumps(specs).encode()
        blob = seal_new(plain, self.public, self.RUN)
        if recipient is not None:
            env = json.loads(blob)
            env["recipient"] = recipient
            blob = json.dumps(env, sort_keys=True).encode()
        man = {"runId": man_run or self.RUN, "sealed": True, "files": {"contract_specs.json": {
            "plainSha256": plain_sha or _sha(plain), "sealed": "sealed/contract_specs.json.sealed",
            "sealedSha256": _sha(blob)}}}
        zp = self.tmp / name
        with zipfile.ZipFile(zp, "w") as z:
            z.writestr("chunk-000/sealed/contract_specs.json.sealed", blob)
            z.writestr("chunk-000/manifest.json", json.dumps(man))
        self.plain_digest = _sha(plain)
        return zp

    def _dec(self, zp=None, aid=None, pins="synthetic", key=None, **kw):
        zp = zp or self.zip
        aid = aid or self.AID
        if pins == "synthetic":
            pins = {aid: _pin(zp, int(self.RUN), "contract_specs")}
        kw.setdefault("expected_recipient", self.fp)
        with mock.patch.dict(os.environ, {"R3_CUSTODY_PRIVATE_KEY_PEM": (key or self.key).decode()}):
            return pct.decrypt_existing(zp, aid, self.tmp / "out", pins=pins, forbidden_hashes=self.fh, **kw)

    def _fails(self, code, **kw):
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            self._dec(**kw)
        self.assertEqual(_code(cm), code)
        self.assertFalse((self.tmp / "out").exists())

    def test_decrypt_publishes_only_allowlisted_terms_and_leaves_archive_untouched(self):
        before = _sha(self.zip.read_bytes())
        files = self._dec(expected_plain_prefix=self.plain_digest[:8])
        self.assertEqual(len(files), 1)
        doc = json.loads(files[0].read_text())
        pct.validate_public_terms(doc)
        self.assertEqual(doc["sourceRunId"], int(self.RUN))
        self.assertTrue(self.fh.is_file())
        with redirect_stderr(io.StringIO()):
            self.assertEqual(pct.check_tree(self.tmp / "out", "public-upload", self.fh), 0)
        self.assertEqual(_sha(self.zip.read_bytes()), before)
        self.assertNotIn("PRIVATE KEY", files[0].read_text())

    def test_forged_envelope_d1_rejected_by_pins(self):  # MAJ-1 (D1): encrypting to our public key proves nothing
        self._fails("ARTIFACT_NOT_PINNED", pins=None)                       # real pins, unknown id
        self._fails("ARTIFACT_DIGEST_PIN_MISMATCH", aid="17854659082", pins=None)  # real pinned id, forged zip
        self._fails("ARTIFACT_PURPOSE_MISMATCH", pins={self.AID: _pin(self.zip, int(self.RUN), "market_summary")})
        self._fails("ARTIFACT_DIGEST_PIN_MISMATCH",
                    pins={self.AID: _pin(self.zip, int(self.RUN), "contract_specs", digest="0" * 64)})
        self._fails("MANIFEST_RUN_ID_PIN_MISMATCH", pins={self.AID: _pin(self.zip, 51803212635, "contract_specs")})

    def test_installed_key_recipient_check_is_independent(self):  # T7-06
        self._fails("INSTALLED_KEY_RECIPIENT_MISMATCH", key=_other_key())

    def test_envelope_recipient_check_is_independent(self):  # T7-05
        zp = self._zip(self.specs, "r.zip", recipient="0" * 64)
        self._fails("ENVELOPE_RECIPIENT_MISMATCH", zp=zp)

    def test_manifest_plain_sha256_check(self):  # T7-07
        zp = self._zip(self.specs, "p.zip", plain_sha="f" * 64)
        self._fails("PLAIN_SHA256_MISMATCH", zp=zp)

    def test_pinned_plain_sha256_check(self):  # T7-08
        self._fails("PLAIN_SHA256_HARDCODED_MISMATCH",
                    pins={self.AID: _pin(self.zip, int(self.RUN), "contract_specs", plainSha256="e" * 64)})
        self._fails("PLAIN_SHA256_PREFIX_MISMATCH", expected_plain_prefix="zzzzzzzz")
        self._fails("ENVELOPE_RUN_BINDING_INVALID", zp=self._zip(self.specs, "m.zip", man_run=self.RUN + "x"),
                    pins={self.AID: dict(_pin(self.tmp / "m.zip", 0, "contract_specs"), runId=self.RUN + "x")})

    def test_terms_captured_gate(self):  # T7-13
        zp = self._zip(dict(self.specs, termsStatus="TERMS_PARTIAL"), "t.zip")
        self._fails("TERMS_NOT_CAPTURED", zp=zp)

    def test_identity_values_enforced_on_decrypt_path(self):  # MIN-3 (D2)
        specs = json.loads(json.dumps(self.specs))
        specs["account"]["ctidTraderAccountId"] = ACCOUNT_ID
        specs["symbols"][0]["maxExposure"] = ACCOUNT_ID
        self._fails("FORBIDDEN_IDENTITY_VALUE:maxExposure", zp=self._zip(specs, "d2.zip"))
        specs["symbols"][0].pop("maxExposure")
        specs["symbols"][0]["holidays"] = [{"name": "Day %d" % ACCOUNT_ID}]
        self._fails("FORBIDDEN_IDENTITY_VALUE:name", zp=self._zip(specs, "a2.zip"))
        specs["symbols"][0].pop("holidays")
        files = self._dec(zp=self._zip(specs, "ok.zip"))
        self.assertEqual(len(files), 1)
        self.assertIn(pct._fhash(ACCOUNT_ID), self.fh.read_text().split())
        self.assertNotIn(str(ACCOUNT_ID), files[0].read_text())

    def test_missing_key_fails_closed(self):
        with mock.patch.dict(os.environ, {"R3_CUSTODY_PRIVATE_KEY_PEM": ""}):
            with self.assertRaises(pct.PublicTermsLeak) as cm:
                pct.decrypt_existing(self.zip, self.AID, self.tmp / "o2", expected_recipient=self.fp,
                                     pins={self.AID: _pin(self.zip, int(self.RUN), "contract_specs")})
        self.assertEqual(_code(cm), "CUSTODY_KEY_MISSING")
        self.assertFalse((self.tmp / "o2").exists())


class ProvenanceTest(unittest.TestCase):
    REPO = "mariancradulescu/mxm-quant-cloud"

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="d3b-prov-"))
        self.zp = self.tmp / "z.zip"
        self.zp.write_bytes(b"PK-synthetic")
        self.pins = {"17000000002": _pin(self.zp, 51944482603, "market_summary")}
        self.art = {"id": 17000000002, "name": "mxm-broker-readonly-collection", "expired": False,
                    "digest": "sha256:" + _sha(self.zp.read_bytes()),
                    "workflow_run": {"id": 51944482603, "head_branch": "main", "head_sha": "a" * 40}}
        self.run = {"id": 51944482603, "path": pct.WORKFLOW_PATH, "workflow_id": pct.WORKFLOW_ID,
                    "status": "completed", "conclusion": "success", "head_branch": "main", "head_sha": "a" * 40,
                    "event": "workflow_dispatch", "repository": {"full_name": self.REPO},
                    "head_repository": {"full_name": self.REPO}}

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _v(self, art=None, run=None, purpose="market_summary", aid="17000000002", repo=None):
        return pct.verify_provenance(aid, purpose, art or self.art, run or self.run, repo or self.REPO, self.zp, self.pins)

    def test_good_provenance_passes(self):
        self.assertEqual(self._v()["runId"], 51944482603)

    def test_every_binding_is_enforced(self):
        wr = self.art["workflow_run"]
        cases = [
            ("ARTIFACT_NAME", dict(self.art, name="evil"), None),
            ("ARTIFACT_EXPIRED", dict(self.art, expired=True), None),
            ("ARTIFACT_API_DIGEST", dict(self.art, digest="sha256:" + "0" * 64), None),
            ("ARTIFACT_RUN_ID", dict(self.art, workflow_run=dict(wr, id=1)), None),
            ("ARTIFACT_HEAD_BRANCH", dict(self.art, workflow_run=dict(wr, head_branch="feat/x")), None),
            ("ARTIFACT_HEAD_SHA", dict(self.art, workflow_run=dict(wr, head_sha="b" * 40)), None),
            ("ARTIFACT_ID", dict(self.art, id=17000000003), None),
            ("RUN_ID", None, dict(self.run, id=2)),
            ("RUN_WORKFLOW_PATH", None, dict(self.run, path=".github/workflows/evil.yml")),
            ("RUN_WORKFLOW_ID", None, dict(self.run, workflow_id=1)),
            ("RUN_CONCLUSION", None, dict(self.run, conclusion="failure")),
            ("RUN_HEAD_BRANCH", None, dict(self.run, head_branch="feat/x")),
            ("RUN_HEAD_SHA", None, dict(self.run, head_sha="c" * 40)),
            ("RUN_EVENT", None, dict(self.run, event="pull_request")),
            ("RUN_REPOSITORY", None, dict(self.run, repository={"full_name": "x/y"})),
            ("RUN_HEAD_REPOSITORY", None, dict(self.run, head_repository={"full_name": "fork/mxm-quant-cloud"})),
        ]
        for code, art, run in cases:
            with self.assertRaises(pct.PublicTermsLeak, msg=code) as cm:
                self._v(art=art, run=run)
            self.assertEqual(_code(cm), "PROVENANCE_MISMATCH:" + code)
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            self._v(repo="fork/mxm-quant-cloud")
        self.assertEqual(_code(cm), "PROVENANCE_MISMATCH:REPOSITORY")
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            self._v(purpose="contract_specs")
        self.assertEqual(_code(cm), "ARTIFACT_PURPOSE_MISMATCH")
        self.zp.write_bytes(b"PK-tampered")
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            self._v()
        self.assertEqual(_code(cm), "ARTIFACT_DIGEST_PIN_MISMATCH")

    def test_cli_returns_nonzero_without_echo(self):
        (self.tmp / "a.json").write_text(json.dumps(self.art))
        (self.tmp / "r.json").write_text(json.dumps(self.run))
        err = io.StringIO()
        with redirect_stderr(err):
            rc = pct.main(["verify-provenance", "--artifact-id", "17000000002", "--purpose", "market_summary",
                           "--artifact-json", str(self.tmp / "a.json"), "--run-json", str(self.tmp / "r.json"),
                           "--zip", str(self.zp), "--repo", self.REPO])
        self.assertEqual(rc, 1)  # CLI uses the real pins: synthetic id is not pinned
        self.assertIn("ARTIFACT_NOT_PINNED", err.getvalue())

    def test_real_pins_are_complete_and_match_workflow_defaults(self):
        P = pct.PINNED_ARTIFACTS
        self.assertEqual({k for k, v in P.items() if v["purpose"] == "contract_specs"}, {"17854659082"})
        ms = {k for k, v in P.items() if v["purpose"] == "market_summary"}
        self.assertEqual(ms, {"17922364931", "17933288218", "17943789246", "17940033755", "18348080033"})
        for v in P.values():
            self.assertRegex(v["digest"], r"^[0-9a-f]{64}$")
            self.assertRegex(v["headSha"], r"^[0-9a-f]{40}$")
            self.assertEqual((v["headBranch"], v["name"]), ("main", "mxm-broker-readonly-collection"))
        self.assertEqual(P["17854659082"]["plainSha256"], pct.EXPECTED_PLAIN_SHA256["17854659082"])
        wf = (ROOT / ".github" / "workflows" / "mxm-broker-readonly-collection.yml").read_text()
        self.assertIn('IN_ARTIFACT_IDS="%s"' % ",".join(["17922364931", "17933288218", "17943789246", "17940033755"]), wf)
        self.assertIn("verify-provenance", wf)
        self.assertIn("--profile public-upload", wf)
        self.assertNotIn("set -x", wf)


def _bars_zip(tmp: Path, rows, run="51944482603", name="z.zip", sym="SOLUSD"):
    from research.custody import seal_new
    from research.custody_new import derive_recipient
    public, _ = derive_recipient(test_key())
    plain = ("\n".join([SRC_HDR] + rows) + "\n").encode()
    blob = seal_new(plain, public, run)
    man = {"runId": run, "status": {"symbolIds": {sym: 2083}},
           "files": {"bars/%s-H1.csv" % sym: {"plainSha256": _sha(plain), "sealedSha256": _sha(blob)}}}
    zp = tmp / name
    with zipfile.ZipFile(zp, "w") as z:
        z.writestr("chunk-000/sealed/bars__%s-H1.csv.sealed" % sym, blob)
        z.writestr("chunk-000/manifest.json", json.dumps(man))
    return zp


def _row(o, b=1.0, a=1.01, bo=None):
    bo = b if bo is None else bo
    hi, lo = max(b, bo), min(b, bo)
    return "%d,%r,%r,%r,%r,%r,%r,%r,%r,1,1" % (o, bo, hi, lo, b, a, max(a, hi + 0.01), min(a, lo + 0.01), a)


class MarketSummaryTest(unittest.TestCase):
    AID = "17922364931"

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="d3b-ms-"))
        from research.custody_new import derive_recipient
        self.fp = derive_recipient(test_key())[1]

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _ms(self, zp, ref, start, emit=False, pins="synthetic", run_env="424242", out="out", aid=None):
        aid = aid or self.AID
        if pins == "synthetic":
            pins = {aid: _pin(zp, 51944482603, "market_summary")}
        env = {"R3_CUSTODY_PRIVATE_KEY_PEM": test_key().decode(), "GITHUB_RUN_ID": run_env}
        with mock.patch.dict(os.environ, env):
            return pct.market_summary([(aid, zp)], self.tmp / out, ref, start, expected_recipient=self.fp,
                                      emit_dev_bars=emit, pins=pins)

    def _series(self):
        ref, start = 1_730_332_800_000, 1_727_740_800_000
        rows, o, px = [], start, 1.0
        while o + H <= ref + 5 * H:
            px *= 1.001 if (o // H) % 2 else 0.9995
            rows.append("%d,%f,%f,%f,%f,%f,%f,%f,%f,1,1" % (o, px, px, px, px, px + 0.01, px + 0.01, px + 0.01, px + 0.01))
            o += H
        return rows, ref, start

    def test_market_summary_aggregates_only_and_seals_dev_bars(self):  # MAJ-3 / INF-6
        rows, ref, start = self._series()
        zp = _bars_zip(self.tmp, rows)
        dst = self._ms(zp, ref, start, emit=True)
        doc = json.loads(dst.read_text())
        pct.validate_market_summary(doc)
        sol = {r["symbolName"]: r for r in doc["symbols"]}["SOLUSD"]
        self.assertLess(sol["refBarOpenMs"] + H, ref)
        self.assertEqual(sol["sigma1h_24_barCount"], 25)
        self.assertEqual(sol["coverage"], "WINDOW_COVERED")
        self.assertIsNotNone(sol["sigma1h_24"])
        self.assertGreater(sol["meanSpreadBps30d"], 0)
        self.assertIs(doc["rawBarsPublished"], False)
        self.assertIs(doc["devBarsSealed"], True)
        self.assertEqual(doc["devBarsSealedFiles"], 1)
        out = self.tmp / "out"
        self.assertEqual([p for p in out.rglob("*.csv")], [])  # no clear bars anywhere
        for p in out.rglob("*"):
            if p.is_file():
                self.assertNotIn(b"bid_o", p.read_bytes())
        sealed = out / "sealed" / "dev_bars__SOLUSD-H1.csv.sealed"
        from research.custody import unseal_new
        text = unseal_new(sealed.read_bytes(), test_key(), "424242").decode()
        self.assertGreater(pct.validate_dev_bars_csv(text, "SOLUSD"), 700)
        man = json.loads((out / pct.SEALED_DEV_BARS_MANIFEST).read_text())
        self.assertEqual(man["files"]["dev_bars__SOLUSD-H1.csv.sealed"]["plainSha256"], _sha(text.encode()))
        foreign = self.tmp / "foreign"
        shutil.copytree(out, foreign)
        with redirect_stderr(io.StringIO()):
            self.assertEqual(pct.check_tree(out, "public-upload", None, expected_recipient=self.fp), 0)
            # sealed to a recipient other than the custody fingerprint 89ff6cd3... -> whole upload deleted
            self.assertEqual(pct.check_tree(foreign, "public-upload", None), 1)
        self.assertEqual([p for p in foreign.rglob("*") if p.is_file()], [])
        with self.assertRaises(pct.PublicTermsLeak):
            pct.validate_market_summary(dict(doc, rawBarsPublished=True))
        with self.assertRaises(pct.PublicTermsLeak):
            pct.validate_market_summary(dict(doc, rawBars=[1]))

    def test_without_emit_nothing_sealed_and_flags_false(self):
        rows, ref, start = self._series()
        doc = json.loads(self._ms(_bars_zip(self.tmp, rows), ref, start, emit=False).read_text())
        self.assertIs(doc["rawBarsPublished"], False)
        self.assertIs(doc["devBarsSealed"], False)
        self.assertEqual(doc["devBarsSealedFiles"], 0)
        self.assertFalse((self.tmp / "out" / "sealed").exists())
        self.assertEqual({r["symbolName"]: r for r in doc["symbols"]}["EURUSD"]["coverage"],
                         "NO_BARS_BEFORE_REF_IN_INPUT_ARTIFACTS")
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            self._ms(_bars_zip(self.tmp, rows, name="y.zip"), 1_760_000_000_000, start, out="o2")
        self.assertEqual(_code(cm), "REF_DATE_OUTSIDE_DEV")

    def test_oos_source_guard_frontier(self):  # MAJ-2: real source guard, T7-02 / T7-03
        start = DEV_END - 40 * H
        ok_rows = [_row(o) for o in range(DEV_END - 30 * H, BAR_2300 + H, H)]
        dst = self._ms(_bars_zip(self.tmp, ok_rows, name="ok.zip"), DEV_END, start, emit=True)
        self.assertTrue(dst.is_file())  # 2025-09-30T23:00Z bar accepted
        for i, o in enumerate((DEV_END, BAR_2330, DEV_END + H)):
            for emit in (False, True):
                zp = _bars_zip(self.tmp, ok_rows + [_row(o)], name="oos%d%d.zip" % (i, emit))
                with self.assertRaises(pct.PublicTermsLeak) as cm:
                    self._ms(zp, DEV_END, start, emit=emit, out="oos%d%d" % (i, emit))
                self.assertEqual(_code(cm), "OOS_BAR_IN_SOURCE")
                self.assertFalse((self.tmp / ("oos%d%d" % (i, emit))).exists())

    def test_conflicting_duplicates_fail_identical_merge(self):  # T7-04
        rows, ref, start = self._series()
        o = int(rows[10].split(",")[0])
        conflict_close = rows + [_row(o, b=2.0, a=2.02)]
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            self._ms(_bars_zip(self.tmp, conflict_close, name="c1.zip"), ref, start, emit=False, out="c1")
        self.assertEqual(_code(cm), "CONFLICTING_DUPLICATE_BAR")
        late = int(rows[-1].split(",")[0])  # bar after ref: only the raw (sealed) path sees it
        conflict_raw = rows + [_row(late, b=5.0, a=5.05)]
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            self._ms(_bars_zip(self.tmp, conflict_raw, name="c2.zip"), ref, start, emit=True, out="c2")
        self.assertEqual(_code(cm), "CONFLICTING_DUPLICATE_BAR")
        same = rows + [rows[10], rows[-1]]
        self.assertTrue(self._ms(_bars_zip(self.tmp, same, name="c3.zip"), ref, start, emit=True, out="c3").is_file())

    def test_crossed_or_invalid_source_quotes_fail(self):  # MIN-4 in the aggregate path
        rows, ref, start = self._series()
        o = int(rows[10].split(",")[0])
        rows[10] = "%d,1.0,1.0,1.0,1.2,1.1,1.1,1.1,1.1,1,1" % o
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            self._ms(_bars_zip(self.tmp, rows, name="x.zip"), ref, start)
        self.assertEqual(_code(cm), "SOURCE_BAR_INVALID_OR_CROSSED")

    def test_pins_and_seal_run_enforced(self):
        rows, ref, start = self._series()
        zp = _bars_zip(self.tmp, rows)
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            self._ms(zp, ref, start, pins=None, aid="17000000009")
        self.assertEqual(_code(cm), "ARTIFACT_NOT_PINNED")
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            self._ms(zp, ref, start, pins=None)  # real pinned id, synthetic zip
        self.assertEqual(_code(cm), "ARTIFACT_DIGEST_PIN_MISMATCH")
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            self._ms(zp, ref, start, pins={self.AID: _pin(zp, 1, "market_summary")})
        self.assertEqual(_code(cm), "MANIFEST_RUN_ID_PIN_MISMATCH")
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            self._ms(zp, ref, start, emit=True, run_env="")
        self.assertEqual(_code(cm), "SEAL_RUN_ID_MISSING")


class DevBarsCsvTest(unittest.TestCase):
    HDR = ",".join(pct.DEV_BARS_HEADER)

    def _csv(self, rows):
        return self.HDR + "\n" + "".join(r + "\n" for r in rows)

    def _r(self, o, bid=(1.0, 1.1, 0.9, 1.05), ask=(1.01, 1.11, 0.91, 1.06), sym="SOLUSD", sid="2083"):
        return ",".join([sym, sid, str(o)] + ["%r" % x for x in bid + ask] + ["1", "1"])

    def test_valid(self):
        self.assertEqual(pct.validate_dev_bars_csv(self._csv([self._r(BAR_2300 - H), self._r(BAR_2300)]), "SOLUSD"), 2)

    def test_rejections(self):
        o = BAR_2300 - 10 * H
        bad = {
            "dup (V3)": [self._r(o), self._r(o)],
            "reverse (V4)": [self._r(o + H), self._r(o)],
            "bid>ask (V5)": [self._r(o, bid=(1.0, 1.1, 0.9, 1.07))],
            "high<low (V6)": [self._r(o, bid=(1.0, 0.8, 0.9, 0.85), ask=(1.01, 0.81, 0.91, 0.86))],
            "high<close": [self._r(o, bid=(1.0, 1.0, 0.9, 1.05))],
            "unaligned (V11)": [self._r(o + 1)],
            "unicode digit (P1f)": [self._r(o, sid="2\u00b2")],
            "oos": [self._r(DEV_END)],
            "symbol": [self._r(o, sym="EURUSD")],
            "nan": [self._r(o).replace("1.05", "nan", 1)],
            "exp": [self._r(o).replace("1.05", "1e0", 1)],
        }
        for name, rows in bad.items():
            with self.assertRaises(pct.PublicTermsLeak, msg=name):
                pct.validate_dev_bars_csv(self._csv(rows), "SOLUSD")
        with self.assertRaises(pct.PublicTermsLeak):
            pct.validate_dev_bars_csv(self.HDR + ",accountId\n", "SOLUSD")


class ReservationsTest(unittest.TestCase):
    """Re-audit 61e28e77 reservations: A-06 (pin before key), A-22 (SHA256SUMS check), N-4 (no secret in the
    provenance step)."""

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="d3b-res-"))

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def test_pin_gate_runs_before_key_is_read(self):  # A-06
        zp = self.tmp / "forged.zip"
        with zipfile.ZipFile(zp, "w") as z:
            z.writestr("chunk-000/manifest.json", "{}")
        reads = []
        real_get = os.environ.get

        def spy(k, d=None):
            if k == "R3_CUSTODY_PRIVATE_KEY_PEM":
                reads.append(k)
            return real_get(k, d)

        with mock.patch.dict(os.environ, {"R3_CUSTODY_PRIVATE_KEY_PEM": ""}):
            for call in (lambda: pct.decrypt_existing(zp, "17000000001", self.tmp / "o1"),
                         lambda: pct.decrypt_existing(zp, "17854659082", self.tmp / "o2"),
                         lambda: pct.market_summary([("17000000001", zp)], self.tmp / "o3",
                                                    1_730_332_800_000, 1_727_740_800_000),
                         lambda: pct.market_summary([("17922364931", zp)], self.tmp / "o4",
                                                    1_730_332_800_000, 1_727_740_800_000)):
                with mock.patch.object(pct.os.environ, "get", side_effect=spy):
                    with self.assertRaises(pct.PublicTermsLeak) as cm:
                        call()
                self.assertIn(_code(cm), ("ARTIFACT_NOT_PINNED", "ARTIFACT_DIGEST_PIN_MISMATCH"))
                self.assertEqual(reads, [], "custody key was read before the provenance pin")
        for o in ("o1", "o2", "o3", "o4"):
            self.assertFalse((self.tmp / o).exists())

    def _upload_tree(self, name):
        root = self.tmp / name
        (root / "public").mkdir(parents=True)
        (root / "revision.txt").write_text("a" * 40 + "\n")
        doc = {"schema": pct.MARKET_SUMMARY_SCHEMA, "readOnly": True, "orders": 0, "rawBarsPublished": False,
               "symbols": [{"symbolName": "SOLUSD"}], "fxReferenceSymbol": "EURUSD", "fxStatus": "MISSING", "fxStale": False,
               "fxRefAgeMs": None, "fxMaxAgeMs": pct.FX_MAX_AGE_MS, "eurUsdForConversion": None}
        (root / "public" / "public_market_summary.json").write_text(json.dumps(doc))
        lines = []
        for rel in ("public/public_market_summary.json", "revision.txt"):
            lines.append("%s  ./%s" % (_sha((root / rel).read_bytes()), rel))
        return root, lines

    def _guard(self, root):
        with redirect_stderr(io.StringIO()):
            return pct.check_tree(root, "public-upload", None)

    def test_public_upload_sha256sums_is_verified(self):  # A-22
        root, lines = self._upload_tree("good")
        (root / "SHA256SUMS").write_text("\n".join(lines) + "\n")
        self.assertEqual(self._guard(root), 0)
        bad_cases = {
            "wrong-hash": ["0" * 64 + lines[0][64:], lines[1]],
            "missing-file": lines + ["%s  ./public/absent.json" % ("1" * 64)],
            "malformed": ["not a sha256 line"],
            "traversal": ["%s  ./../evil" % ("2" * 64)],
        }
        for name, body in bad_cases.items():
            root, _ = self._upload_tree(name)
            (root / "SHA256SUMS").write_text("\n".join(body) + "\n")
            self.assertEqual(self._guard(root), 1, name)
            self.assertEqual([p for p in root.rglob("*") if p.is_file()], [], name)

    def test_m1_vacuous_market_summary_or_terms_never_pass_check_tree(self):  # M-1 #1308 (DIRECTOR)
        root, lines = self._upload_tree("vacuous")
        doc = json.loads((root / "public" / "public_market_summary.json").read_text())
        doc["symbols"] = []
        (root / "public" / "public_market_summary.json").write_text(json.dumps(doc))
        pct.validate_market_summary(doc)  # schema-valid, but vacuous
        lines = ["%s  ./%s" % (_sha((root / rel).read_bytes()), rel)
                 for rel in ("public/public_market_summary.json", "revision.txt")]
        (root / "SHA256SUMS").write_text("\n".join(lines) + "\n")
        err = io.StringIO()
        with redirect_stderr(err):
            self.assertEqual(pct.check_tree(root, "public-upload", None), 1)
        self.assertIn("MARKET_SUMMARY_VACUOUS", err.getvalue())
        col_root = self.tmp / "vacuous-terms"
        (col_root / "public").mkdir(parents=True)
        terms = {k: v for k, v in pct.build_public_terms({"symbols": []}).items()}
        pct.validate_public_terms(terms)  # m-2: empty rows, no claim -> schema-valid but vacuous
        (col_root / "public" / "public_contract_terms.json").write_text(json.dumps(terms))
        fh = self.tmp / "fh.txt"
        pct.record_forbidden_values([ACCOUNT_ID], fh)
        err = io.StringIO()
        with redirect_stderr(err):
            self.assertEqual(pct.check_tree(col_root, "collection", fh), 1)
        self.assertIn("PUBLIC_TERMS_VACUOUS", err.getvalue())
        self.assertFalse((col_root / "public" / "public_contract_terms.json").exists())

    def test_custody_provenance_step_has_no_secret(self):  # N-4
        wf = (ROOT / ".github" / "workflows" / "mxm-broker-readonly-collection.yml").read_text()
        steps = wf.split("\n      - ")
        prov = [s for s in steps if "verify-provenance" in s and "decrypt-existing" not in s]
        self.assertGreaterEqual(len(prov), 2)  # plan self-check + custody job
        for s in prov:
            self.assertNotIn("secrets.", s)
        dec = [s for s in steps if "decrypt-existing" in s]
        self.assertEqual(len(dec), 1)
        self.assertNotIn("gh api", dec[0])
        self.assertIn("verified-ids.txt", dec[0])
        verify = (ROOT / ".github" / "workflows" / "verify.yml").read_text()
        self.assertIn("python -m unittest research.test_mxm_public_contract_terms -v", verify)




# ----------------------------------------------------------------------------- dynamicLeverageStatus (pre-(d))
RAW_ERR = "raw server text for account 44556677 Traceback secret-detail"


class FailLevBroker(LevBroker):
    def dynamic_leverage(self, lid):
        raise RuntimeError(RAW_ERR)


class TimeoutLevBroker(LevBroker):
    def dynamic_leverage(self, lid):
        raise TimeoutError(RAW_ERR)


class BrokerCodeLevBroker(LevBroker):
    def dynamic_leverage(self, lid):
        raise col.DynamicLeverageFailure("ENTITY_NOT_FOUND")


class EmptyLevBroker(LevBroker):
    def dynamic_leverage(self, lid):
        return {"leverageId": lid, "tiers": []}


class NoLeverageIdBroker(FakeBroker):
    """leverageId absent in the symbol specs: tiers must not be requested at all."""
    calls = 0

    def dynamic_leverage(self, lid):
        NoLeverageIdBroker.calls += 1
        return {"leverageId": lid, "tiers": [{"volumeWire": 1, "leverageWire": 1}]}

    def forbidden_public_values(self):
        return [ACCOUNT_ID]


class DynamicLeverageStatusTest(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="d3b-dls-"))
        self.fh = self.tmp / pct.FORBIDDEN_HASHES_FILE

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _run(self, name, fake):
        from research.custody_new import emit_public
        rec = self.tmp / ("rec-" + name)
        emit_public(test_key(), rec, "987654321")
        out = self.tmp / name
        plan = {"mode": "public_contract_terms", "symbols": ["EURUSD", "XAUUSD"], "startMs": START,
                "endMs": START + DAY, "readOnly": True}
        env = {"MXM_WAVE2_PLAN": json.dumps(plan), "GITHUB_RUN_ID": "987654321", "GITHUB_ACTIONS": "true",
               "RUNNER_TEMP": str(self.tmp)}
        err = io.StringIO()
        with mock.patch.dict(os.environ, env), mock.patch.object(col, "ReadOnlyBroker", fake), redirect_stderr(err):
            rc = col.main(["--recipient", str(rec), "--out", str(out)])
        self.assertEqual(rc, 0)
        doc = json.loads((out / pct.PUBLIC_TERMS_FILE).read_text())
        pct.validate_public_terms(doc, [ACCOUNT_ID])
        with redirect_stderr(io.StringIO()):
            self.assertEqual(pct.check_tree(out, "collection", self.fh), 0)
        return doc, out, err.getvalue()

    def _sealed_specs(self, out) -> bytes:
        from research.custody import unseal_new
        return unseal_new((out / "sealed" / "contract_specs.json.sealed").read_bytes(), test_key(), "987654321")

    def test_success_ok_with_tiers(self):
        doc, out, log = self._run("ok", LevBroker)
        for row in doc["symbols"]:
            self.assertNotIn("dynamicLeverageStatus", row)
            self.assertNotIn("dynamicLeverageTiers", row)  # m-10: tiers SEALED
        self.assertEqual(doc["dynamicLeverageStatusCounts"], {"OK": 2})
        self.assertIs(doc["dynamicLeverageComplete"], True)
        self.assertIn("MXM_DYNAMIC_LEVERAGE_STATUS complete=true OK=2", log)

    def test_failure_path_failed_code_flagged_and_no_raw_text(self):
        doc, out, log = self._run("fail", FailLevBroker)
        self.assertEqual(doc["termsStatus"], "TERMS_CAPTURED")
        for row in doc["symbols"]:
            self.assertNotIn("dynamicLeverageStatus", row)
            self.assertNotIn("dynamicLeverageTiers", row)
        self.assertEqual(doc["dynamicLeverageStatusCounts"], {"FAILED_UNKNOWN": 2})
        self.assertIs(doc["dynamicLeverageComplete"], False)          # visible flag next to TERMS_CAPTURED
        self.assertIn("MXM_DYNAMIC_LEVERAGE_STATUS complete=false FAILED_UNKNOWN=2", log)
        public = (out / pct.PUBLIC_TERMS_FILE).read_text()
        sealed = self._sealed_specs(out).decode()
        for blob in (public, sealed, log):
            for frag in ("raw server text", "Traceback", "secret-detail", "RuntimeError", str(ACCOUNT_ID)):
                self.assertNotIn(frag, blob)
        self.assertIn('"code": "FAILED_UNKNOWN"', sealed)

    def test_timeout_and_broker_code_map_to_closed_codes(self):
        doc, _, log = self._run("timeout", TimeoutLevBroker)
        self.assertEqual(doc["dynamicLeverageStatusCounts"], {"FAILED_TIMEOUT": 2})
        self.assertNotIn("raw server text", log)
        doc, _, _ = self._run("brokercode", BrokerCodeLevBroker)
        self.assertTrue(all("dynamicLeverageStatus" not in r for r in doc["symbols"]))
        self.assertEqual(doc["dynamicLeverageStatusCounts"], {"FAILED_ENTITY_NOT_FOUND": 2})

    def test_empty_tiers_failed_empty(self):
        doc, _, _ = self._run("empty", EmptyLevBroker)
        self.assertEqual(doc["dynamicLeverageStatusCounts"], {"FAILED_EMPTY": 2})
        for row in doc["symbols"]:
            self.assertNotIn("dynamicLeverageStatus", row)
            self.assertNotIn("dynamicLeverageTiers", row)
        self.assertIs(doc["dynamicLeverageComplete"], False)

    def test_absent_leverage_id_not_requested(self):
        NoLeverageIdBroker.calls = 0
        doc, _, _ = self._run("absent", NoLeverageIdBroker)
        self.assertEqual(NoLeverageIdBroker.calls, 0)
        for row in doc["symbols"]:
            self.assertNotIn("dynamicLeverageStatus", row)
            self.assertIsNone(row.get("leverageId"))
        self.assertEqual(doc["dynamicLeverageStatusCounts"], {"NOT_REQUESTED": 2})
        self.assertIs(doc["dynamicLeverageComplete"], True)

    def test_capture_helper_closed_codes(self):
        self.assertEqual(col.dynamic_leverage_capture(None, 7), (None, "FAILED_UNSUPPORTED"))
        self.assertEqual(col.dynamic_leverage_capture(lambda lid: {"tiers": "x"}, 7), (None, "FAILED_PARSE"))
        self.assertEqual(col.dynamic_leverage_capture(lambda lid: {"tiers": []}, 7), (None, "FAILED_EMPTY"))
        tiers = [{"volumeWire": 1, "leverageWire": 2}]
        self.assertEqual(col.dynamic_leverage_capture(lambda lid: {"tiers": tiers}, 7), (tiers, "OK"))

        def boom(lid):
            raise KeyError(RAW_ERR)
        self.assertEqual(col.dynamic_leverage_capture(boom, 7), (None, "FAILED_PARSE"))
        self.assertEqual(col.dynamic_leverage_failure_status(OSError(RAW_ERR)), "FAILED_UNKNOWN")
        self.assertEqual(col.dynamic_leverage_failure_status(col.DynamicLeverageFailure(RAW_ERR)), "FAILED_UNKNOWN")

    def test_real_broker_method_maps_proto_errors_without_echo(self):
        from research.ctrader_proto import OpenApiMessages_pb2 as m, OpenApiModelMessages_pb2 as e
        b = object.__new__(col.ReadOnlyBroker)
        b.m, b.account = m, 1

        def with_res(res):
            b.request = lambda q: res
            try:
                return b.dynamic_leverage(53589)
            except col.DynamicLeverageFailure as exc:
                return exc.code
        self.assertEqual(with_res(m.ProtoOAErrorRes(errorCode="ENTITY_NOT_FOUND", description=RAW_ERR)),
                         "ENTITY_NOT_FOUND")
        self.assertEqual(with_res(m.ProtoOAErrorRes(errorCode="WEIRD raw " + RAW_ERR, description=RAW_ERR)),
                         "BROKER_ERROR")
        self.assertEqual(with_res(m.ProtoOASymbolsListRes()), "UNEXPECTED_RESPONSE")
        lev = e.ProtoOADynamicLeverage(leverageId=1, tiers=[e.ProtoOADynamicLeverageTier(volume=5, leverage=200)])
        self.assertEqual(with_res(m.ProtoOAGetDynamicLeverageByIDRes(leverage=lev)), "BINDING")
        lev.leverageId = 53589
        self.assertEqual(with_res(m.ProtoOAGetDynamicLeverageByIDRes(leverage=lev)),
                         {"leverageId": 53589, "tiers": [{"volumeWire": 5, "leverageWire": 200}]})

    def test_build_maps_unknown_or_inconsistent_status(self):
        def one(**kw):
            r = {"symbol": "EURUSD", "symbolId": 1, "leverageId": 7}
            r.update(kw)
            return pct.build_public_terms({"symbols": [r]})
        d = one(dynamicLeverageStatus="FAILED_" + RAW_ERR)
        self.assertEqual(d["dynamicLeverageStatusCounts"], {"FAILED_UNKNOWN": 1})
        self.assertNotIn("raw server", json.dumps(d))
        d = one(dynamicLeverageStatus="OK", dynamicLeverageTiersWire=[])
        self.assertEqual(d["dynamicLeverageStatusCounts"], {"FAILED_EMPTY": 1})
        d = one(dynamicLeverageStatus="FAILED_TIMEOUT", dynamicLeverageTiersWire=[{"volumeWire": 1, "leverageWire": 1}])
        self.assertNotIn("dynamicLeverageTiers", d["symbols"][0])
        self.assertIs(d["dynamicLeverageComplete"], False)
        d = one()  # legacy specs: no status, no tiers -> NOT_REQUESTED but incomplete (leverageId present)
        self.assertEqual(d["dynamicLeverageStatusCounts"], {"NOT_REQUESTED": 1})
        self.assertIs(d["dynamicLeverageComplete"], False)
        for dd in (d, one(dynamicLeverageStatus="OK", dynamicLeverageTiersWire=[{"volumeWire": 1, "leverageWire": 1}])):
            pct.validate_public_terms(dd)

    def test_validator_rejects_hidden_or_free_text_status(self):
        good = pct.build_public_terms({"symbols": [
            {"symbol": "EURUSD", "symbolId": 1, "leverageId": 7, "dynamicLeverageStatus": "OK",
             "dynamicLeverageTiersWire": [{"volumeWire": 1, "leverageWire": 1}]},
            {"symbol": "XAUUSD", "symbolId": 2, "leverageId": 7, "dynamicLeverageStatus": "FAILED_TIMEOUT"}]})
        pct.validate_public_terms(good, [ACCOUNT_ID])
        self.assertEqual(good["dynamicLeverageStatusCounts"], {"OK": 1, "FAILED_TIMEOUT": 1})
        s0, s1 = good["symbols"]
        bad = [dict(good, dynamicLeverageComplete=True),
               dict(good, dynamicLeverageStatusCounts={"OK": 2}),
               dict(good, dynamicLeverageStatusCounts={"OK": 1, "FAILED_TIMEOUT": 1, "FAILED_raw text": 1}),
               dict(good, dynamicLeverageStatusCounts=[1]),
               {k: v for k, v in good.items() if k != "dynamicLeverageStatusCounts"},
               {k: v for k, v in good.items() if k != "dynamicLeverageComplete"},
               dict(good, symbols=[dict(s0, dynamicLeverageStatus="FAILED_TIMEOUT"), s1]),
               dict(good, symbols=[s0, dict(s1, dynamicLeverageStatus="OK")]),
               dict(good, symbols=[s0, dict(s1, dynamicLeverageStatus="FAILED_" + RAW_ERR)]),
               dict(good, symbols=[s0, dict(s1, dynamicLeverageStatus="FAILED_%d" % ACCOUNT_ID)])]
        for b in bad:
            with self.assertRaises(pct.PublicTermsLeak):
                pct.validate_public_terms(b, [ACCOUNT_ID])
        # every closed status passes the long-string / forbidden-value guards
        for st in sorted(pct.DYN_LEV_STATUSES - {"OK"}):
            d = pct.build_public_terms({"symbols": [{"symbol": "EURUSD", "symbolId": 1, "leverageId": 7,
                                                     "dynamicLeverageStatus": st}]})
            self.assertEqual(d["dynamicLeverageStatusCounts"], {st: 1})
            pct.validate_public_terms(d, [ACCOUNT_ID])




# ----------------------------------------------------------------------------- N-b1 FX freshness (fxStatus)
class FxFreshnessTest(unittest.TestCase):
    AID = "17940033755"

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="d3b-fx-"))
        from research.custody_new import derive_recipient
        self.fp = derive_recipient(test_key())[1]

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _doc(self, last_close_before_ref_ms, name):
        ref, start = 1_730_332_800_000, 1_727_740_800_000
        rows, o, px = [], start - 40 * DAY, 1.11
        while o + H <= ref - last_close_before_ref_ms:
            px *= 1.0001 if (o // H) % 2 else 0.99995
            rows.append(_row(o, round(px, 5), round(px + 0.0001, 5)))
            o += H
        zp = _bars_zip(self.tmp, rows, name=name + ".zip", sym="EURUSD")
        env = {"R3_CUSTODY_PRIVATE_KEY_PEM": test_key().decode(), "GITHUB_RUN_ID": "424242"}
        with mock.patch.dict(os.environ, env):
            dst = pct.market_summary([(self.AID, zp)], self.tmp / name, ref, start, expected_recipient=self.fp,
                                     pins={self.AID: _pin(zp, 51944482603, "market_summary")})
        doc = json.loads(dst.read_text())
        pct.validate_market_summary(doc)
        return doc, {r["symbolName"]: r for r in doc["symbols"]}

    def test_fresh_fx_ok_publishes_conversion(self):
        doc, rows = self._doc(H, "fresh")
        self.assertEqual(doc["fxStatus"], "OK")
        self.assertIs(doc["fxStale"], False)
        self.assertEqual(doc["fxRefAgeMs"], H)
        self.assertEqual(doc["eurUsdForConversion"], rows["EURUSD"]["refClose"])
        self.assertIsNotNone(doc["eurUsdForConversion"])
        doc2, _ = self._doc(DAY, "edge")   # exactly 1 day old -> still OK (stale only if MORE than 1 day)
        self.assertEqual(doc2["fxStatus"], "OK")

    def test_stale_fx_publishes_no_eur_conversion(self):
        doc, rows = self._doc(31 * DAY, "stale")
        self.assertEqual(doc["fxStatus"], "STALE")
        self.assertIs(doc["fxStale"], True)
        self.assertGreater(doc["fxRefAgeMs"], pct.FX_MAX_AGE_MS)
        self.assertIsNone(doc["eurUsdForConversion"])
        for k in pct.FX_PRICE_FIELDS:
            self.assertNotIn(k, rows["EURUSD"])
        self.assertEqual(rows["EURUSD"]["coverage"], "WINDOW_PARTIAL")
        doc2, _ = self._doc(DAY + H, "justover")
        self.assertEqual(doc2["fxStatus"], "STALE")

    def test_missing_fx(self):
        rows, o = [], 1_727_740_800_000
        for i in range(30):
            rows.append(_row(o + i * H, 150.0 + i, 150.2 + i))
        zp = _bars_zip(self.tmp, rows, name="sol.zip", sym="SOLUSD")
        env = {"R3_CUSTODY_PRIVATE_KEY_PEM": test_key().decode(), "GITHUB_RUN_ID": "424242"}
        with mock.patch.dict(os.environ, env):
            dst = pct.market_summary([(self.AID, zp)], self.tmp / "m", 1_730_332_800_000, 1_727_740_800_000,
                                     expected_recipient=self.fp, pins={self.AID: _pin(zp, 51944482603, "market_summary")})
        doc = json.loads(dst.read_text())
        self.assertEqual(doc["fxStatus"], "MISSING")
        self.assertIsNone(doc["eurUsdForConversion"])

    def test_validator_rejects_stale_fx_published_as_usable(self):
        ok, rows = self._doc(H, "v-ok")
        st, srows = self._doc(31 * DAY, "v-st")
        eur_ok = rows["EURUSD"]
        sym_st = [dict(r, **({"refClose": 1.11} if r["symbolName"] == "EURUSD" else {})) for r in st["symbols"]]
        bad = [dict(st, eurUsdForConversion=1.11),
               dict(st, symbols=sym_st),
               dict(st, fxStatus="OK"),
               dict(st, fxStale=False),
               dict(ok, fxStatus="STALE", fxStale=True),
               dict(ok, fxRefAgeMs=2 * DAY),
               dict(ok, eurUsdForConversion=eur_ok["refClose"] + 0.01),
               dict(ok, fxMaxAgeMs=40 * DAY),
               dict(ok, fxStatus="FRESHISH"),
               {k: v for k, v in ok.items() if k != "fxStatus"}]
        for b in bad:
            with self.assertRaises(pct.PublicTermsLeak):
                pct.validate_market_summary(b)


# ----------------------------------------------------------------------------- AUDITOR #1306 fixes (M-1, m-1..m-4, I-6, I-1/I-2)
class Audit1306FixesTest(unittest.TestCase):
    AID = FxFreshnessTest.AID
    _doc = FxFreshnessTest._doc

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="d3b-a1306-"))
        from research.custody_new import derive_recipient
        self.fp = derive_recipient(test_key())[1]

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _ms_code(self, doc):
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            pct.validate_market_summary(doc)
        return str(cm.exception)

    def _terms_code(self, doc, forbidden=(ACCOUNT_ID,)):
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            pct.validate_public_terms(doc, list(forbidden))
        return str(cm.exception)

    # M-1: the declared fxStatus / fxRefAgeMs are recomputed, never trusted
    def test_forged_ok_on_stale_bar_rejected(self):
        st, srows = self._doc(31 * DAY, "w3")
        true_age = st["fxRefAgeMs"]
        self.assertGreater(true_age, pct.FX_MAX_AGE_MS)
        syms = [dict(r, **({"refClose": 1.11, "refCloseBid": 1.1099, "refCloseAsk": 1.1101}
                           if r["symbolName"] == "EURUSD" else {})) for r in st["symbols"]]
        w3 = dict(st, symbols=syms, fxStatus="OK", fxStale=False, fxRefAgeMs=H, eurUsdForConversion=1.11)
        self.assertEqual(self._ms_code(w3), "FX_AGE_MISMATCH")
        self.assertEqual(self._ms_code(dict(w3, fxRefAgeMs=0)), "FX_AGE_MISMATCH")                 # W3b
        self.assertEqual(self._ms_code(dict(w3, fxRefAgeMs=true_age)), "FX_STATUS_NOT_DERIVED")
        self.assertEqual(self._ms_code(dict(st, fxStatus="MISSING", fxStale=False)), "FX_STATUS_NOT_DERIVED")  # W3c
        nobar = [{k: v for k, v in r.items() if not (r["symbolName"] == "EURUSD" and k == "refBarOpenMs")}
                 for r in st["symbols"]]
        self.assertEqual(self._ms_code(dict(st, symbols=nobar)), "FX_AGE_MISMATCH")
        pct.validate_market_summary(dict(st, symbols=nobar, fxStatus="MISSING", fxStale=False, fxRefAgeMs=None))

    # m-5 (AUDITOR #1306 @08a79b0b): fields feeding the recomputed age must agree with their siblings
    def test_m5_ref_date_moved_without_ref_date_utc_rejected_N3(self):
        st, _ = self._doc(31 * DAY, "n3")
        eur = next(r for r in st["symbols"] if r["symbolName"] == "EURUSD")
        bar = eur["refBarOpenMs"]
        syms = [dict(r, **({"refClose": 1.11, "refCloseBid": 1.1099, "refCloseAsk": 1.1101}
                           if r["symbolName"] == "EURUSD" else {})) for r in st["symbols"]]
        n3 = dict(st, symbols=syms, refDateMs=bar + 2 * H, fxStatus="OK", fxStale=False, fxRefAgeMs=H,
                  eurUsdForConversion=1.11)  # refDateUtc left at the original reference date
        self.assertNotEqual(n3["refDateUtc"], pct._iso_utc_ms(n3["refDateMs"]))
        self.assertEqual(self._ms_code(n3), "FX_REF_DATE_UTC_MISMATCH")
        self.assertEqual(self._ms_code(dict(st, refDateUtc="2024-10-30T00:00:00Z")), "FX_REF_DATE_UTC_MISMATCH")
        pct.validate_market_summary(st)  # the untouched producer document stays accepted

    def test_m5_ref_bar_faked_fresh_without_sigma_last_bar_rejected_N4(self):
        st, _ = self._doc(31 * DAY, "n4")
        ref = st["refDateMs"]
        syms = [dict(r, **({"refBarOpenMs": ref - 2 * H, "refClose": 1.11, "refCloseBid": 1.1099,
                            "refCloseAsk": 1.1101} if r["symbolName"] == "EURUSD" else {})) for r in st["symbols"]]
        n4 = dict(st, symbols=syms, fxStatus="OK", fxStale=False, fxRefAgeMs=H, eurUsdForConversion=1.11)
        eur = next(r for r in n4["symbols"] if r["symbolName"] == "EURUSD")
        self.assertNotEqual(eur["refBarOpenMs"], eur["sigma1h_24_lastBarOpenMs"])
        self.assertEqual(self._ms_code(n4), "FX_REF_BAR_SIGMA_MISMATCH")
        ok, _ = self._doc(H, "n4ok")
        pct.validate_market_summary(ok)

    # m-8 (AUDITOR #1308): the m-5 checks must not be skipped when the sibling field is missing or null (X01/X02)
    def test_m8_missing_or_null_sibling_fields_rejected_X01_X02(self):
        ok, _ = self._doc(H, "x01")
        pct.validate_market_summary(ok)
        self.assertEqual(self._ms_code({k: v for k, v in ok.items() if k != "refDateUtc"}), "FX_REF_DATE_UTC_MISMATCH")
        self.assertEqual(self._ms_code(dict(ok, refDateUtc=None)), "FX_REF_DATE_UTC_MISMATCH")
        for null in (False, True):
            syms = [({k: v for k, v in r.items() if k != "sigma1h_24_lastBarOpenMs"} if not null
                     else dict(r, sigma1h_24_lastBarOpenMs=None)) if r["symbolName"] == "EURUSD" else r
                    for r in ok["symbols"]]
            with self.subTest(null=null):
                self.assertEqual(self._ms_code(dict(ok, symbols=syms)), "FX_REF_BAR_SIGMA_MISMATCH")

    def test_m1_common_nonvacuity_helper(self):  # M-1 #1308
        for bad in (0, -3, True, False, None, "2", 2.0):
            with self.subTest(v=bad), self.assertRaises(pct.PublicTermsLeak):
                pct.require_nonvacuous(bad, "VACUOUS")
        self.assertEqual(pct.require_nonvacuous(3, "VACUOUS"), 3)

    # m-6 (AUDITOR #1308, W8): a duplicate symbol is always a FAIL (FX row, summary row, terms row)
    def test_m6_duplicate_fx_row_rejected_W8(self):
        ok, _ = self._doc(H, "w8")
        eur = next(r for r in ok["symbols"] if r["symbolName"] == "EURUSD")
        shadow = dict(eur, refClose=9.99, refCloseBid=9.98, refCloseAsk=10.0)
        self.assertEqual(self._ms_code(dict(ok, symbols=ok["symbols"] + [shadow])), "FX_DUPLICATE_ROW")
        self.assertEqual(self._ms_code(dict(ok, symbols=[shadow] + ok["symbols"])), "FX_DUPLICATE_ROW")
        other = dict(next(r for r in ok["symbols"] if r["symbolName"] != "EURUSD"))
        self.assertEqual(self._ms_code(dict(ok, symbols=ok["symbols"] + [other])), "DUPLICATE_SYMBOL_ROW")

    def test_m6_duplicate_symbol_in_public_terms_rejected(self):
        good = self._good_terms(2)
        pct.validate_public_terms(good, [ACCOUNT_ID])
        s0, s1 = good["symbols"]
        self.assertEqual(self._terms_code(dict(good, symbols=[s0, dict(s1, symbolName=s0["symbolName"])])), "DUPLICATE_SYMBOL")
        self.assertEqual(self._terms_code(dict(good, symbols=[s0, dict(s1, symbolId=s0["symbolId"])])), "DUPLICATE_SYMBOL")

    def test_stale_with_fresh_age_rejected_A09(self):
        ok, rows = self._doc(H, "a09")
        syms = [{k: v for k, v in r.items() if not (r["symbolName"] == "EURUSD" and k in pct.FX_PRICE_FIELDS)}
                for r in ok["symbols"]]
        a09 = dict(ok, symbols=syms, fxStatus="STALE", fxStale=True, eurUsdForConversion=None)
        self.assertEqual(self._ms_code(a09), "FX_STATUS_NOT_DERIVED")

    def test_reference_symbol_and_ref_date_checked_A11(self):
        ok, _ = self._doc(H, "a11")
        self.assertEqual(self._ms_code(dict(ok, fxReferenceSymbol="GBPUSD")), "FX_REFERENCE_SYMBOL_MISMATCH")
        self.assertEqual(self._ms_code(dict(ok, refDateMs=ok["refDateMs"] - 2 * H)), "FX_REF_BAR_AFTER_REF_DATE")
        self.assertEqual(self._ms_code({k: v for k, v in ok.items() if k != "refDateMs"}), "FX_REF_DATE_MISSING")

    @staticmethod
    def _good_terms(n=2):
        return pct.build_public_terms({"symbols": [
            {"symbol": "EURUSD", "symbolId": 11, "leverageId": 7, "dynamicLeverageStatus": "OK",
             "dynamicLeverageTiersWire": [{"volumeWire": 1_000_000, "leverageWire": 3000},
                                          {"volumeWire": 5_000_000, "leverageWire": 1000}]},
            {"symbol": "XAUUSD", "symbolId": 12, "leverageId": 7, "dynamicLeverageStatus": "OK",
             "dynamicLeverageTiersWire": [{"volumeWire": 1_000_000, "leverageWire": 3000}]},
            {"symbol": "GBPUSD", "symbolId": 13, "leverageId": 7, "dynamicLeverageStatus": "OK",
             "dynamicLeverageTiersWire": [{"volumeWire": 1_000_000, "leverageWire": 3000}]}][:n]})

    # A-07 / m-1: OK requires real tiers, validated by content
    def test_ok_without_tiers_rejected_A07(self):
        good = self._good_terms()
        pct.validate_public_terms(good, [ACCOUNT_ID])
        s0, s1 = good["symbols"]
        # m-10: tiers are sealed; a clear row carrying them (even empty) is refused, and a row without them is normal
        self.assertEqual(self._terms_code(dict(good, symbols=[s0, dict(s1, dynamicLeverageTiers=[])])),
                         "ACCOUNT_FIELD_IN_PUBLIC")
        pct.validate_public_terms(dict(good, symbols=[s0, s1]), [ACCOUNT_ID])

    def test_degenerate_tiers_rejected_m1(self):
        good = self._good_terms()
        s0, s1 = good["symbols"]
        for tiers in ([{}], [{"volume": None, "leverage": None}], [{"volume": 0, "leverage": -5}],
                      [{"volume": 5, "leverage": 1}, {"volume": 5, "leverage": 2}],
                      [{"volume": 9, "leverage": 1}, {"volume": 5, "leverage": 2}],
                      [{"volume": 5}], [{"leverage": 5}], [{"volume": 5, "leverage": 0}]):
            self.assertEqual(self._terms_code(dict(good, symbols=[s0, dict(s1, dynamicLeverageTiers=tiers)])),
                             "ACCOUNT_FIELD_IN_PUBLIC", tiers)  # m-10: sealed
        self.assertTrue(pct.dynamic_leverage_tiers_valid([{"volume": 1, "leverage": 2}, {"volume": 3, "leverage": 1}]))
        self.assertFalse(pct.dynamic_leverage_tiers_valid([{"volume": True, "leverage": 2}]))
        for wire in ([{}], [{"volumeWire": None, "leverageWire": None}], [{"volumeWire": 0, "leverageWire": 5}]):
            d = pct.build_public_terms({"symbols": [{"symbol": "EURUSD", "symbolId": 1, "leverageId": 7,
                                                     "dynamicLeverageStatus": "OK", "dynamicLeverageTiersWire": wire}]})
            self.assertEqual(d["dynamicLeverageStatusCounts"], {"FAILED_PARSE": 1}, wire)
            self.assertNotIn("dynamicLeverageTiers", d["symbols"][0])
            pct.validate_public_terms(d)
            legacy = pct.build_public_terms({"symbols": [{"symbol": "EURUSD", "symbolId": 1, "leverageId": 7,
                                                          "dynamicLeverageTiersWire": wire}]})
            self.assertNotIn("OK", legacy["dynamicLeverageStatusCounts"])
        self.assertEqual(col.dynamic_leverage_capture(lambda lid: {"tiers": [{"volumeWire": None, "leverageWire": None}]}, 7),
                         (None, "FAILED_PARSE"))
        self.assertEqual(col.dynamic_leverage_capture(lambda lid: {"tiers": [{}]}, 7), (None, "FAILED_PARSE"))
        self.assertEqual(col.dynamic_leverage_capture(lambda lid: {"tiers": ["x"]}, 7), (None, "FAILED_PARSE"))
        dup = [{"volumeWire": 5, "leverageWire": 1}, {"volumeWire": 5, "leverageWire": 2}]
        self.assertEqual(col.dynamic_leverage_capture(lambda lid: {"tiers": dup}, 7), (None, "FAILED_PARSE"))
        unsorted = [{"volumeWire": 9, "leverageWire": 1}, {"volumeWire": 5, "leverageWire": 2}]
        self.assertEqual(col.dynamic_leverage_capture(lambda lid: {"tiers": unsorted}, 7),
                         ([{"volumeWire": 5, "leverageWire": 2}, {"volumeWire": 9, "leverageWire": 1}], "OK"))

    # m-2: no symbols -> no completeness claim
    def test_empty_symbols_claim_rejected_m2(self):
        base = pct.build_public_terms({"symbols": []})
        pct.validate_public_terms(base)
        self.assertNotIn("dynamicLeverageComplete", base)
        self.assertEqual(self._terms_code(dict(base, dynamicLeverageStatusCounts={"OK": 4}, dynamicLeverageComplete=True)),
                         "DYNAMIC_LEVERAGE_CLAIM_WITHOUT_SYMBOLS")
        nosym = {k: v for k, v in base.items() if k != "symbols"}
        self.assertEqual(self._terms_code(dict(nosym, dynamicLeverageComplete=True)), "DYNAMIC_LEVERAGE_CLAIM_WITHOUT_SYMBOLS")

    # A-12: counts keys are enum-checked before the consistency check
    def test_counts_enum_keys_checked_A12(self):
        good = self._good_terms()
        self.assertEqual(self._terms_code(dict(good, dynamicLeverageStatusCounts={"OK": 2, "FAILED_raw": 1})),
                         "ENUM_VALUE:dynamicLeverageStatusCounts")
        self.assertEqual(self._terms_code(dict(good, dynamicLeverageStatusCounts={"OK": True})),
                         "TYPE:dynamicLeverageStatusCounts")

    # I-6: counts values pass the forbidden-ints guard too
    def test_counts_values_forbidden_ints_I6(self):
        good = self._good_terms(3)
        pct.validate_public_terms(good, [ACCOUNT_ID])
        self.assertEqual(good["dynamicLeverageStatusCounts"], {"OK": 3})
        self.assertEqual(self._terms_code(good, forbidden=(3,)), "FORBIDDEN_IDENTITY_VALUE:dynamicLeverageStatusCounts")

    # m-4: a legacy capture failure is FAILED_UNKNOWN, never NOT_REQUESTED (and the legacy text never leaks)
    def test_legacy_capture_error_maps_failed_m4(self):
        d = pct.build_public_terms({"dynamicLeverageCaptureErrors": [
            {"leverageId": 7, "code": "MXM_WAVE2_COLLECTION_FAILED_RuntimeError:" + RAW_ERR}],
            "symbols": [{"symbol": "EURUSD", "symbolId": 1, "leverageId": 7},
                        {"symbol": "XAUUSD", "symbolId": 2, "leverageId": 8},
                        {"symbol": "GBPUSD", "symbolId": 3}]})
        self.assertTrue(all("dynamicLeverageStatus" not in r for r in d["symbols"]))
        self.assertEqual(d["dynamicLeverageStatusCounts"], {"FAILED_UNKNOWN": 1, "NOT_REQUESTED": 2})
        self.assertIs(d["dynamicLeverageComplete"], False)
        self.assertNotIn("raw server", json.dumps(d))
        pct.validate_public_terms(d, [ACCOUNT_ID])

    # I-1 / I-2: closed consumer gate
    def test_consumer_gate(self):
        ok, _ = self._doc(H, "gate-ok")
        st, _ = self._doc(31 * DAY, "gate-st")
        terms = dict(self._good_terms(), observedAtMs=ok["refDateMs"] - H)
        self.assertEqual(pct.consumer_gate(terms, ok), [])
        self.assertEqual(pct.consumer_gate(terms, st), ["FX_NOT_OK"])
        inc = dict(terms, dynamicLeverageComplete=False)
        self.assertEqual(pct.consumer_gate(inc, ok), ["DYNAMIC_LEVERAGE_INCOMPLETE"])
        late = dict(terms, observedAtMs=1_798_210_677_094)   # 2026 tiers vs 2024 prices
        self.assertEqual(pct.consumer_gate(late, ok), ["TERMS_NOT_CONTEMPORANEOUS"])


if __name__ == "__main__":
    unittest.main()


class D3bSurvivorTests(unittest.TestCase):
    def test_T7_11_unknown_benign_symbol_key_rejected(self):
        base = _terms_base()
        pct.validate_public_terms(base)
        bad = dict(base, symbols=[dict(base["symbols"][0], unexpectedPublicNote="ok")])
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            pct.validate_public_terms(bad)
        self.assertIn("KEY_NOT_ALLOWLISTED:symbol", str(cm.exception))

    def test_N_23_nan_on_public_numeric_summary_field_rejected(self):
        # swapLong NaN is refused earlier as a sealed key, so the NUM finite check needs a public numeric field.
        src = MarketSummaryTest("test_market_summary_aggregates_only_and_seals_dev_bars")
        src.setUp()
        try:
            rows, ref, start = src._series()
            doc = json.loads(src._ms(_bars_zip(src.tmp, rows), ref, start, emit=False).read_text())
        finally:
            src.doCleanups()
        pct.validate_market_summary(doc)
        bad = json.loads(json.dumps(doc))
        bad["symbols"][0]["refClose"] = float("nan")
        with self.assertRaises(pct.PublicTermsLeak) as cm:
            pct.validate_market_summary(bad)
        self.assertIn("NON_FINITE", str(cm.exception))


class LevBrokerIds(LevBroker):
    """m-14 fixture: raw leverageId = base + shift (account-group fingerprint stand-in)."""
    base = 7
    shift = 0

    def symbol_details(self, ids):
        out = super().symbol_details(ids)
        for d in out:
            d.leverageId = self.base + self.shift
        return out

    def dynamic_leverage(self, lid):
        return {"leverageId": lid, "tiers": [{"volumeWire": 1_000_000, "leverageWire": 3000}]}


class D3bLeverageOrdinalTest(unittest.TestCase):
    """m-14 (AUDITOR delta #1317 f2ea3e70): D3b public leverageId is a per-run ordinal 1..k, raw ID sealed."""

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="d3b-m14-"))
        self.fh = self.tmp / pct.FORBIDDEN_HASHES_FILE

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    @staticmethod
    def _specs(lids, failed=()):
        names = ["EURUSD", "XAUUSD", "GBPUSD", "USDJPY", "AUDUSD", "USDCAD"]
        syms = []
        for i, lid in enumerate(lids):
            r = {"symbol": names[i], "symbolId": 100 + i, "minVolume": 100000}
            if lid is not None:
                r["leverageId"] = lid
            if lid is not None and lid not in failed:
                r.update(dynamicLeverageStatus="OK",
                         dynamicLeverageTiersWire=[{"volumeWire": 1_000_000, "leverageWire": 3000}])
            syms.append(r)
        return {"account": {"depositAsset": "EUR"}, "termsStatus": "TERMS_CAPTURED",
                "dynamicLeverageCaptureErrors": [{"leverageId": f, "code": "TIMEOUT"} for f in failed],
                "symbols": syms}

    @staticmethod
    def _dump(doc):
        return (json.dumps(doc, indent=2, sort_keys=True) + "\n").encode()

    def _collect(self, name, shift=0, base=7):
        """Same code path as the D3b_public_contract_terms lane: collector main -> write_public_terms -> check-tree."""
        from research.custody_new import emit_public
        broker = type("B_" + name, (LevBrokerIds,), {"shift": shift, "base": base})
        rec = self.tmp / ("rec-" + name)
        emit_public(test_key(), rec, "987654321")
        out = self.tmp / name
        plan = {"mode": "public_contract_terms", "symbols": ["EURUSD", "XAUUSD"], "startMs": START,
                "endMs": START + DAY, "readOnly": True}
        env = {"MXM_WAVE2_PLAN": json.dumps(plan), "GITHUB_RUN_ID": "987654321", "GITHUB_ACTIONS": "true",
               "RUNNER_TEMP": str(self.tmp)}
        err = io.StringIO()
        with mock.patch.dict(os.environ, env), mock.patch.object(col, "ReadOnlyBroker", broker), redirect_stderr(err):
            rc = col.main(["--recipient", str(rec), "--out", str(out)])
        with redirect_stderr(io.StringIO()):
            guard = pct.check_tree(out, "collection", self.fh)
        return rc, out, err.getvalue(), guard

    @staticmethod
    def _unseal_specs(out):
        from research.custody import unseal_new
        return json.loads(unseal_new((out / "sealed" / "contract_specs.json.sealed").read_bytes(),
                                     test_key(), "987654321"))

    @staticmethod
    def _clear_files(out):
        res = {}
        for p in sorted(out.rglob("*")):
            if p.is_file() and not p.name.endswith(".sealed"):
                b = p.read_bytes()
                if p.name == "manifest.json":
                    m = json.loads(b)
                    for f in (m.get("files") or {}).values():
                        if isinstance(f, dict):
                            f.pop("sealedSha256", None)
                            f.pop("plainSha256", None)
                            f.pop("plainBytes", None)  # sealed plaintext size grows with the raw ID digits
                    b = json.dumps(m, sort_keys=True).encode()
                res[p.relative_to(out).as_posix()] = b
        return res

    def test_builder_maps_raw_to_ordinals_by_min_symbol_id(self):
        # symbolIds 100..104; groups: 53592 -> min 100, 53589 -> min 101, 61000 -> min 104
        d = pct.build_public_terms(self._specs([53592, 53589, None, 53592, 61000]))
        self.assertEqual([r.get("leverageId") for r in d["symbols"]], [1, 2, None, 1, 3])
        pct.validate_public_terms(d)
        # order follows min symbolId, NOT ascending raw ID: 13 (sid 100) -> 1, 7 (sid 101) -> 2, 11 (sid 102) -> 3
        self.assertEqual(pct.leverage_ordinal_map(self._specs([13, 7, 11])["symbols"]), {13: 1, 7: 2, 11: 3})

    def test_ordinal_order_independent_of_raw_id_order_and_deterministic(self):
        # same grouping and symbolIds, raw IDs reversed in magnitude -> identical ordinals per symbol
        a = pct.build_public_terms(self._specs([900, 500, 100, 900, 500]))
        b = pct.build_public_terms(self._specs([100, 500, 900, 100, 500]))
        self.assertEqual([r.get("leverageId") for r in a["symbols"]], [1, 2, 3, 1, 2])
        self.assertEqual([r.get("leverageId") for r in a["symbols"]], [r.get("leverageId") for r in b["symbols"]])
        syms = self._specs([900, 500, 100, 900, 500])["symbols"]
        self.assertEqual(pct.leverage_ordinal_map(syms), pct.leverage_ordinal_map(list(reversed(syms))))
        # group whose minimum symbolId is smallest gets ordinal 1 even if its raw ID is the largest
        c = pct.build_public_terms(self._specs([None, 5, 3, 5, 3]))
        self.assertEqual([r.get("leverageId") for r in c["symbols"]], [None, 1, 2, 1, 2])

    def test_large_raw_ids_absent_from_public(self):
        raw = [1535891, 1535892, 1535893]
        text = self._dump(pct.build_public_terms(self._specs(raw))).decode()
        for v in raw:
            self.assertNotIn(str(v), text)
        self.assertNotRegex(text, r'"leverageId": ?[0-9]{4,}')

    def test_differential_shift_public_byte_identical(self):
        base = [53589, 53591, 53589, None, 51757]
        a = pct.build_public_terms(self._specs(base, failed=(53591,)))
        b = pct.build_public_terms(self._specs([x + 1_000_000 if x is not None else None for x in base],
                                               failed=(53591 + 1_000_000,)))
        c = pct.build_public_terms(self._specs([x * 7 + 3 if x is not None else None for x in base],
                                               failed=(53591 * 7 + 3,)))
        self.assertEqual(self._dump(a), self._dump(b))
        self.assertEqual(self._dump(a), self._dump(c))
        self.assertIs(a["dynamicLeverageComplete"], False)

    def test_failed_lids_mapped_on_raw_ids(self):
        legacy = {"dynamicLeverageCaptureErrors": [{"leverageId": 2, "code": "TIMEOUT"}],
                  "symbols": [{"symbol": "EURUSD", "symbolId": 1, "leverageId": 2},
                              {"symbol": "XAUUSD", "symbolId": 2, "leverageId": 7},
                              {"symbol": "GBPUSD", "symbolId": 3, "leverageId": 11}]}
        d = pct.build_public_terms(legacy)
        self.assertEqual(d["dynamicLeverageStatusCounts"], {"FAILED_UNKNOWN": 1, "NOT_REQUESTED": 2})
        self.assertEqual([r["leverageId"] for r in d["symbols"]], [1, 2, 3])
        pct.validate_public_terms(d)

    def test_o2_small_noncontiguous_raw_ids(self):
        d = pct.build_public_terms(self._specs([7, 11, 13, 7]))
        self.assertEqual([r["leverageId"] for r in d["symbols"]], [1, 2, 3, 1])
        pct.validate_public_terms(d)
        for bad in ([7, 11, 13, 7], [1, 2, 4, 1], [0, 1, 2, 0], [2, 3, 4, 2]):
            forged = json.loads(json.dumps(d))
            for r, v in zip(forged["symbols"], bad):
                r["leverageId"] = v
            with self.assertRaises(pct.PublicTermsLeak) as cm:
                pct.validate_public_terms(forged)
            self.assertEqual(_code(cm), "LEVERAGE_ID_NOT_PER_RUN_ORDINAL", bad)

    def test_check_tree_rejects_raw_leverage_id(self):
        root = self.tmp / "tree"
        (root / "public").mkdir(parents=True)
        d = pct.build_public_terms(self._specs([53589, 53591]))
        (root / pct.PUBLIC_TERMS_FILE).write_bytes(self._dump(d))
        self.fh.write_text("")
        with redirect_stderr(io.StringIO()):
            self.assertEqual(pct.check_tree(root, "collection", self.fh), 0)
        for r, v in zip(d["symbols"], (53589, 53591)):
            r["leverageId"] = v
        (root / "public").mkdir(parents=True, exist_ok=True)
        (root / pct.PUBLIC_TERMS_FILE).write_bytes(self._dump(d))
        err = io.StringIO()
        with redirect_stderr(err):
            self.assertEqual(pct.check_tree(root, "collection", self.fh), 1)
        self.assertIn("LEVERAGE_ID_NOT_PER_RUN_ORDINAL", err.getvalue())
        self.assertFalse((root / pct.PUBLIC_TERMS_FILE).exists())

    def test_e2e_collector_public_manifest_logs_without_raw_ids(self):
        results = {}
        for name, shift, base in (("e2e-large", 0, 53589), ("e2e-small", 0, 7), ("e2e-shift", 1_000_000, 53589)):
            rc, out, log, guard = self._collect(name, shift=shift, base=base)
            self.assertEqual((rc, guard), (0, 0), name)
            specs = self._unseal_specs(out)
            raw = sorted({r["leverageId"] for r in specs["symbols"] if r.get("leverageId") is not None})
            self.assertEqual(raw, [base + shift], name)  # raw ID kept in the sealed payload
            doc = json.loads((out / pct.PUBLIC_TERMS_FILE).read_text())
            self.assertEqual({r["leverageId"] for r in doc["symbols"]}, {1}, name)
            clear = self._clear_files(out)
            blob = b"\n".join(clear.values()).decode() + log
            self.assertNotRegex(blob, r'"leverageId": ?[0-9]{4,}')
            if base + shift != 1:
                self.assertNotRegex(blob, r'"leverageId": ?%d\b' % (base + shift), name)
                self.assertNotRegex(log, r"leverageId[^0-9]{0,4}%d\b" % (base + shift), name)
            results[name] = (clear, log)
        # observedAtMs/Utc are wall-clock capture times (differ between runs); everything else must be byte-identical
        def norm(files):
            out = {}
            for k, b in files.items():
                if k.endswith(".json"):
                    d = json.loads(b)
                    if isinstance(d, dict):
                        for f in ("observedAtMs", "observedAtUtc"):
                            d.pop(f, None)
                        if k == "manifest.json" and isinstance(d.get("status"), dict):
                            st = d["status"]
                            st.pop("startedUtc", None)
                            st.pop("finishedUtc", None)
                            if isinstance(st.get("publicTerms"), dict):
                                # digest of the public file, which embeds the wall-clock capture time
                                st["publicTerms"].pop("sha256", None)
                    b = json.dumps(d, sort_keys=True).encode()
                elif k == "SHA256SUMS":
                    continue  # digests of files that embed the capture time / sealed ciphertext
                out[k] = b
            return out
        a, b = norm(results["e2e-large"][0]), norm(results["e2e-shift"][0])
        da = json.loads(results["e2e-large"][0][pct.PUBLIC_TERMS_FILE])
        db = json.loads(results["e2e-shift"][0][pct.PUBLIC_TERMS_FILE])
        for f in ("observedAtMs", "observedAtUtc"):
            da.pop(f, None)
            db.pop(f, None)
        self.assertEqual(da, db)
        self.assertEqual(sorted(a), sorted(b))
        for k in a:
            self.assertEqual(a[k], b[k], k)
        self.assertEqual(results["e2e-large"][1], results["e2e-shift"][1])
