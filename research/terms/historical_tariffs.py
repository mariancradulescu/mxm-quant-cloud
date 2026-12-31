"""Reference loader for research/terms/historical_tariffs.v1.json and the OOS_DATED_TERMS gate.

Public API (CTRADER writes the C# parser against the same contract and research/terms/fixtures/parity_grid.json):

    table = load_table()                                   # validates schema, manifest sha256, intervals
    r = table.lookup("XAUUSD", open_ms, component="COMMISSION", scenario="central", purpose="DEV_DECISION")
    r.tariff, r.provenance, r.status, r.scenario, r.entry_id, r.labels

    label_capture(observed_ms, window_end_ms)              # OOS_DATED_TERMS / IN_WINDOW_DATED_TERMS / CAUSAL
    require_central_allowed(captures, window_from_ms, window_end_ms, historical_override)  # fail-closed gate
    central_case_status(results)                           # VERIFIED_CENTRAL / PROXY_CENTRAL

Refusals raise TermsRefused(code, labels); there is never a silent fallback to the current captured tariff.
"""
import hashlib
from bisect import bisect_left
import json
from dataclasses import dataclass, field
from decimal import Decimal, InvalidOperation
from pathlib import Path

HERE = Path(__file__).resolve().parent
TABLE_PATH = HERE / "historical_tariffs.v1.json"
ROLLOVER_PATH = HERE / "fixtures" / "rollover_instants.json"
ROLLOVER_SCHEMA_VERSION = "mxm.terms.rollover-instants.v1"
MANIFEST_PATH = HERE / "MANIFEST.json"
SCHEMA_VERSION = "mxm.terms.historical-tariffs.v1"
DEV_FROM_MS = 1727740800000
DEV_END_MS = 1759276800000

STATUSES = ("VERIFIED_ARCHIVED_OFFICIAL", "PROXY", "UNKNOWN")
COMPONENTS = ("COMMISSION", "FINANCING", "MARGIN")
SCENARIOS = ("central", "stress")
PURPOSES = ("DEV_DECISION", "QUALIFICATION", "SENSITIVITY", "REPORTING")
DEV_RESULT_PURPOSES = ("DEV_DECISION", "QUALIFICATION")      # anything that can feed a Dev result
CAPTURED_ALLOWED_PURPOSES = ("SENSITIVITY", "REPORTING")      # opt-in captured terms, never a Dev result
HOLDINGS = ("OVERNIGHT", "INTRADAY")                          # INTRADAY-only decisions do not need swap
MARGIN_BASES = ("RETAIL", "PROFESSIONAL_TIERS")
REQUIRED = {"COMMISSION": {None: ("commissionRate",)},
            "FINANCING": {"OVERNIGHT": ("swapLong", "swapShort"), "INTRADAY": ()},
            "MARGIN": {"RETAIL": ("retailMaxLeverage", "retailMarginPercent"), "PROFESSIONAL_TIERS": ("professionalTiers",)}}
BASES = ("PER_MILLION_NOTIONAL_USD", "PER_LOT", "PER_UNIT", "PERCENT_NOTIONAL")
SIDES = ("PER_SIDE", "ROUND_TURN")
COMMISSION_FIELDS = ("commissionRate", "commissionBasis", "commissionCurrency", "lotSizeUnits", "commissionSide",
                     "minCommissionPerSide")
FINANCING_FIELDS = ("swapLong", "swapShort", "swapUnit", "swapCurrency", "tripleDay", "cryptoWeekendRule", "valueSource",
                    "rolloverLocalTime", "rolloverTimezone")
MARGIN_FIELDS = ("retailMaxLeverage", "retailMarginPercent", "professionalTiers", "tiersNotionalCurrency", "accountCategory",
                 "valueSource")
FIELDS = {"COMMISSION": COMMISSION_FIELDS, "FINANCING": FINANCING_FIELDS, "MARGIN": MARGIN_FIELDS}

LABEL_OOS = "OOS_DATED_TERMS"
LABEL_IN_WINDOW = "IN_WINDOW_DATED_TERMS"
LABEL_CAUSAL = "CAUSAL"
LABEL_UNKNOWN = "TERMS_UNKNOWN"
LABEL_PROXY = "PROXY"
LABEL_CAPTURED = "CAPTURED_TERMS_FOR_SENSITIVITY"
LABEL_INTRADAY = "SWAP_NOT_REQUIRED_INTRADAY"
STRESS_SCENARIO_NAME = "STRESS_CURRENT_TARIFF"


