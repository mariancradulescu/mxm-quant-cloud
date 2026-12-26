"""Offline semantic joins for continuous observer journals; no economic certification."""
from collections import Counter
import json
import re
from decimal import Decimal, localcontext


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def strict_read(path):
    def pairs(items):
        result = {}
        for k, v in items:
            require(k not in result, "OBSERVER_DUPLICATE_JSON_MEMBER")
            result[k] = v
        return result
    def reject(s):
        raise ValueError("OBSERVER_NONFINITE_JSON:" + s)
    return json.loads(path.read_text(encoding="utf-8"), parse_float=Decimal,
                      object_pairs_hook=pairs, parse_constant=reject)


def origin(row, outcome=False):
    k = (row["Symbol"], row["Horizon" if outcome else "H"], row["Side"],
         row["OriginAt" if outcome else "Origin"])
    require(type(k[0]) is str and bool(k[0]) and all(type(v) is int for v in k[1:])
            and k[1] in (1, 2) and k[2] in (-1, 1), "OBSERVER_ORIGIN_TYPE")
    return k


def semantic_equal(a, b):
    if type(a) is not type(b):
        return False
    if isinstance(a, dict):
        return a.keys() == b.keys() and all(semantic_equal(a[k], b[k]) for k in a)
    if isinstance(a, list):
        return len(a) == len(b) and all(semantic_equal(x, y) for x, y in zip(a, b))
    return a == b


def number(v):
    require(type(v) in (int, Decimal) and Decimal(v).is_finite(), "OBSERVER_NUMERIC_TYPE")
    return Decimal(v)


