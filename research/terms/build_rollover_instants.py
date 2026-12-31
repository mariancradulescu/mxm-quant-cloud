"""Deterministic rollover calendar for INTRADAY null-swap decisions (CTRADER parity requirement).

The decision path (historical_tariffs.py, CTRADER's C# parser, Replay, Cloud) never computes a time zone at runtime: it reads
research/terms/fixtures/rollover_instants.json and takes the first listed instant >= open_ms. The IANA zone is used ONLY here.

    python3 -m research.terms.build_rollover_instants           # (re)write the file
    python3 -m research.terms.build_rollover_instants --check   # CI: recompute and compare (tzdataVersion is informational)
                                                                #     + coverage guard (WARN < 365 days left, FAIL < 90)

Rule: one rollover per calendar day (weekends included, conservative) at 17:00 America/New_York (= cTrader server midnight).
Interval: from = the first finite boundary of historical_tariffs.v1.json widened to a whole UTC year minus MARGIN_YEARS;
end = COVERAGE_END_DATE inclusive (or the table-derived end + MARGIN_YEARS, whichever is later); toExclusiveUtcMs = the
last listed instant, so every open in [fromUtcMs, toExclusiveUtcMs) has an instant >= open.
Instants after GENERATED_ON are a PROJECTION of the DST rules of the tzdata that generated them (tzdataVersion) and are
revalidated at every annual renewal (regenerate, refresh the MANIFEST pin, open a PR).
instantsSha256 = sha256 of the ASCII ","-joined decimal instants.
"""
import hashlib
import json
import os
import sys
import time
import zoneinfo
from datetime import date, datetime, timedelta, timezone
from pathlib import Path

HERE = Path(__file__).resolve().parent
TABLE = HERE / "historical_tariffs.v1.json"
OUT = HERE / "fixtures" / "rollover_instants.json"
SCHEMA_VERSION = "mxm.terms.rollover-instants.v1"
ROLLOVER_TIMEZONE = "America/New_York"
ROLLOVER_LOCAL_TIME = "17:00"
MARGIN_YEARS = 1
COVERAGE_END_DATE = "2030-12-31"   # inclusive; bump at the annual renewal
GENERATED_ON = "2026-12-31"        # UTC date of this generation; bump at the annual renewal
GUARD_WARN_DAYS = 365
GUARD_FAIL_DAYS = 90
DAY_MS = 86400000


def tzdata_version():
    for base in zoneinfo.TZPATH:
        p = Path(base) / "tzdata.zi"
        if p.is_file():
            first = p.read_text(encoding="utf-8", errors="replace").splitlines()[0]
            if first.startswith("# version "):
                return "system-tzdata " + first[len("# version "):].strip()
    try:
        import importlib.metadata as md
        return "pypi-tzdata " + md.version("tzdata")
    except Exception:  # noqa: BLE001
        return "UNKNOWN"


def table_bounds():
    doc = json.loads(TABLE.read_text(encoding="utf-8"))
    b = set()
    for e in doc["entries"]:
        f = int(e["effectiveFromUtcMs"])
        if f > 0:
            b.add(f)
        if e["effectiveToUtcMs"] is not None:
            b.add(int(e["effectiveToUtcMs"]))
    return min(b), max(b)


