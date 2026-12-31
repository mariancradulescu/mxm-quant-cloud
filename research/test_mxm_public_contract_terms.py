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
        self.assertEqual(row["dynamicLeverageTiers"], [{"volume": 1_000_000, "leverage": 3000}])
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
        self.assertEqual(ms, {"17922364931", "17933288218", "17943789246", "17940033755"})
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
               "symbols": []}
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


if __name__ == "__main__":
    unittest.main()
