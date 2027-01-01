"""Roster comparison mutants (DIRECTOR ask-easj6u). Each entry: (id, description, old, new, target)."""
M = "research/mxm_universe_roster_compare.py"
W = ".github/workflows/mxm-universe-roster-compare.yml"
TEST_MODULE = "research.test_mxm_universe_roster_compare"
MUTANTS = [
 ("R01", "reference zip digest pin ignored", '    if pinned and _sha(data) != pinned:\n        fail(code)', '    if False:\n        fail(code)', M),
 ("R02", "reference ciphertext digest pin ignored", ' or (pin_cipher and _sha(blob) != pin_cipher):', ':', M),
 ("R03", "reference receipt count not checked", '            or receipt.get("fullAccountInstrumentCount") != u.INVENTORY_REFERENCE_COUNT:', ':', M),
 ("R04", "reference row count not checked", '    if len(out) != u.INVENTORY_REFERENCE_COUNT:\n        fail("REFERENCE_COUNT_MISMATCH")', '    if False:\n        fail("REFERENCE_COUNT_MISMATCH")', M),
 ("R05", "duplicate symbol id accepted", '    if len(set(ids)) != len(ids):\n        fail(tag + "_DUPLICATE_SYMBOL_ID")', '    if False:\n        fail(tag + "_DUPLICATE_SYMBOL_ID")', M),
 ("R06", "envelope run binding ignored", '    if str(env.get("workflowRunId")) != run_id:\n        fail("ENVELOPE_RUN_BINDING_INVALID")', '    if False:\n        fail("ENVELOPE_RUN_BINDING_INVALID")', M),
 ("R07", "D0 plaintext digest pin ignored", '    if pin_plain and _sha(plain) != pin_plain or meta.get("plainSha256") != _sha(plain):', '    if False:', M),
 ("R08", "missing custody key accepted", '    if not key:\n        fail("CUSTODY_KEY_MISSING")', '    if False:\n        fail("CUSTODY_KEY_MISSING")', M),
 ("R09", "installed key recipient not checked", '    if derive_recipient(key)[1] != EXPECTED_RECIPIENT:\n        fail("INSTALLED_KEY_RECIPIENT_MISMATCH")', '    if False:\n        fail("INSTALLED_KEY_RECIPIENT_MISMATCH")', M),
 ("R10", "added/removed swapped", '    added = [dict(obs[i], code=ADDED) for i in sorted(set(obs) - ref_ids)]\n    removed = [dict(ref[i], code=REMOVED) for i in sorted(ref_ids - set(obs))]', '    added = [dict(ref[i], code=ADDED) for i in sorted(ref_ids - set(obs))]\n    removed = [dict(obs[i], code=REMOVED) for i in sorted(set(obs) - ref_ids)]', M),
 ("R11", "sanitized roster row carries a margin field into the clear output", '        clean.append({"symbolId": r["symbolId"], "symbolName": name, "category": cat})', '        clean.append({"symbolId": r["symbolId"], "symbolName": name, "category": cat, "currentMinMarginEur": r.get("currentMinMarginEur")})', M),
 ("R12", "public item key allowlist not enforced", '    if not isinstance(x, dict) or set(x) != keys or type(x["symbolId"]) is not int or x["symbolId"] <= 0:', '    if not isinstance(x, dict) or type(x["symbolId"]) is not int or x["symbolId"] <= 0:', M),
 ("R13", "sealed-key refusal removed from output validation", '        refuse_sealed_keys(reference_doc)\n        refuse_sealed_keys(delta_doc)', '        pass', M),
 ("R14", "published reference count not required to be 5339", '    if len(ids) != u.INVENTORY_REFERENCE_COUNT or len(set(ids)) != len(ids) or ids != sorted(ids):', '    if len(set(ids)) != len(ids) or ids != sorted(ids):', M),
 ("R15", "delta added id present in reference accepted", '    if a & r or r - set(ids) or a & set(ids):', '    if a & r or r - set(ids):', M),
 ("R16", "check-tree accepts extra files", '        if not files <= allowed or not {PUBLIC_REFERENCE_FILE, PUBLIC_DELTA_FILE} <= files:', '        if not {PUBLIC_REFERENCE_FILE, PUBLIC_DELTA_FILE} <= files:', M),
 ("R17", "check-tree keeps clear files on failure", '        for p in (root / "public").glob("*") if (root / "public").is_dir() else []:\n            p.unlink(missing_ok=True)', '        pass', M),
 ("R18", "compare leaves clear files on failure", '        if (out / "public").is_dir():\n            for p in (out / "public").glob("*"):\n                p.unlink(missing_ok=True)', '        pass', M),
 ("R19", "compare returns success after failure", '        print("MXM_ROSTER_COMPARE_FAILED_CLOSED " + code, file=sys.stderr)\n        return 1', '        print("MXM_ROSTER_COMPARE_FAILED_CLOSED " + code, file=sys.stderr)\n        return 0', M),
 ("R20", "delta bound flag ignores the 53 cap", '                 "withinRosterDeltaBound": len(added) <= u.MAX_ROSTER_DELTA_ABS\n                 and len(removed) <= u.MAX_ROSTER_DELTA_ABS,', '                 "withinRosterDeltaBound": True,', M),
 ("W01", "valid upload also on failure (always)", '        if: success()\n        uses: actions/upload-artifact', '        if: always()\n        uses: actions/upload-artifact', W),
 ("W02", "job not restricted to main", "github.ref == 'refs/heads/main' && ", '', W),
 ("W03", "run_attempt 1 not required", " && github.run_attempt == 1", '', W),
 ("W04", "protected custody environment removed", '    environment: mxm-r3-custody-v1\n', '', W),
 ("W05", "reference artifact id not pinned in the download step", '          [ "$IN_REF_ID" = "13375915680" ] || { echo "::error::MXM_REFERENCE_ARTIFACT_NOT_PINNED"; exit 1; }\n', '', W),
]
