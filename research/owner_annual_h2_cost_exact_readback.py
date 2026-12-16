"""Read back cost components from an already authorized restored #1233 ZIP.
No restoration, credentials, network, broker access or economic replay.
Never emit individual positions or classify absent components as zero.
"""
import argparse
from collections import Counter
from decimal import Decimal, localcontext
import hashlib
import json
from pathlib import Path
import zipfile

ARCHIVE_SHA = "753a28f9d4a54d8f037014f3f2b96eb35bc7654c84e3315b66fe57d90ba5b119"
ARCHIVE_SIZE = 352874016
PREFIX = "ANNUAL_H2_OBSERVER_RENEWAL"
MEMBERS = {
    PREFIX + "-closed.json": (161110, "fc0b3990797361f187ae736ac222c2aa7b12845305ae978c7b485aa5bf485db5"),
    PREFIX + "-annual-reconciled-closed.json": (189640, "993581a978dccfe0c3f8f7d0d45d8bfaf4cd7516683207147ed67efd74546c11"),
}
COMPONENTS = ("SpreadEur", "SlippageEur", "ConversionEur")
REQUIRED = ("GrossEur", "NetEur", "CommissionsEur", "FinancingEur")

def number(value):
    if isinstance(value, bool) or not isinstance(value, (int, Decimal)):
        raise ValueError("Non-numeric monetary field")
    result = Decimal(value)
    if not result.is_finite():
        raise ValueError("Nonfinite monetary field")
    return result

def analyze(closed, reconciled, expected_fragments, expected_complete):
    if len(closed) != expected_fragments or len(reconciled) != expected_fragments:
        raise ValueError("Unexpected fragment count")
    if any(type(x["CompletesRoundTrip"]) is not bool for x in closed):
        raise ValueError("Invalid completion flag")
    if sum(x["CompletesRoundTrip"] for x in closed) != expected_complete:
        raise ValueError("Unexpected complete count")
    def key(row):
        return json.dumps(row, sort_keys=True, default=str)
    if Counter(key(x) for x in closed) != Counter(key(x["Original"]) for x in reconciled):
        raise ValueError("Original/reconciled fragment multiset mismatch")
    with localcontext() as ctx:
        ctx.prec = 100
        totals = {k: Decimal(0) for k in REQUIRED + COMPONENTS}
        missing = Counter()
        absent = Counter()
        null = Counter()
        remainder = Decimal(0)
        known_residual = Decimal(0)
        incomplete_residual = Decimal(0)
        complete_residual_count = 0
        for row in closed:
            for k in REQUIRED:
                totals[k] += number(row[k])
            residual = number(row["GrossEur"]) - number(row["NetEur"]) - number(row["CommissionsEur"]) - number(row["FinancingEur"])
            remainder += residual
            for k in COMPONENTS:
                value = row.get(k)
                if value is None:
                    missing[k] += 1
                    (null if k in row else absent)[k] += 1
                else:
                    value = number(value)
                    totals[k] += value
                    residual -= value
            if any(row.get(k) is None for k in COMPONENTS):
                incomplete_residual += residual
            else:
                known_residual += residual
                complete_residual_count += int(residual != 0)
        late = sum((number(x["SignedLateFundingEur"]) for x in reconciled), Decimal(0))
        late_mismatches = sum(
            number(x["NetEur"]) != number(x["Original"]["NetEur"]) + number(x["SignedLateFundingEur"])
            for x in reconciled
        )
        return {
            "Fragments": len(closed), "Complete": expected_complete,
            "OriginalTotals": {k: str(totals[k]) for k in REQUIRED},
            "KnownComponentSubtotals": {k: str(totals[k]) for k in COMPONENTS},
            "MissingComponentCounts": {k: missing[k] for k in COMPONENTS},
            "AbsentComponentCounts": {k: absent[k] for k in COMPONENTS},
            "NullComponentCounts": {k: null[k] for k in COMPONENTS},
            "GrossMinusNetMinusCommissionMinusOrdinaryFunding": str(remainder),
            "ResidualOnCompleteComponentRows": str(known_residual),
            "NonzeroResidualCompleteComponentRows": complete_residual_count,
            "UnclassifiedResidualOnIncompleteRows": str(incomplete_residual),
            "SignedLateFunding": str(late),
            "ReconciledNetReported": str(sum((number(x["NetEur"]) for x in reconciled), Decimal(0))),
            "LateFundingIdentityMismatches": late_mismatches,
            "ExactComponentReconciliation": not missing and complete_residual_count == 0 and late_mismatches == 0,
            "EconomicQualification": False,
        }

