"""Offline semantic joins for continuous observer journals; no economic certification."""
from collections import Counter
from decimal import Decimal, localcontext


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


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


def validate_semantics(funnel, attempts, terminals, witnesses, generated, provenance, lineage):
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
    accepted = {}
    for w in witnesses:
        a, t = by_attempt[w["Identity"]], by_terminal[w["Identity"]]
        require(a["Issued"] and type(w["Matured"]) is bool and type(t["Matured"]) is bool
                and w["At"] == t["At"] >= a["At"] and w["Matured"] == t["Matured"]
                and w["Disposition"] == t["Disposition"], "OBSERVER_TERMINAL_KEY")
        if not w["Matured"]:
            continue
        o = w["Outcome"]
        require(o is not None and w["Disposition"] == "NEW_MATURE_ORIGIN"
                and not w["PriorHistoricalSources"] and not w["CommonOriginFills"]
                and origin(o, True) == origin(a) and o["Id"].startswith(a["Identity"] + "-P")
                and a["At"] <= o["OpenedAt"] < o["ClosedAt"] <= o["AvailableAt"] <= w["At"]
                and o["MonetaryComplete"] is True and o["CurrentPolicy"] is False
                and o["Id"] not in accepted, "OBSERVER_MATURE_WITNESS_KEY")
        path = w["Path"]
        require(len(path["Requests"]) == len(path["Fills"]) == 1 and bool(path["Closures"]),
                "OBSERVER_MATURE_PATH_COUNT")
        req, fill = path["Requests"][0], path["Fills"][0]
        require(req["Kind"] == "REQUEST_OPEN" and fill["Kind"] == "OPEN_FILL"
                and req["At"] == a["At"] and fill["At"] == o["OpenedAt"]
                and all(x["PositionId"] == o["Id"] and x["Symbol"] == o["Symbol"]
                        and x["Side"] == o["Side"] for x in (req, fill))
                and number(req["Units"]) == number(fill["Units"]) == number(o["Units"]),
                "OBSERVER_MATURE_REQUEST_FILL_KEY")
        closed = path["Closures"]
        with localcontext() as ctx:
            ctx.prec = 100
            require(all(x["PositionId"] == o["Id"] and x["Symbol"] == o["Symbol"]
                        and x["OpenedAt"] == o["OpenedAt"] and o["OpenedAt"] < x["ClosedAt"] <= o["ClosedAt"]
                        and type(x["CompletesRoundTrip"]) is bool for x in closed)
                    and max(x["ClosedAt"] for x in closed) == o["ClosedAt"]
                    and sum(x["CompletesRoundTrip"] for x in closed) == 1
                    and sum(number(x["Units"]) for x in closed) == number(o["Units"]),
                    "OBSERVER_MATURE_CLOSURE_KEY")
            # Funding can settle late and is not included in the raw closure path.
            # Bind the cost components that are actually carried by both journals.
            require(all(sum(number(x[k]) for x in closed) == number(o[k])
                        for k in ("GrossEur", "SpreadEur", "SlippageEur", "CommissionsEur", "ConversionEur")),
                    "OBSERVER_MATURE_CLOSURE_COST")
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
    for row in lineage:
        weights = row["SourceWeights"]
        ids = row["Sources"]
        require(row["Stage"] in ("SUPPORT_SELECTED", "REQUEST", "FILL") and bool(weights)
                and ids == [x["Id"] for x in weights] and len(set(ids)) == len(ids),
                "OBSERVER_LINEAGE_SOURCE_KEY")
        k = origin(row)
        with localcontext() as ctx:
            ctx.prec = 100
            require(sum(number(x["Weight"]) for x in weights) == number(row["Weight"])
                    and all(number(x["Weight"]) > 0 for x in weights)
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
             ClosedAt=12, AvailableAt=13, MonetaryComplete=True, CurrentPolicy=False, Units=1, NetEur=Decimal("0.1"))
    costs = dict(GrossEur=1, SpreadEur=Decimal("0.2"), SlippageEur=Decimal("0.1"),
                 CommissionsEur=Decimal("0.6"), ConversionEur=0)
    o.update(costs)
    ev = dict(PositionId=o["Id"], Symbol="X", Side=1, Units=1)
    path = dict(Requests=[dict(ev, Kind="REQUEST_OPEN", At=10)], Fills=[dict(ev, Kind="OPEN_FILL", At=11)],
                Closures=[dict(PositionId=o["Id"], Symbol="X", Units=1, OpenedAt=11, ClosedAt=12, CompletesRoundTrip=True, **costs)])
    t = dict(Identity=a["Identity"], At=13, Matured=True, Disposition="NEW_MATURE_ORIGIN")
    w = dict(t, Outcome=deepcopy(o), Path=path, PriorHistoricalSources=[], CommonOriginFills=[])
    p = {k:o[k] for k in ("Id", "Symbol", "Horizon", "Side", "OriginAt", "AvailableAt")}
    l = dict(Stage="REQUEST", Symbol="X", H=1, Side=1, Origin=14, At=15, Sources=[o["Id"]], Weight=Decimal("0.25"),
             SourceWeights=[dict(Id=o["Id"], Weight=Decimal("0.25"), OriginAt=9, AvailableAt=13)],
             LatestAvailableAt=13, OldestAvailableAt=13)
    args = [f, [a], [t], [w], [o], [p], [l]]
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
    print("Continuous observer semantic fixtures passed: 1 positive, 9 negative")


if __name__ == "__main__":
    fixture()