class TermsRefused(Exception):
    def __init__(self, code, labels=()):
        super().__init__(code)
        self.code = code
        self.labels = tuple(labels)


class TermsUsageError(TermsRefused):
    """Caller error: captured (OOS-dated) terms requested for a Dev result without a QUANT prereg on the stress block."""


class TableInvalid(Exception):
    pass


class RolloverCalendar:
    """Pre-generated rollover instants (fixtures/rollover_instants.json). No runtime time-zone computation anywhere here."""

    def __init__(self, doc):
        if doc.get("schemaVersion") != ROLLOVER_SCHEMA_VERSION:
            raise TableInvalid("ROLLOVER_SCHEMA_VERSION")
        raw = doc.get("instantsUtcMs")
        if not raw or not all(isinstance(x, str) and x.isdigit() and x.isascii() for x in raw):
            raise TableInvalid("ROLLOVER_INSTANT_NOT_DECIMAL_STRING")
        if hashlib.sha256(",".join(raw).encode("ascii")).hexdigest() != doc.get("instantsSha256"):
            raise TableInvalid("ROLLOVER_SHA256_MISMATCH")
        inst = tuple(int(x) for x in raw)
        if any(b <= a for a, b in zip(inst, inst[1:])):
            raise TableInvalid("ROLLOVER_NOT_STRICTLY_INCREASING")
        self.from_ms = int(doc["interval"]["fromUtcMs"])
        self.to_ms = int(doc["interval"]["toExclusiveUtcMs"])
        if doc.get("count") != str(len(inst)) or inst[0] < self.from_ms or inst[-1] != self.to_ms:
            raise TableInvalid("ROLLOVER_INTERVAL_INCONSISTENT")
        self.timezone = doc["source"]["timezone"]
        self.local_time = doc["source"]["localTime"]
        self.instants = inst

    def next_at_or_after(self, open_ms):
        """First listed instant >= open_ms; None when open_ms is outside [from, toExclusive)."""
        if not (self.from_ms <= open_ms < self.to_ms):
            return None
        return self.instants[bisect_left(self.instants, open_ms)]


def load_rollover(path=ROLLOVER_PATH, manifest_path=None, verify_manifest=False):
    path = Path(path)
    raw = path.read_bytes()
    if verify_manifest:
        man = json.loads(Path(manifest_path or MANIFEST_PATH).read_text(encoding="utf-8"))
        if man.get("files", {}).get("fixtures/" + path.name) != hashlib.sha256(raw).hexdigest():
            raise TableInvalid("MANIFEST_SHA256_MISMATCH:" + path.name)
    doc = json.loads(raw.decode("utf-8"), parse_float=lambda s: (_ for _ in ()).throw(TableInvalid("FLOAT_IN_ROLLOVER:" + s)),
                     parse_int=lambda s: (_ for _ in ()).throw(TableInvalid("BARE_NUMBER_IN_ROLLOVER:" + s)))
    return RolloverCalendar(doc)


@dataclass(frozen=True)
class TariffResult:
    symbol: str
    open_ms: int
    component: str
    scenario: str
    status: str
    entry_id: str
    tariff: dict
    provenance: dict
    labels: tuple = field(default_factory=tuple)
    captured_required: tuple = field(default_factory=tuple)  # null fields the caller must take from the capture (opt-in)

    @property
    def is_verified(self):
        return self.status == "VERIFIED_ARCHIVED_OFFICIAL"


def _dec(v, where):
    if not isinstance(v, str) or "e" in v.lower() or v.strip() != v or v == "":
        raise TableInvalid("NUMBER_NOT_EXACT_DECIMAL_STRING:" + where)
    try:
        d = Decimal(v)
    except InvalidOperation:
        raise TableInvalid("NUMBER_NOT_EXACT_DECIMAL_STRING:" + where)
    if not d.is_finite():
        raise TableInvalid("NUMBER_NOT_FINITE:" + where)
    return d


def _int_ms(v, where):
    d = _dec(v, where)
    if d != d.to_integral_value() or d < 0:
        raise TableInvalid("MS_NOT_NONNEGATIVE_INTEGER:" + where)
    return int(d)