def _year(ms):
    return datetime.fromtimestamp(ms // 1000, timezone.utc).year


def _jan1_ms(year):
    return int(datetime(year, 1, 1, tzinfo=timezone.utc).timestamp()) * 1000


def instants_between(from_ms, to_ms):
    """Every rollover instant in [from_ms, to_ms), UTC ms, computed from the IANA zone (generator only)."""
    z = zoneinfo.ZoneInfo(ROLLOVER_TIMEZONE)
    h, m = (int(x) for x in ROLLOVER_LOCAL_TIME.split(":"))
    d = datetime.fromtimestamp(from_ms // 1000, timezone.utc).date() - timedelta(days=1)
    out = []
    while True:
        ms = int(datetime(d.year, d.month, d.day, h, m, tzinfo=z).timestamp()) * 1000
        if ms >= to_ms:
            return out
        if ms >= from_ms:
            out.append(ms)
        d += timedelta(days=1)


def build():
    lo, hi = table_bounds()
    frm = _jan1_ms(_year(lo) - MARGIN_YEARS)
    y, mth, dd = (int(x) for x in COVERAGE_END_DATE.split("-"))
    end = max(int(datetime(y, mth, dd, tzinfo=timezone.utc).timestamp()) * 1000 + DAY_MS, _jan1_ms(_year(hi) + 1 + MARGIN_YEARS))
    inst = instants_between(frm, end)
    gy, gm, gd = (int(x) for x in GENERATED_ON.split("-"))
    gen_ms = int(datetime(gy, gm, gd, tzinfo=timezone.utc).timestamp()) * 1000
    raw = [str(x) for x in inst]
    return {
        "schemaVersion": SCHEMA_VERSION,
        "source": {"timezone": ROLLOVER_TIMEZONE, "localTime": ROLLOVER_LOCAL_TIME,
                   "rule": "one rollover per calendar day (weekends included, conservative) at 17:00 America/New_York = cTrader server midnight",
                   "generator": "research/terms/build_rollover_instants.py"},
        "tzdataVersion": tzdata_version(),
        "interval": {"fromUtcMs": str(frm), "toExclusiveUtcMs": raw[-1],
                     "tableFiniteBoundsUtcMs": [str(lo), str(hi)], "marginYears": str(MARGIN_YEARS),
                     "coverageEndDateInclusive": COVERAGE_END_DATE,
                     "semantics": "[fromUtcMs, toExclusiveUtcMs): first instant >= open; outside -> TERMS_UNKNOWN_ROLLOVER_OUT_OF_RANGE"},
        "futureInstantsPolicy": {
            "generatedOnUtcDate": GENERATED_ON, "projectionFromUtcMs": str(gen_ms),
            "projectedCount": str(sum(1 for x in inst if x >= gen_ms)),
            "rule": "instants >= projectionFromUtcMs are a PROJECTION of the DST rules in the tzdata recorded in tzdataVersion; "
                    "they are revalidated (regenerated and diffed) at every annual renewal",
            "renewal": "annual: python3 -m research.terms.build_historical_tariffs (regenerates this file and the MANIFEST pin), open a PR",
            "guard": "build_rollover_instants --check WARNs when coverage left < %d days and FAILs when < %d days" % (GUARD_WARN_DAYS, GUARD_FAIL_DAYS)},
        "count": str(len(raw)),
        "shaRule": "sha256 of the ASCII ','-joined decimal instants",
        "instantsSha256": hashlib.sha256(",".join(raw).encode("ascii")).hexdigest(),
        "instantsUtcMs": raw,
    }


def dumps(obj):
    return json.dumps(obj, indent=1, ensure_ascii=True) + "\n"


def check(path=OUT):
    """Recompute and compare every field except tzdataVersion (informational). Returns the list of drifted keys."""
    want = build()
    try:
        have = json.loads(Path(path).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return ["unreadable"]
    drift = [k for k in want if k != "tzdataVersion" and have.get(k) != want[k]]
    if set(have) != set(want):
        drift.append("keys")
    if not isinstance(have.get("tzdataVersion"), str) or not have.get("tzdataVersion"):
        drift.append("tzdataVersion")
    return drift


def guard_now_ms():
    v = os.environ.get("MXM_ROLLOVER_GUARD_NOW_MS")
    return int(v) if v else int(time.time()) * 1000


def coverage_guard(now_ms, path=OUT):
    """(level, days_left): FAIL when < GUARD_FAIL_DAYS of coverage remain, WARN when < GUARD_WARN_DAYS, else OK."""
    d = json.loads(Path(path).read_text(encoding="utf-8"))
    left_ms = int(d["interval"]["toExclusiveUtcMs"]) - now_ms
    if left_ms < GUARD_FAIL_DAYS * DAY_MS:
        return "FAIL", left_ms // DAY_MS
    if left_ms < GUARD_WARN_DAYS * DAY_MS:
        return "WARN", left_ms // DAY_MS
    return "OK", left_ms // DAY_MS


def main(argv):
    if "--check" in argv:
        level, left = coverage_guard(guard_now_ms())
        if level == "FAIL":
            print("ROLLOVER_COVERAGE_FAIL days_left=%d (< %d): regenerate and renew now" % (left, GUARD_FAIL_DAYS))
            return 2
        if level == "WARN":
            print("::warning::ROLLOVER_COVERAGE_WARN days_left=%d (< %d): annual renewal due" % (left, GUARD_WARN_DAYS))
        else:
            print("ROLLOVER_COVERAGE_OK days_left=%d" % left)
        drift = check()
        have = json.loads(OUT.read_text(encoding="utf-8")).get("tzdataVersion") if OUT.exists() else None
        if drift:
            print("ROLLOVER_INSTANTS_DRIFT:" + ",".join(drift))
            return 1
        print("ROLLOVER_INSTANTS_OK file_tzdata=%s runtime_tzdata=%s" % (have, tzdata_version()))
        return 0
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(dumps(build()), encoding="utf-8")
    print("ROLLOVER_INSTANTS_BUILT")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
