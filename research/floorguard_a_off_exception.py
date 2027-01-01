"""FloorGuard varianta A: exceptie OFF comuna pentru garzile default-OFF byte-identical (DIRECTOR 2027-01-01 13:39).

audit: team/internal-audit-pr1323-a718b859-binding.md sha256:c3df66c71de2c530a7b9c7a00d571e25fffb2693920935f963d628fc00aa204a

Set aprobat pentru Wave 1B, neschimbat: doar CompactAlpha; native_summary.json doar daca frunzele diferite sunt exact
cele 90 declarate (cale, valoare baseline, valoare head); cycles.csv si equity_daily.csv doar daca sha256 baseline SI head
sunt exact cele declarate. Orice alta diferenta (camp, familie, fisier) este respinsa.
"""
import hashlib
import json

# FloorGuard varianta A (DIRECTOR 2027-01-01 13:39, varianta A pentru garda Wave 1B):
# audit: team/internal-audit-pr1323-a718b859-binding.md sha256:c3df66c71de2c530a7b9c7a00d571e25fffb2693920935f963d628fc00aa204a
# Exceptie EXPLICITA si ingusta pentru test_default_off_byte_identical_to_main: numai CompactAlpha (native_summary.json,
# numai cand fiecare frunza diferita (cale exacta, valoare baseline exacta, valoare head exacta) este in lista de mai jos
# si fiecare intrare din lista chiar difera. Orice alta diferenta (camp, familie, fisier) ramane esec.
# cycles.csv si equity_daily.csv sunt exceptate numai prin sha256 exact baseline si head (clarificare coordonator 13:45).
FLOORGUARD_A_COMPACTALPHA_SUMMARY_DIFFS = {
    ('activePositionManagement', 'evaluations'): (1538, 1489),
    ('activePositionManagement', 'holdDecisions'): (1516, 1467),
    ('admittedEntries',): (108, 102),
    ('cleanSlateFitness', 'allClosedNetProfitEur'): (-1.922339466952214, -2.9602693190404588),
    ('cleanSlateFitness', 'completeRoundTrips'): (108, 102),
    ('cleanSlateFitness', 'conservativeNetProfitEur'): (-1.922339466952214, -2.9602693190404588),
    ('cleanSlateFitness', 'effectiveMaxDrawdownFraction'): (0.1546855892099926, 0.16158828406878523),
    ('cleanSlateFitness', 'eligibleGrossProfitEur'): (1.3140271841884572, 0.09189277714518568),
    ('cleanSlateFitness', 'eligibleNetProfitEur'): (-1.922339466952214, -2.9602693190404588),
    ('cleanSlateFitness', 'eligibleProfitFactor'): (0.981762578393779, 0.96988049979678),
    ('cleanSlateFitness', 'eligibleWeekRoundTrips', '2024-11-11'): (18, 17),
    ('cleanSlateFitness', 'eligibleWeekRoundTrips', '2024-11-25'): (8, 7),
    ('cleanSlateFitness', 'fullExitOnlyNetEur'): (-16.69962271750621, -17.737552569594456),
    ('cleanSlateFitness', 'hard21EligibleTrades'): (108, 102),
    ('cleanSlateFitness', 'losingTrades'): (70, 67),
    ('cleanSlateFitness', 'maxBalanceDrawdownFraction'): (0.09481246939244901, 0.09654554495706122),
    ('cleanSlateFitness', 'maxSingleTradeProfitShare'): (0.1140685584334438, 0.1507057605158566),
    ('cleanSlateFitness', 'netProfitEur'): (-1.922339466952214, -2.9602693190404588),
    ('cleanSlateFitness', 'profitFactor'): (0.981762578393779, 0.96988049979678),
    ('cleanSlateFitness', 'totalTrades'): (108, 102),
    ('cleanSlateFitness', 'winningTrades'): (38, 35),
    ('closedCycles',): (108, 102),
    ('commissionEur',): (0.5443682247205639, 0.5085316380431681),
    ('decisions', 'ADMIT_BREAKER_MIN_VOLUME'): (95, 89),
    ('decisions', 'REJECT_BREAKER_MIN_VOLUME_XIXA_HURDLE'): (14, 10),
    ('decisions', 'REJECT_BREAKER_SCORE'): (552, 561),
    ('decisions', 'REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED'): (129, 101),
    ('decisions', 'REJECT_FACTOR_CAP'): (22, 25),
    ('decisions', 'REJECT_GRANULARITY_FRONTIER'): (1869, 1874),
    ('decisions', 'REJECT_NO_NET_EDGE'): (1977, 2014),
    ('decisions', 'REJECT_XIXA_NET_TO_WCL_RATIO'): (8, 10),
    ('decisions', 'SKIP_SWAP_UNPRICEABLE'): (372, 360),
    ('dynamicUniverse', 'atEndOfWindow', 'continuousFloorEur'): (252.8414585488174, 254.03177820149853),
    ('dynamicUniverse', 'atEndOfWindow', 'equityEur'): (298.0776605330478, 297.03973068095956),
    ('dynamicUniverse', 'atEndOfWindow', 'peakEquityEur'): (351.16869242891306, 352.8219141687479),
    ('finalBalanceEur',): (298.0776605330478, 297.03973068095956),
    ('floorGuardClosed',): (2, 0),
    ('floorGuardEvents',): (2, 0),
    ('fxReconversionDeltaEur',): (-8.54e-26, -9.03e-26),
    ('gapStopExits',): (52, 53),
    ('grossMidEur',): (1.3140271841884572, 0.09189277714518568),
    ('hard21EligibleClosedCycles',): (108, 102),
    ('horizonExits',): (47, 45),
    ('maxBalanceDrawdownFraction',): (0.09481246939244901, 0.09654554495706122),
    ('maxCloseEquityEur',): (351.16869242891306, 352.8219141687479),
    ('maxContinuousDrawdownAbsEur',): (54.320736100469084, 57.0118876923922),
    ('maxContinuousDrawdownEquityEur',): (296.84795632844396, 295.81002647635574),
    ('maxContinuousDrawdownFraction',): (0.1546855892099926, 0.16158828406878523),
    ('maxContinuousDrawdownPeakEur',): (351.16869242891306, 352.8219141687479),
    ('maxFavorableEquityEur',): (351.16869242891306, 352.8219141687479),
    ('monthEndEquityEur', '2024-11'): (298.4288063415831, 297.3908764894948),
    ('monthEndEquityEur', '2024-12'): (298.0776605330478, 297.03973068095956),
    ('multiFamilySignals', 'admittedNetPositiveSignals'): (5101, 5107),
    ('multiFamilySignals', 'countsByFamily', 'CAUSAL_COMPACT_ALPHA'): (5101, 5107),
    ('multiFamilySignals', 'countsByTimeframe', 'H12'): (1824, 1846),
    ('multiFamilySignals', 'countsByTimeframe', 'H24'): (1692, 1687),
    ('multiFamilySignals', 'countsByTimeframe', 'H48'): (1585, 1574),
    ('multiFamilySignals', 'executedEntriesByFamily', 'CAUSAL_COMPACT_ALPHA'): (108, 102),
    ('multiFamilySignals', 'executedEntriesByTimeframe', 'H12'): (40, 38),
    ('multiFamilySignals', 'executedEntriesByTimeframe', 'H24'): (37, 35),
    ('multiFamilySignals', 'executedEntriesByTimeframe', 'H48'): (31, 29),
    ('multiFamilySignals', 'totalRawSignals'): (5101, 5107),
    ('netEur',): (-1.922339466952214, -2.9602693190404588),
    ('shadowReplay', 'effectiveObservations'): (499.9752098064174, 499.9755058052893),
    ('shadowReplay', 'enqueuedEpisodes'): (5101, 5107),
    ('shadowReplay', 'maturedEpisodes'): (4951, 4957),
    ('shadowReplay', 'meanNetShadowBps'): (-38.95776272910968, -16.462276303154013),
    ('shadowReplay', 'positiveNetShadowRate'): (0.4734397091496667, 0.47468226750050435),
    ('shadowReplay', 'residualVarianceBps2'): (80229.1846106708, 79669.98667597059),
    ('signalsMature',): (5101, 5107),
    ('signalsPositiveScore',): (5101, 5107),
    ('slippageEur',): (0.7776688924579485, 0.7264737686330974),
    ('spreadCostEur',): (1.5639198174021136, 1.4619434245977272),
    ('stopExits',): (59, 57),
    ('stopFillBeyondStopEur',): (3.8545857370540944, 4.036537462408141),
    ('swapEur',): (-0.35040971656004527, -0.3552132649116519),
    ('totalAdmissionDecisions',): (5101, 5107),
    ('totalReconciledCycles',): (130, 124),
    ('trackAPrA1', 'ddConservativeEnvelopeMax'): (0.1546855892099926, 0.16158828406878523),
    ('trackAPrA1', 'ddExactSimultaneousMax'): (0.1546318815951773, 0.16153482811236428),
    ('trackAPrA1', 'ddPeakOnExactPathEur'): (351.16869242891306, 352.8219141687479),
    ('trackAPrA1', 'shadowCalibratorFeedSkipped'): (4951, 4957),
    ('trackAPrA1', 'shadowRlsAcceptedUpdates'): (4951, 4957),
    ('trackAPrA2ExecutiveAuthority', 'admittedSignals'): (6176, 6182),
    ('trackAPrA2ExecutiveAuthority', 'decisionDigestSha256'): ('8a107afb719c2ff04941c21ad54eac832fdce0bf382d228bfbc486f068260cf3', '6b3bdd88df43baccdb45b2190e1985f12fc18a2972e336bd8d9c52931a6d2747'),
    ('trackAPrA2ExecutiveAuthority', 'notExecutableUniverseRejects'): (11204, 11228),
    ('val8Governance', 'adapterSoftDemoteRejects'): (129, 101),
    ('val8Governance', 'calibratorTotalObserved'): (108, 102),
    ('val8Governance', 'ddThrottleActiveSteps'): (301, 557),
    ('val8Governance', 'minWclCapMultiplierObserved'): (0.9565301967842554, 0.9358193618619067),
}