def _validate_block(component, blk, where):
    if not isinstance(blk, dict) or tuple(sorted(blk)) != tuple(sorted(FIELDS[component])):
        raise TableInvalid("BLOCK_FIELDS_INCOMPLETE:" + where)
    if component == "COMMISSION":
        _dec(blk["commissionRate"], where + ".commissionRate")
        if blk["commissionBasis"] not in BASES:
            raise TableInvalid("COMMISSION_BASIS_INVALID:" + where)
        if blk["commissionSide"] not in SIDES:
            raise TableInvalid("COMMISSION_SIDE_INVALID:" + where)
        if not isinstance(blk["commissionCurrency"], str):
            raise TableInvalid("COMMISSION_CURRENCY_MISSING:" + where)
        if blk["lotSizeUnits"] is not None:
            _dec(blk["lotSizeUnits"], where + ".lotSizeUnits")
        elif blk["commissionBasis"] == "PER_LOT" and _dec(blk["commissionRate"], where) != 0:
            raise TableInvalid("LOT_SIZE_REQUIRED_FOR_PER_LOT:" + where)
        m = blk["minCommissionPerSide"]
        if m is not None:
            if tuple(sorted(m)) != ("amount", "basis", "currency"):
                raise TableInvalid("MIN_COMMISSION_FIELDS:" + where)
            _dec(m["amount"], where + ".min.amount")
    elif component == "FINANCING":
        for k in ("swapLong", "swapShort"):
            if blk[k] is not None:
                _dec(blk[k], where + "." + k)
    else:
        for k in ("retailMaxLeverage", "retailMarginPercent"):
            if blk[k] is not None:
                _dec(blk[k], where + "." + k)
        tiers = blk["professionalTiers"]
        if tiers is not None:
            prev = Decimal(0)
            for n, t in enumerate(tiers):
                if tuple(sorted(t)) != ("fromNotional", "marginPercent", "toNotional"):
                    raise TableInvalid("TIER_FIELDS:" + where)
                lo = _dec(t["fromNotional"], where + ".tier.from")
                if lo != prev:
                    raise TableInvalid("TIER_NOT_CONTIGUOUS:" + where)
                _dec(t["marginPercent"], where + ".tier.margin")
                if t["toNotional"] is None:
                    if n != len(tiers) - 1:
                        raise TableInvalid("TIER_OPEN_NOT_LAST:" + where)
                else:
                    prev = _dec(t["toNotional"], where + ".tier.to")
                    if prev <= lo:
                        raise TableInvalid("TIER_EMPTY:" + where)