def read_archive(path):
    if path.stat().st_size != ARCHIVE_SIZE:
        raise ValueError("Archive size mismatch")
    with path.open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != ARCHIVE_SHA:
            raise ValueError("Archive SHA256 mismatch")
    with zipfile.ZipFile(path) as archive:
        rows = []
        for name, (size, digest) in MEMBERS.items():
            entries = [x for x in archive.infolist() if x.filename == name]
            if len(entries) != 1 or entries[0].file_size != size:
                raise ValueError("Member identity mismatch")
            data = archive.read(entries[0])
            if len(data) != size or hashlib.sha256(data).hexdigest() != digest:
                raise ValueError("Member SHA256 mismatch")
            rows.append(json.loads(data, parse_float=Decimal))
    result = analyze(*rows, expected_fragments=364, expected_complete=358)
    # Frozen annual lineage at six-decimal reporting precision, not a
    # tolerance for fragment identity or proof of component completeness.
    original = result["OriginalTotals"]
    frozen = {"GrossEur": "56.229879", "NetEur": "-22.008381",
              "CommissionsEur": "44.622259", "FinancingEur": "0.000000"}
    with localcontext() as ctx:
        ctx.prec = 100
        from decimal import ROUND_HALF_EVEN
        matches = {k: Decimal(original[k]).quantize(Decimal("0.000001"), rounding=ROUND_HALF_EVEN)
                   == Decimal(v) for k, v in frozen.items()}
    return {"SourceArchiveSha256": ARCHIVE_SHA, "SourceMembers": list(MEMBERS),
            "FrozenAnnualLineageBlob": "6476421e2b57f6714ee5a185b33430ce1011b1ce",
            "FrozenAnnualReportedSixDecimalMatches": matches,
            "FrozenAnnualReportedTotalsMatch": all(matches.values()), **result}

def fixture():
    x = dict(GrossEur=10, NetEur=5, CommissionsEur=1, FinancingEur=0,
             SpreadEur=2, SlippageEur=1, ConversionEur=1, CompletesRoundTrip=True)
    y = dict(x, ConversionEur=None, CompletesRoundTrip=False)
    z = [dict(Original=x, SignedLateFundingEur=1, NetEur=6),
         dict(Original=y, SignedLateFundingEur=0, NetEur=5)]
    result = analyze([x, y], z, 2, 1)
    assert result["UnclassifiedResidualOnIncompleteRows"] == "1"
    assert result["KnownComponentSubtotals"]["ConversionEur"] == "1"
    assert not result["ExactComponentReconciliation"]
    assert analyze([x], z[:1], 1, 1)["ExactComponentReconciliation"]
    # Ordinary financing is signed cost; late funding is signed cash.
    credit = dict(x, FinancingEur=Decimal("-0.125"), NetEur=Decimal("5.125"))
    debit = dict(x, FinancingEur=Decimal("0.375"), NetEur=Decimal("4.625"))
    both = [dict(Original=credit, SignedLateFundingEur=Decimal("-0.25"), NetEur=Decimal("4.875")),
            dict(Original=debit, SignedLateFundingEur=Decimal("0.5"), NetEur=Decimal("5.125"))]
    result = analyze([credit, debit], both, 2, 2)
    assert result["ExactComponentReconciliation"]
    assert Decimal(result["OriginalTotals"]["FinancingEur"]) == Decimal("0.25")
    assert Decimal(result["ReconciledNetReported"]) == Decimal("10")
    altered = [both[0], dict(both[1], NetEur=Decimal("5.126"))]
    assert analyze([credit, debit], altered, 2, 2)["LateFundingIdentityMismatches"] == 1
    absent = dict(x)
    del absent["ConversionEur"]
    result = analyze([absent, y], [
        dict(Original=absent, SignedLateFundingEur=0, NetEur=5),
        dict(Original=y, SignedLateFundingEur=0, NetEur=5)], 2, 1)
    assert result["AbsentComponentCounts"]["ConversionEur"] == 1
    assert result["NullComponentCounts"]["ConversionEur"] == 1
    assert result["MissingComponentCounts"]["ConversionEur"] == 2
    assert not result["ExactComponentReconciliation"]
    zero = dict(x, ConversionEur=0, NetEur=6)
    result = analyze([zero], [dict(Original=zero, SignedLateFundingEur=0, NetEur=6)], 1, 1)
    assert result["ExactComponentReconciliation"]
    assert result["MissingComponentCounts"]["ConversionEur"] == 0
    try:
        analyze([x], z[1:], 1, 1)
    except ValueError:
        pass
    else:
        raise AssertionError("Mismatched originals accepted")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", nargs="?", type=Path)
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        fixture()
        print("Synthetic cost fixture passed")
    if args.archive is not None:
        print(json.dumps(read_archive(args.archive), indent=2))
    if args.archive is None and not args.self_test:
        parser.error("Provide an authorized restored archive or --self-test")