def _leaf_diffs(base, head, path=()):
    """Exact leaf differences between two JSON values: list of (path, base_value, head_value)."""
    if isinstance(base, dict) and isinstance(head, dict):
        out = []
        for k in sorted(set(base) | set(head)):
            if k not in base or k not in head:
                out.append((path + (k,), base.get(k, "<MISSING>"), head.get(k, "<MISSING>")))
            else:
                out.extend(_leaf_diffs(base[k], head[k], path + (k,)))
        return out
    if isinstance(base, list) and isinstance(head, list):
        if len(base) != len(head):
            return [(path, "<LIST_LEN_%d>" % len(base), "<LIST_LEN_%d>" % len(head))]
        out = []
        for i, (x, y) in enumerate(zip(base, head)):
            out.extend(_leaf_diffs(x, y, path + (i,)))
        return out
    if base != head or type(base) is not type(head):
        return [(path, base, head)]
    return []


# sha256 exact pentru fisierele CompactAlpha cycles.csv si equity_daily.csv: (baseline efcc1a0c, head FloorGuard A).
FLOORGUARD_A_COMPACTALPHA_FILE_SHA256 = {
    "cycles.csv": ("c333d4aaaf0a3be9313c8006d1147eaea10e2d7c0f95604ebd1d1bc62d28f322",
                   "08bb7954301bd6771d5315e64c9a4c88bbf348fe2d4015a39b4b12a23738023f"),
    "equity_daily.csv": ("7fe7a8ca156c1e0e347841510f69af6a43c91183bb03052aeec918e6aeccd4ef",
                         "1e6a4db967fd39bdd745365b934f2a801e41e5e0caab7394cf3e17e11923c6be"),
}