def validate(doc):
    """Structural validation equivalent to historical_tariffs.schema.v1.json plus the interval invariants."""
    if doc.get("schemaVersion") != SCHEMA_VERSION:
        raise TableInvalid("SCHEMA_VERSION_UNKNOWN")
    symbols = doc.get("symbols")
    sources = doc.get("sources")
    if not isinstance(symbols, dict) or not isinstance(sources, dict) or not isinstance(doc.get("entries"), list):
        raise TableInvalid("TOP_LEVEL_INVALID")
    per_key = {}
    for e in doc["entries"]:
        eid = e.get("id", "?")
        if e.get("component") not in COMPONENTS:
            raise TableInvalid("COMPONENT_INVALID:" + eid)
        if e.get("status") not in STATUSES:
            raise TableInvalid("STATUS_INVALID:" + eid)
        frm = _int_ms(e["effectiveFromUtcMs"], eid + ".from")
        to = None if e["effectiveToUtcMs"] is None else _int_ms(e["effectiveToUtcMs"], eid + ".to")
        if to is not None and to <= frm:
            raise TableInvalid("INTERVAL_EMPTY:" + eid)
        prov = e.get("provenance") or {}
        if e["status"] == "UNKNOWN":
            if e.get("central") is not None or e.get("stress") is not None:
                raise TableInvalid("UNKNOWN_MUST_NOT_CARRY_VALUES:" + eid)
        else:
            for sc in SCENARIOS:
                _validate_block(e["component"], e.get(sc), eid + "." + sc)
            ids = list(prov.get("centralSourceIds") or []) + list(prov.get("stressSourceIds") or [])
            if not prov.get("centralSourceIds") or any(i not in sources for i in ids):
                raise TableInvalid("PROVENANCE_MISSING:" + eid)
            for i in ids:
                if len(sources[i].get("sha256") or "") != 64:
                    raise TableInvalid("PROVENANCE_SHA_MISSING:" + eid)
        if e["status"] == "VERIFIED_ARCHIVED_OFFICIAL":
            for i in prov["centralSourceIds"]:
                s = sources[i]
                if s.get("kind") != "ARCHIVED_OFFICIAL_PAGE" or not s.get("archiveUrl") or not s.get("snapshotUtcMs"):
                    raise TableInvalid("VERIFIED_WITHOUT_ARCHIVED_OFFICIAL_SOURCE:" + eid)
        for sym in e.get("symbols") or []:
            if sym not in symbols:
                raise TableInvalid("SYMBOL_NOT_DECLARED:" + eid + ":" + sym)
            per_key.setdefault((sym, e["component"]), []).append((frm, to, eid))
    for (sym, comp), ivs in per_key.items():
        ivs.sort()
        if ivs[0][0] != 0:
            raise TableInvalid("GAP_AT_START:%s/%s" % (sym, comp))
        for (f1, t1, a), (f2, t2, b) in zip(ivs, ivs[1:]):
            if t1 is None or t1 > f2:
                raise TableInvalid("OVERLAP:%s/%s:%s/%s" % (sym, comp, a, b))
            if t1 < f2:
                raise TableInvalid("GAP:%s/%s:%s/%s" % (sym, comp, a, b))
        if ivs[-1][1] is not None:
            raise TableInvalid("GAP_AT_END:%s/%s" % (sym, comp))
    for sym in symbols:
        for comp in COMPONENTS:
            if (sym, comp) not in per_key:
                raise TableInvalid("SYMBOL_COMPONENT_UNCOVERED:%s/%s" % (sym, comp))
    return per_key