def validate_semantics(funnel, attempts, terminals, witnesses, generated, provenance, lineage, authority, common_events):
    expected = Counter((row["At"], origin(x), x["Classification"] == "ISSUED")
                       for row in funnel for x in row["OpportunityIdentities"]
                       if x["Classification"] in ("ISSUED", "REFUSED"))
    require(all(type(x["At"]) is int and type(x["Issued"]) is bool for x in attempts),
            "OBSERVER_ATTEMPT_TYPE")
    actual = Counter((x["At"], origin(x), x["Issued"]) for x in attempts)
    require(expected == actual, "OBSERVER_FUNNEL_ATTEMPT_KEY")
    by_attempt = {x["Identity"]: x for x in attempts}
    by_terminal = {x["Identity"]: x for x in terminals}
    by_generated = {x["Id"]: x for x in generated}
    require(len(by_attempt) == len(attempts) and len(by_terminal) == len(terminals)
            and len(by_generated) == len(generated), "OBSERVER_DUPLICATE_ID")
    require(len(witnesses) == len(terminals) and {x["Identity"] for x in witnesses} == by_terminal.keys(),
            "OBSERVER_WITNESS_POPULATION")
    accepted = {}
    for w in witnesses:
        a, t = by_attempt[w["Identity"]], by_terminal[w["Identity"]]
        require(a["Issued"] and type(w["Matured"]) is bool and type(t["Matured"]) is bool
                and w["At"] == t["At"] >= a["At"] and w["Matured"] == t["Matured"]
                and w["Disposition"] == t["Disposition"], "OBSERVER_TERMINAL_KEY")
        if not w["Matured"]:
            continue
        o = w["Outcome"]
        require(o is not None and set(o) == {"Id","Symbol","Side","Horizon","OriginAt","OpenedAt",
            "ClosedAt","AvailableAt","Units","InitialRiskEur","GrossEur","SpreadEur","SlippageEur",
            "CommissionsEur","ConversionEur","SignedFinancingEur","NetEur","BookDomain","PolicySource",
            "EvidenceSha256","MonetaryComplete","CurrentPolicy"}, "OBSERVER_NATIVE_OUTCOME_SCHEMA")
        require(o is not None and w["Disposition"] == "NEW_MATURE_ORIGIN"
                and not w["PriorHistoricalSources"] and not w["CommonOriginFills"]
                and origin(o, True) == origin(a) and o["Id"].startswith(a["Identity"] + "-P")
                and a["At"] <= o["OpenedAt"] < o["ClosedAt"] <= o["AvailableAt"] <= w["At"]
                and o["MonetaryComplete"] is True and o["CurrentPolicy"] is False
                and o["BookDomain"] == "DECLARED_CURRENT_TERMS_MODEL_REPLAY"
                and o["PolicySource"] == "ANNUAL_INDEPENDENT_EXECUTABLE_OBSERVER"
                and type(o["EvidenceSha256"]) is str and re.fullmatch(r"[a-fA-F0-9]{64}", o["EvidenceSha256"]) is not None
                and o["Id"] not in accepted, "OBSERVER_MATURE_WITNESS_KEY")
        path = w["Path"]
        require(len(path["Requests"]) == len(path["Fills"]) == 1 and bool(path["Closures"]),
                "OBSERVER_MATURE_PATH_COUNT")
        req, fill = path["Requests"][0], path["Fills"][0]
        require(req["Kind"] == "REQUEST_OPEN" and fill["Kind"] == "OPEN_FILL"
                and req["At"] == a["At"] and fill["At"] == o["OpenedAt"]
                and all(x["PositionId"] == o["Id"] and x["Symbol"] == o["Symbol"]
                        and x["Side"] == o["Side"] for x in (req, fill))
                and number(req["Units"]) == number(fill["Units"]) == number(o["Units"]) > 0
                and number(o["InitialRiskEur"]) > 0,
                "OBSERVER_MATURE_REQUEST_FILL_KEY")
        closed = path["Closures"]
        with localcontext() as ctx:
            ctx.prec = 100
            require(all(x["PositionId"] == o["Id"] and x["Symbol"] == o["Symbol"]
                        and x["OpenedAt"] == o["OpenedAt"] and o["OpenedAt"] < x["ClosedAt"] <= o["ClosedAt"]
                        and number(x["Units"]) > 0
                        and type(x["CompletesRoundTrip"]) is bool for x in closed)
                    and max(x["ClosedAt"] for x in closed) == o["ClosedAt"]
                    and closed[-1]["CompletesRoundTrip"] is True
                    and all(x["ClosedAt"] <= y["ClosedAt"] for x, y in zip(closed, closed[1:]))
                    and sum(x["CompletesRoundTrip"] for x in closed) == 1
                    and sum(number(x["Units"]) for x in closed) == number(o["Units"]),
                    "OBSERVER_MATURE_CLOSURE_KEY")
            # Compare native ledger reconciliation operands; preserve signed late cash.
            require(all(sum(number(x[k]) for x in closed) == number(o[k])
                        for k in ("GrossEur", "SpreadEur", "SlippageEur", "CommissionsEur", "ConversionEur")),
                    "OBSERVER_MATURE_CLOSURE_COST")
            reconciled = path["Reconciled"]
            require(len(reconciled) == len(closed) and
                    all(semantic_equal(x, y["Original"]) for x, y in zip(closed, reconciled)),
                    "OBSERVER_RECONCILED_FRAGMENT_IDENTITY")
            tolerance = Decimal("1e-20")
            for x in closed:
                require(abs(number(x["GrossEur"]) - sum(number(x[k]) for k in
                    ("SpreadEur", "SlippageEur", "CommissionsEur", "ConversionEur", "FinancingEur"))
                    - number(x["NetEur"])) <= tolerance, "OBSERVER_FRAGMENT_NET_IDENTITY")
            for x in reconciled:
                require(abs(number(x["NetEur"]) - number(x["Original"]["NetEur"])
                            - number(x["SignedLateFundingEur"])) <= tolerance,
                        "OBSERVER_LATE_FUNDING_IDENTITY")
            signed = sum(number(x["SignedLateFundingEur"]) for x in reconciled) - sum(
                number(x["FinancingEur"]) for x in closed)
            require(abs(signed - number(o["SignedFinancingEur"])) <= tolerance and
                    abs(sum(number(x["NetEur"]) for x in reconciled) - number(o["NetEur"])) <= tolerance and
                    abs(number(o["GrossEur"]) - sum(number(o[k]) for k in
                        ("SpreadEur", "SlippageEur", "CommissionsEur", "ConversionEur"))
                        + signed - number(o["NetEur"])) <= tolerance,
                    "OBSERVER_NATIVE_NET_IDENTITY")
        require(o["Id"] in by_generated and semantic_equal(o, by_generated[o["Id"]]),
                "OBSERVER_GENERATED_WITNESS_VALUE")
        accepted[o["Id"]] = o
    require(accepted.keys() == by_generated.keys(), "OBSERVER_MATURE_POPULATION_KEY")
    require(len(provenance) == len(generated) and len({x["Id"] for x in provenance}) == len(provenance),
            "OBSERVER_PROVENANCE_POPULATION_KEY")
    for p in provenance:
        o = accepted[p["Id"]]
        require(origin(p, True) == origin(o, True) and p["AvailableAt"] == o["AvailableAt"],
                "OBSERVER_PROVENANCE_WITNESS_KEY")
    # The unfiltered native selection stream is authoritative for the generated
    # subset. Repeated support queries are legitimate, so use sequence, not
    # an artificial uniqueness constraint on the economic query.
    require([x["Sequence"] for x in authority] == list(range(1, len(authority)+1)),
            "OBSERVER_NATIVE_SELECTION_SEQUENCE")
    expected_lineage = []
    event_keys = Counter((x["At"], x["PositionId"], x["Symbol"], x["Side"], x["Kind"])
                         for x in common_events)
    require(all(x["Kind"] in ("REQUEST_OPEN", "OPEN_FILL") for x in common_events)
            and all(n == 1 for n in event_keys.values()), "OBSERVER_COMMON_EVENT_UNIQUENESS")
    selected_events = Counter()
    for a in authority:
        require(a["Stage"] in ("SUPPORT_SELECTED", "REQUEST", "FILL"), "OBSERVER_NATIVE_STAGE")
        k = origin(a)
        require(type(a["At"]) is int and k[3] <= a["At"], "OBSERVER_NATIVE_DECISION_TIME")
        samples = a["SourceWeights"]
        require(all(type(x["OriginAt"]) is int and type(x["AvailableAt"]) is int
                    and x["OriginAt"] < k[3] and x["OriginAt"] <= x["AvailableAt"] < a["At"]
                    for x in samples), "OBSERVER_NATIVE_SOURCE_CAUSAL_TIME")
        if a["Stage"] in ("REQUEST", "FILL"):
            kind = "REQUEST_OPEN" if a["Stage"] == "REQUEST" else "OPEN_FILL"
            selected_events[(a["At"], a["Id"], a["Symbol"], a["Side"], kind)] += 1
        require(len({x["Id"] for x in samples}) == len(samples) and
                all(0 < number(x["Weight"]) <= 1 for x in samples),
                "OBSERVER_NATIVE_WEIGHT_DOMAIN")
        with localcontext() as ctx:
            ctx.prec = 100
            require(not samples or abs(sum(number(x["Weight"]) for x in samples) - 1) <= Decimal("1e-20"),
                    "OBSERVER_NATIVE_WEIGHT_NORMALIZATION")
        subset = [x for x in samples if x["Id"] in accepted]
        if not subset:
            continue
        if a["Stage"] in ("REQUEST", "FILL"):
            kind = "REQUEST_OPEN" if a["Stage"] == "REQUEST" else "OPEN_FILL"
            require(event_keys[(a["At"], a["Id"], a["Symbol"], a["Side"], kind)] == 1,
                    "OBSERVER_COMMON_STAGE_AUTHORITY")
        with localcontext() as ctx:
            ctx.prec = 100
            expected_lineage.append(dict(a, SourceWeights=subset, Sources=[x["Id"] for x in subset],
                Weight=sum(number(x["Weight"]) for x in subset),
                LatestAvailableAt=max(x["AvailableAt"] for x in subset),
                OldestAvailableAt=min(x["AvailableAt"] for x in subset)))
    require(selected_events == event_keys, "OBSERVER_COMMON_STAGE_BIJECTION")
    require(len(lineage) == len(expected_lineage), "OBSERVER_LINEAGE_POPULATION")
    for row, expected_row in zip(lineage, expected_lineage):
        require(row.keys() == expected_row.keys() and
                all(semantic_equal(row[k], expected_row[k]) for k in row if k != "Weight") and
                abs(number(row["Weight"]) - number(expected_row["Weight"])) <= Decimal("1e-20"),
                "OBSERVER_LINEAGE_NATIVE_SELECTION")
        weights = row["SourceWeights"]
        ids = row["Sources"]
        require(row["Stage"] in ("SUPPORT_SELECTED", "REQUEST", "FILL") and bool(weights)
                and ids == [x["Id"] for x in weights] and len(set(ids)) == len(ids),
                "OBSERVER_LINEAGE_SOURCE_KEY")
        k = origin(row)
        with localcontext() as ctx:
            ctx.prec = 100
            require(abs(sum(number(x["Weight"]) for x in weights) - number(row["Weight"])) <= Decimal("1e-20")
                    and all(0 < number(x["Weight"]) <= 1 for x in weights)
                    and min(x["AvailableAt"] for x in weights) == row["OldestAvailableAt"]
                    and max(x["AvailableAt"] for x in weights) == row["LatestAvailableAt"],
                    "OBSERVER_LINEAGE_WEIGHT_TIME")
        for source in weights:
            o = accepted[source["Id"]]
            require(origin(o, True)[:3] == k[:3] and source["OriginAt"] == o["OriginAt"] < k[3]
                    and source["AvailableAt"] == o["AvailableAt"] < row["At"],
                    "OBSERVER_LINEAGE_CAUSAL_SOURCE")