def floorguard_a_exception_applies(mode, name, base_bytes, head_bytes):
    """True only for CompactAlpha: native_summary.json with exactly the declared leaf diffs, or cycles.csv /
    equity_daily.csv whose baseline AND head sha256 equal the declared values. Anything else is rejected."""
    if mode != "CompactAlpha":
        return False
    if name == "native_summary.json":
        return floorguard_a_summary_exception_applies(mode, name, base_bytes, head_bytes)
    exp = FLOORGUARD_A_COMPACTALPHA_FILE_SHA256.get(name)
    if exp is None:
        return False
    return (hashlib.sha256(base_bytes).hexdigest() == exp[0]
            and hashlib.sha256(head_bytes).hexdigest() == exp[1])


def floorguard_a_summary_exception_applies(mode, name, base_bytes, head_bytes):
    """True only for CompactAlpha / native_summary.json when the differing leaves are exactly the declared FloorGuard A set."""
    if mode != "CompactAlpha" or name != "native_summary.json":
        return False
    try:
        base = json.loads(base_bytes.decode("utf-8"))
        head = json.loads(head_bytes.decode("utf-8"))
    except (UnicodeDecodeError, ValueError):
        return False
    diffs = _leaf_diffs(base, head)
    if len(diffs) != len(FLOORGUARD_A_COMPACTALPHA_SUMMARY_DIFFS):
        return False
    for path, b, h in diffs:
        exp = FLOORGUARD_A_COMPACTALPHA_SUMMARY_DIFFS.get(path)
        if exp is None or type(b) is not type(exp[0]) or type(h) is not type(exp[1]) or b != exp[0] or h != exp[1]:
            return False
    return True