class TariffTable:
    def __init__(self, doc, rollover=None):
        self.doc = doc
        self._index = validate(doc)
        self._roll = rollover if rollover is not None else load_rollover()
        self._by_id = {e["id"]: e for e in doc["entries"]}

    def lookup(self, symbol, open_ms, component="COMMISSION", scenario="central", purpose="DEV_DECISION",
               holding="OVERNIGHT", margin_basis="RETAIL", allow_captured_terms_for_sensitivity=False,
               quant_prereg_id=None, forced_exit_ms=None, exit_margin_ms=None):
        """(symbol, open_ms, component) -> exactly one entry, or a refusal. Never a silent fallback to the capture.

        Null required fields refuse with TERMS_UNKNOWN: MARGIN (the field set of margin_basis) for every purpose, FINANCING
        swaps whenever holding == "OVERNIGHT". allow_captured_terms_for_sensitivity=True (opt-in, default False) lets the
        caller take a null field from the broker capture ONLY for SENSITIVITY / REPORTING (labels PROXY + OOS_DATED_TERMS +
        CAPTURED_TERMS_FOR_SENSITIVITY); with DEV_DECISION / QUALIFICATION it is a TermsUsageError unless quant_prereg_id is
        given AND scenario == "stress".
        holding="INTRADAY" is judged on the MAXIMUM POSSIBLE EXPOSURE, not on intent: a null swap is accepted only when the
        guaranteed forced exit plus the gap / failed-exit margin (Held+Pending) ends strictly before the symbol's next
        rollover at or after open_ms (forced_exit_ms + exit_margin_ms < rollover, exit_margin_ms > 0). Otherwise refuse.
        The rollover comes ONLY from fixtures/rollover_instants.json (first instant >= open_ms); open_ms outside its
        interval refuses with TERMS_UNKNOWN_ROLLOVER_OUT_OF_RANGE. No runtime time-zone computation.
        """
        if (component not in COMPONENTS or scenario not in SCENARIOS or purpose not in PURPOSES or holding not in HOLDINGS
                or margin_basis not in MARGIN_BASES or not isinstance(allow_captured_terms_for_sensitivity, bool)):
            raise ValueError("LOOKUP_ARGUMENT_INVALID")
        if not isinstance(open_ms, int) or isinstance(open_ms, bool):
            raise ValueError("OPEN_MS_NOT_INT")
        prereg = quant_prereg_id if isinstance(quant_prereg_id, str) and quant_prereg_id.strip() else None
        if allow_captured_terms_for_sensitivity and purpose in DEV_RESULT_PURPOSES:
            if prereg is None:
                raise TermsUsageError("CAPTURED_TERMS_FORBIDDEN_FOR_DEV_RESULT:%s/%s" % (symbol, purpose), (LABEL_OOS,))
            if scenario != "stress":
                raise TermsUsageError("CAPTURED_TERMS_PREREG_REQUIRES_STRESS:%s/%s" % (symbol, purpose), (LABEL_OOS,))
        ivs = self._index.get((symbol, component))
        if not ivs:
            raise TermsRefused("TERMS_MISSING:%s/%s" % (symbol, component), (LABEL_UNKNOWN, LABEL_OOS))
        hits = [eid for (f, t, eid) in ivs if f <= open_ms and (t is None or open_ms < t)]
        if len(hits) != 1:
            raise TermsRefused("TERMS_LOOKUP_NOT_UNIQUE:%s/%s/%d" % (symbol, component, open_ms), (LABEL_UNKNOWN,))
        e = self._by_id[hits[0]]
        frm = int(e["effectiveFromUtcMs"])
        if purpose in DEV_RESULT_PURPOSES and (open_ms >= DEV_END_MS or frm >= DEV_END_MS):
            raise TermsRefused("TERMS_EFFECTIVE_AFTER_DEV_USED_FOR_DEV:" + e["id"], (LABEL_OOS,))
        if e["status"] == "UNKNOWN":
            raise TermsRefused("TERMS_UNKNOWN:" + e["id"], (LABEL_UNKNOWN, LABEL_OOS))
        blk = e[scenario]
        key = None if component == "COMMISSION" else (holding if component == "FINANCING" else margin_basis)
        labels = (LABEL_PROXY,) if e["status"] == "PROXY" else ()
        if scenario == "stress":
            labels = labels + (STRESS_SCENARIO_NAME,)
        if component == "FINANCING" and holding == "INTRADAY":
            ok_int = lambda v: isinstance(v, int) and not isinstance(v, bool)  # noqa: E731
            if not (ok_int(forced_exit_ms) and ok_int(exit_margin_ms)) or forced_exit_ms < open_ms or exit_margin_ms <= 0:
                raise TermsRefused("TERMS_UNKNOWN_SWAP_NULL_EXPOSURE_UNPROVEN:" + e["id"], (LABEL_UNKNOWN,))
            if (blk["rolloverTimezone"], blk["rolloverLocalTime"]) != (self._roll.timezone, self._roll.local_time):
                raise TermsRefused("TERMS_UNKNOWN_ROLLOVER_SOURCE_MISMATCH:" + e["id"], (LABEL_UNKNOWN,))
            rollover = self._roll.next_at_or_after(open_ms)
            if rollover is None:
                raise TermsRefused("TERMS_UNKNOWN_ROLLOVER_OUT_OF_RANGE:%s:%d" % (e["id"], open_ms), (LABEL_UNKNOWN,))
            if not forced_exit_ms + exit_margin_ms < rollover:
                if any(blk[f] is None for f in ("swapLong", "swapShort")) and not allow_captured_terms_for_sensitivity:
                    raise TermsRefused("TERMS_UNKNOWN_SWAP_NULL_CROSSES_ROLLOVER:%s:%d" % (e["id"], rollover), (LABEL_UNKNOWN,))
                key = "OVERNIGHT"  # exposure reaches rollover: swap is required
            else:
                labels = labels + (LABEL_INTRADAY,)
        missing = tuple(f for f in REQUIRED[component][key] if blk[f] is None)
        if missing:
            if not allow_captured_terms_for_sensitivity:
                raise TermsRefused("TERMS_UNKNOWN_NULL_FIELD:%s:%s" % (e["id"], ",".join(missing)), (LABEL_UNKNOWN,))
            for lab in (LABEL_PROXY, LABEL_OOS, LABEL_CAPTURED):
                if lab not in labels:
                    labels = labels + (lab,)
            if prereg is not None and purpose in DEV_RESULT_PURPOSES:
                labels = labels + ("QUANT_PREREG:" + prereg,)
        prov = dict(e["provenance"])
        ids = prov["centralSourceIds"] if scenario == "central" else prov["stressSourceIds"]
        prov["sources"] = {i: self.doc["sources"][i] for i in ids}
        return TariffResult(symbol, open_ms, component, scenario, e["status"], e["id"], dict(blk), prov, labels, missing)