def fixture():
    from copy import deepcopy
    a = dict(Identity="CONTINUOUS_SHADOW_10_1", At=10, Symbol="X", H=1, Side=1, Origin=9, Issued=True)
    f = [dict(At=10, OpportunityIdentities=[dict(Symbol="X", H=1, Side=1, Origin=9, Classification="ISSUED")])]
    o = dict(Id=a["Identity"]+"-P1", Symbol="X", Horizon=1, Side=1, OriginAt=9, OpenedAt=11,
             ClosedAt=12, AvailableAt=13, MonetaryComplete=True, CurrentPolicy=False, Units=1, InitialRiskEur=1, SignedFinancingEur=0, BookDomain="DECLARED_CURRENT_TERMS_MODEL_REPLAY", PolicySource="ANNUAL_INDEPENDENT_EXECUTABLE_OBSERVER", EvidenceSha256="a"*64, NetEur=Decimal("0.1"))
    costs = dict(GrossEur=1, SpreadEur=Decimal("0.2"), SlippageEur=Decimal("0.1"),
                 CommissionsEur=Decimal("0.6"), ConversionEur=0)
    o.update(costs)
    ev = dict(PositionId=o["Id"], Symbol="X", Side=1, Units=1)
    path = dict(Requests=[dict(ev, Kind="REQUEST_OPEN", At=10)], Fills=[dict(ev, Kind="OPEN_FILL", At=11)],
                Closures=[dict(PositionId=o["Id"], Symbol="X", Units=1, OpenedAt=11, ClosedAt=12, CompletesRoundTrip=True, FinancingEur=0, NetEur=Decimal("0.1"), **costs)])
    path["Reconciled"] = [dict(Original=deepcopy(path["Closures"][0]), SignedLateFundingEur=0, NetEur=Decimal("0.1"))]
    t = dict(Identity=a["Identity"], At=13, Matured=True, Disposition="NEW_MATURE_ORIGIN")
    w = dict(t, Outcome=deepcopy(o), Path=path, PriorHistoricalSources=[], CommonOriginFills=[])
    p = {k:o[k] for k in ("Id", "Symbol", "Horizon", "Side", "OriginAt", "AvailableAt")}
    l = dict(Sequence=1, Id="common-P1", Stage="REQUEST", Symbol="X", H=1, Side=1, Origin=14, At=15, Sources=[o["Id"]], Weight=Decimal("0.25"),
             SourceWeights=[dict(Id=o["Id"], Weight=Decimal("0.25"), OriginAt=9, AvailableAt=13)],
             LatestAvailableAt=13, OldestAvailableAt=13)
    authority = {k:deepcopy(v) for k,v in l.items() if k not in ("Sources","Weight","LatestAvailableAt","OldestAvailableAt")}
    authority["SourceWeights"].append(dict(Id="reference", Weight=Decimal("0.75"), OriginAt=1, AvailableAt=2))
    events = [dict(At=15, PositionId="common-P1", Symbol="X", Side=1, Kind="REQUEST_OPEN")]
    args = [f, [a], [t], [w], [o], [p], [l], [authority], events]
    validate_semantics(*args)
    mutations = (
        (1, lambda x: x[0].update(Origin=8)),
        (2, lambda x: x[0].update(Disposition="OTHER")),
        (3, lambda x: x[0]["Path"]["Fills"][0].update(At=12)),
        (3, lambda x: x[0]["Path"]["Closures"][0].update(GrossEur=2)),
        (4, lambda x: x[0].update(NetEur=Decimal("0.2"))),
        (5, lambda x: x[0].update(AvailableAt=14)),
        (6, lambda x: x[0]["SourceWeights"][0].update(Weight=Decimal("0.5"))),
        (6, lambda x: x[0]["SourceWeights"][0].update(AvailableAt=12)),
        (6, lambda x: x[0].update(At=13)),
    )
    for index, mutate in mutations:
        bad = deepcopy(args)
        mutate(bad[index])
        try:
            validate_semantics(*bad)
        except (ValueError, KeyError):
            continue
        raise AssertionError("Equal-count semantic mutation accepted")
    for mode in ("net", "funding", "extra_funding", "weight", "duplicate", "omission", "stage", "negative"):
        bad = deepcopy(args)
        if mode == "net":
            bad[3][0]["Outcome"]["NetEur"] = bad[4][0]["NetEur"] = 999
        elif mode == "funding":
            bad[3][0]["Outcome"]["SignedFinancingEur"] = bad[4][0]["SignedFinancingEur"] = 8
        elif mode == "extra_funding":
            bad[3][0]["Outcome"]["FinancingEur"] = bad[4][0]["FinancingEur"] = 8
        elif mode == "weight":
            bad[6][0]["SourceWeights"][0]["Weight"] = bad[6][0]["Weight"] = Decimal("0.5")
        elif mode == "duplicate":
            bad[6].append(deepcopy(bad[6][0]))
        elif mode == "omission":
            bad[6].clear()
        elif mode == "stage":
            bad[6][0]["Stage"] = bad[7][0]["Stage"] = "FILL"
        else:
            c = bad[3][0]["Path"]["Closures"][0]
            other = deepcopy(c)
            c.update(Units=2, CompletesRoundTrip=False)
            other.update(Units=-1)
            bad[3][0]["Path"]["Closures"].append(other)
        try:
            validate_semantics(*bad)
        except (ValueError, KeyError):
            continue
        raise AssertionError("Coordinated mutation accepted: " + mode)
    for mode in ("relabel", "duplicate_request", "future_reference", "policy_domain", "missing_request", "cancelled_fragment_net"):
        bad = deepcopy(args)
        if mode == "relabel":
            bad[6][0]["Stage"] = bad[7][0]["Stage"] = "SUPPORT_SELECTED"
        elif mode == "duplicate_request":
            bad[7].append(dict(deepcopy(bad[7][0]), Sequence=2))
            bad[6].append(dict(deepcopy(bad[6][0]), Sequence=2))
        elif mode == "future_reference":
            bad[7][0]["SourceWeights"][1]["AvailableAt"] = 16
        elif mode == "policy_domain":
            bad[3][0]["Outcome"]["BookDomain"] = bad[4][0]["BookDomain"] = "INVENTED"
        elif mode == "missing_request":
            bad[6].clear(); bad[7].clear()
        else:
            c = bad[3][0]["Path"]["Closures"][0]
            other = deepcopy(c)
            for x in (c, other):
                for key in ("Units","GrossEur","SpreadEur","SlippageEur","CommissionsEur","ConversionEur","FinancingEur","NetEur"):
                    x[key] = number(x[key]) / 2
            c["CompletesRoundTrip"] = False
            c["NetEur"] += Decimal("0.01"); other["NetEur"] -= Decimal("0.01")
            bad[3][0]["Path"]["Closures"].append(other)
            bad[3][0]["Path"]["Reconciled"] = [dict(Original=deepcopy(x), SignedLateFundingEur=0, NetEur=x["NetEur"]) for x in (c,other)]
        try:
            validate_semantics(*bad)
        except (ValueError, KeyError):
            continue
        raise AssertionError("Additional coordinated witness accepted: " + mode)
    from pathlib import Path
    from tempfile import TemporaryDirectory
    with TemporaryDirectory() as d:
        p = Path(d)/"duplicate.json"
        for raw in ('{"NetEur": 1, "NetEur": 2}', '{"NetEur": NaN}'):
            p.write_text(raw)
            try: strict_read(p)
            except ValueError: continue
            raise AssertionError("Invalid JSON accepted")
    print("Continuous observer semantic fixtures passed: 1 positive, 25 negative")


if __name__ == "__main__":
    fixture()