def file_sha256(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def load_table(path=TABLE_PATH, manifest_path=MANIFEST_PATH, verify_manifest=True, rollover_path=ROLLOVER_PATH):
    path = Path(path)
    raw = path.read_bytes()
    if verify_manifest:
        man = json.loads(Path(manifest_path).read_text(encoding="utf-8"))
        want = man.get("files", {}).get(path.name)
        if want != hashlib.sha256(raw).hexdigest():
            raise TableInvalid("MANIFEST_SHA256_MISMATCH:" + path.name)
    doc = json.loads(raw.decode("utf-8"), parse_float=lambda s: (_ for _ in ()).throw(TableInvalid("FLOAT_IN_TABLE:" + s)),
                     parse_int=lambda s: (_ for _ in ()).throw(TableInvalid("BARE_NUMBER_IN_TABLE:" + s)))
    roll = load_rollover(rollover_path, manifest_path, verify_manifest and Path(rollover_path) == ROLLOVER_PATH)
    return TariffTable(doc, roll)


# ---------------------------------------------------------------- OOS_DATED_TERMS gate (captured broker terms) ----

def label_capture(observed_ms, window_end_ms, window_from_ms=None):
    """Dating label of one captured terms record against an evaluation window [from, end)."""
    if observed_ms >= window_end_ms:
        return LABEL_OOS
    if window_from_ms is not None and observed_ms > window_from_ms:
        return LABEL_IN_WINDOW
    return LABEL_CAUSAL


def require_central_allowed(captures, window_from_ms, window_end_ms, historical_override=None):
    """Fail-closed: captured terms dated after the window may not price the central case without a historical override.

    captures: {symbol: observed_ms}. historical_override: a TariffTable (or None). Returns the per-symbol labels; raises
    TermsRefused(OOS_DATED_TERMS_CENTRAL_WITHOUT_HISTORICAL_OVERRIDE) when any OOS-dated symbol has no table coverage.
    """
    labels = {s: label_capture(o, window_end_ms, window_from_ms) for s, o in sorted(captures.items())}
    bad = [s for s, lab in labels.items() if lab != LABEL_CAUSAL and
           (historical_override is None or (s, "COMMISSION") not in historical_override._index)]
    if bad:
        raise TermsRefused("OOS_DATED_TERMS_CENTRAL_WITHOUT_HISTORICAL_OVERRIDE:" + ",".join(bad), (LABEL_OOS,))
    return labels


def central_case_status(results):
    """VERIFIED_CENTRAL only if every central result is VERIFIED_ARCHIVED_OFFICIAL; otherwise PROXY_CENTRAL."""
    results = list(results)
    if not results or any(r.scenario != "central" for r in results):
        raise ValueError("CENTRAL_RESULTS_REQUIRED")
    return "VERIFIED_CENTRAL" if all(r.is_verified for r in results) else "PROXY_CENTRAL"


def terms_dating_report(native_terms_dating, symbols, window_from_ms, window_end_ms, table=None):
    """Public block for custody reports: the native run is the STRESS scenario; the central case comes from the table."""
    table = table or load_table()
    probe = max(window_from_ms, min(window_end_ms - 1, DEV_END_MS - 1))
    central, refused = {}, {}
    results = []
    for s in sorted(symbols):
        try:
            r = table.lookup(s, probe, "COMMISSION", "central", "REPORTING")
            results.append(r)
            central[s] = {"status": r.status, "entryId": r.entry_id, "tariff": r.tariff}
        except TermsRefused as ex:
            refused[s] = {"code": ex.code, "labels": list(ex.labels)}
    status = "REFUSED" if refused else (central_case_status(results) if results else "REFUSED")
    return {"label": LABEL_OOS, "nativeScenario": STRESS_SCENARIO_NAME, "nativeCentralEvaluated": False,
            "native": native_terms_dating, "centralCaseCommissionStatus": status,
            "centralCaseFinancingStatus": "PROXY_CENTRAL", "centralCommissionBySymbol": central,
            "refusedSymbols": refused, "table": "research/terms/historical_tariffs.v1.json",
            "tableSha256": file_sha256(TABLE_PATH)}
