using System.Globalization;
using System.Text;
using System.Text.Json;
using Mxm.Core;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// ED60 forensic causal telemetry (Ed. 60 E250-E252; DIRECTOR ask-ikywfh; OPT-IN, default OFF; scope DEV_WAVE2EVAL_ONLY;
/// replayCloudParityClaimed = false). Config key "expEd60ForensicTelemetry" (boolean; any other JSON type fails closed).
/// Strictly a PASSIVE observer: every hook receives primitives / reads immutable or already-final values, never mutates engine
/// state, never feeds anything back and swallows its own faults (counted). When the key is absent or false every method is an
/// exact identity (no state, no file, no telemetry key): native_summary.json, decisionDigestSha256, cycles.csv and
/// equity_daily.csv stay byte-identical. With the key ON the decision path is unchanged (A x B neutrality test).
/// It answers, ID-correlated, the 8 OWNER phenomena:
///  (1) temporal attribution (exit month x segment x family x asset class x symbol, BRUT / costs / swap / NET separately);
///  (2) the activity funnel BEFORE the final decision: tradable signals, raw candidates, and at the allocator input the adaptive
///      memory channels (edge calibrator shrink, XIX-A trust multiplier, stop-tail EWMA) with an exact arithmetic counterfactual
///      cause for every REJECT_NO_NET_EDGE (same per-unit quantities the allocator compares; no new threshold);
///  (3) weekly funnel + exact admission / fill / close reconciliation (admit decisions = opened + fill skips) by ID;
///  (4) family x class x segment breakdown (from the closed legs; family authority = ClosedCycle.FamilyId);
///  (5) private per-opportunity allocator ledger keyed exactly like EXP-Q1 (decisionMs|symbol|horizon|direction) for the C1 OFF/ON
///      pair decomposition done in the custody reading;
///  (6) per-position geometry: D0, H1-close MFE (same definition as expAb.givebackExecutedPositions), Track A break-even state,
///      partial legs vs remainder, final exit reason;
///  (7) financeability flags of rejected allocator candidates (two-tier caps already passed => min-lot financeable);
///  (8) family integrity: a closed leg without a family fails the run closed (EXP_ED60_FAMILY_UNKNOWN_FAIL_CLOSED).
/// Per-ID rows are PRIVATE (exp_ed60_allocator.csv, exp_ed60_positions.csv in the native out dir; the custody evaluator moves them
/// into the sealed ledgers exactly like cycles.csv). Economic verdict: UNDEMONSTRATED.
/// </summary>
internal sealed class ExpEd60Forensic
{
    internal const string ConfigKey = "expEd60ForensicTelemetry";
    internal const string Schema = "mxm.ed60.forensic-causal.v1";
    internal const string Scope = "DEV_WAVE2EVAL_ONLY";
    internal const string PrivateAllocatorFile = "exp_ed60_allocator.csv";
    internal const string PrivatePositionsFile = "exp_ed60_positions.csv";
    internal const long First62DaysMs = 62L * 86_400_000L;
    internal const string CauseTrust = "XIXA_TRUST_MULTIPLIER";
    internal const string CauseCalibrator = "EDGE_CALIBRATOR_SHRINK";
    internal const string CauseStopTail = "STOP_TAIL_COST_MEMORY";
    internal const string CauseStructural = "RAW_PREDICTION_NOT_ABOVE_COST";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal bool Enabled { get; }

    private sealed class AllocRow
    {
        public long DecisionMs; public string Symbol = "", Family = "", AssetClass = "", Reason = "", Cause = "";
        public int Horizon, Direction;
        public double RawBps, CalBps, EffObs, WarmupW, Trust, BlendedBps, CalibratedBps, StopTailBps;
        public decimal GrossPu, CostPu, StopTailPu, UnitEurPerBp, EdgePu, Volume, MinUnits, PreCapUnits, FrontierVolume, Equity;
        public bool BreakerTripped;
    }

    private sealed class OpenRow
    {
        public string Id = "", OppKey = "", Symbol = "", Family = "", AssetClass = "";
        public long DecisionMs, EntryMs; public int Direction, Horizon;
        public decimal Units, MinUnits, EntryExec, StopDistance;
    }

    private readonly List<AllocRow> _alloc = new();
    private readonly Dictionary<string, OpenRow> _open = new(StringComparer.Ordinal);
    private readonly List<string> _openOrder = new();
    private readonly SortedDictionary<long, long[]> _week = new(); // week start -> [tradablePassed, rawCandidates, steps, opened]
    private readonly SortedDictionary<long, SortedDictionary<string, long>> _weekDecisions = new();
    private readonly SortedDictionary<string, SortedDictionary<string, long>> _monthDecisions = new(StringComparer.Ordinal);
    private Dictionary<string, int> _prevDecisions = new(StringComparer.Ordinal);
    private long _hookFaults; private string? _firstFault;

    private ExpEd60Forensic(bool enabled) { Enabled = enabled; }

    internal static ExpEd60Forensic Parse(JsonElement cfg)
    {
        if (cfg.ValueKind != JsonValueKind.Object || !cfg.TryGetProperty(ConfigKey, out var v)) return new ExpEd60Forensic(false);
        if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new Wave2Failure("INPUT_EXP_ED60_FORENSIC_FLAG_INVALID");
        return new ExpEd60Forensic(v.GetBoolean());
    }

    internal static string OppKey(long decisionMs, string symbol, int horizon, int direction) => ExpQ1PassiveRecorder.OppKey(decisionMs, symbol, horizon, direction);
    private static long WeekStart(long ms) => CleanSlateFitnessEvaluator.GetIsoWeekStartUtcMs(ms);
    private static string WeekKey(long ws) => DateTimeOffset.FromUnixTimeMilliseconds(ws).UtcDateTime.ToString("yyyy-MM-dd", Inv);
    private static string Month(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM", Inv);
    private long[] Week(long ms) { var w = WeekStart(ms); if (!_week.TryGetValue(w, out var r)) _week[w] = r = new long[4]; return r; }
    private void Fault(Exception ex) { _hookFaults++; _firstFault ??= ex.GetType().Name; }

    /// <summary>Tradable signals passed to the pipeline at this H1 close (after the canonical partition). Observer only.</summary>
    internal void ObserveTradable(long closeTime, int count)
    {
        if (!Enabled) return;
        try { Week(closeTime)[0] += count; } catch (Exception ex) { Fault(ex); }
    }

    /// <summary>Unified raw candidates at this H1 close (input of the ranker / Shadow enqueue). Observer only.</summary>
    internal void ObserveRawCandidates(long closeTime, int count)
    {
        if (!Enabled) return;
        try { Week(closeTime)[1] += count; } catch (Exception ex) { Fault(ex); }
    }

    /// <summary>
    /// Allocator input decomposition (called after the allocator decision, before the post-allocator guards). Exact arithmetic
    /// counterfactual for REJECT_NO_NET_EDGE (edge = grossPerUnit - costPerUnit, the allocator's own comparison):
    /// TRUST (blended calibrator gross without the XIX-A trust multiplier clears the cost) &gt; CALIBRATOR (raw uncalibrated
    /// gross clears the cost) &gt; STOP_TAIL (raw gross clears the cost without the stop-tail EWMA) &gt; STRUCTURAL. No threshold.
    /// </summary>
    internal void ObserveAllocator(long closeTime, string symbol, int horizon, int direction, string family, string assetClass,
        double rawGrossBps, double calGrossBps, double effObs, double warmupW, double trust, double calibratedGrossBps, double stopTailBps,
        decimal mid, decimal cv, decimal grossPerUnit, decimal costPerUnit, decimal stopTailPerUnit, string reason, decimal volume,
        bool breakerTripped, decimal minUnits, decimal preCapUnits, decimal frontierVolume, decimal equity)
    {
        if (!Enabled) return;
        try
        {
            var unit = mid * cv / 10_000m;
            var blended = warmupW * calGrossBps + (1d - warmupW) * rawGrossBps;
            var r = new AllocRow
            {
                DecisionMs = closeTime, Symbol = symbol, Horizon = horizon, Direction = direction, Family = family ?? "", AssetClass = assetClass ?? "",
                RawBps = rawGrossBps, CalBps = calGrossBps, EffObs = effObs, WarmupW = warmupW, Trust = trust, BlendedBps = blended,
                CalibratedBps = calibratedGrossBps, StopTailBps = stopTailBps, GrossPu = grossPerUnit, CostPu = costPerUnit, StopTailPu = stopTailPerUnit,
                UnitEurPerBp = unit, EdgePu = grossPerUnit - costPerUnit, Reason = reason ?? "", Volume = volume, BreakerTripped = breakerTripped,
                MinUnits = minUnits, PreCapUnits = preCapUnits, FrontierVolume = frontierVolume, Equity = equity,
            };
            r.Cause = r.Reason == "REJECT_NO_NET_EDGE" ? NoNetEdgeCause(blended, rawGrossBps, unit, costPerUnit, stopTailPerUnit) : "";
            _alloc.Add(r);
        }
        catch (Exception ex) { Fault(ex); }
    }

    internal static string NoNetEdgeCause(double blendedBps, double rawBps, decimal unitEurPerBp, decimal costPerUnit, decimal stopTailPerUnit)
    {
        static decimal D(double x) => double.IsFinite(x) ? (decimal)x : 0m;
        if (D(blendedBps) * unitEurPerBp - costPerUnit > 0m) return CauseTrust;
        if (D(rawBps) * unitEurPerBp - costPerUnit > 0m) return CauseCalibrator;
        if (D(rawBps) * unitEurPerBp - (costPerUnit - stopTailPerUnit) > 0m) return CauseStopTail;
        return CauseStructural;
    }

    /// <summary>Position opened (after positions.Add); decisionMs is the H1 close of the admitting decision. Observer only.</summary>
    internal void ObserveOpen(long decisionMs, Position p, string assetClass, decimal minUnits)
    {
        if (!Enabled) return;
        try
        {
            var o = new OpenRow
            {
                Id = p.Id, OppKey = OppKey(decisionMs, p.Symbol, p.Horizon, p.Direction), Symbol = p.Symbol, Family = p.FamilyId, AssetClass = assetClass ?? "",
                DecisionMs = decisionMs, EntryMs = p.EntryMs, Direction = p.Direction, Horizon = p.Horizon, Units = p.Units, MinUnits = minUnits,
                EntryExec = p.EntryExec, StopDistance = p.StopDistance,
            };
            if (!_open.ContainsKey(o.Id)) _openOrder.Add(o.Id);
            _open[o.Id] = o;
            Week(p.EntryMs)[3]++;
        }
        catch (Exception ex) { Fault(ex); }
    }

    /// <summary>End of one H1 decision step: the delta of the existing decisions counters is attributed to this week / month.</summary>
    internal void ObserveStep(long closeTime, IReadOnlyDictionary<string, int> decisions)
    {
        if (!Enabled) return;
        try
        {
            Week(closeTime)[2]++;
            FlushDecisions(WeekStart(closeTime), Month(closeTime), decisions);
        }
        catch (Exception ex) { Fault(ex); }
    }

    private void FlushDecisions(long weekStart, string month, IReadOnlyDictionary<string, int> decisions)
    {
        foreach (var kv in decisions)
        {
            var d = kv.Value - _prevDecisions.GetValueOrDefault(kv.Key);
            if (d == 0) continue;
            if (!_weekDecisions.TryGetValue(weekStart, out var w)) _weekDecisions[weekStart] = w = new SortedDictionary<string, long>(StringComparer.Ordinal);
            if (!_monthDecisions.TryGetValue(month, out var m)) _monthDecisions[month] = m = new SortedDictionary<string, long>(StringComparer.Ordinal);
            w[kv.Key] = w.GetValueOrDefault(kv.Key) + d;
            m[kv.Key] = m.GetValueOrDefault(kv.Key) + d;
        }
        _prevDecisions = new Dictionary<string, int>(decisions, StringComparer.Ordinal);
    }

    /// <summary>Family authority for a closed leg (fail-closed): ClosedCycle.FamilyId, else the opening record; never "UNKNOWN".</summary>
    internal static string FamilyOf(ClosedCycle c, IReadOnlyDictionary<string, string>? openFamily)
    {
        var fam = !string.IsNullOrEmpty(c.FamilyId) ? c.FamilyId : (openFamily is not null && openFamily.TryGetValue(c.Id, out var f) ? f : "");
        if (string.IsNullOrEmpty(fam) || fam == "UNKNOWN") throw new Wave2Failure("EXP_ED60_FAMILY_UNKNOWN_FAIL_CLOSED");
        if (openFamily is not null && openFamily.TryGetValue(c.Id, out var o) && !string.IsNullOrEmpty(o) && o != fam)
            throw new Wave2Failure("EXP_ED60_FAMILY_MISMATCH_FAIL_CLOSED");
        return fam;
    }

    private static bool IsPartial(string reason) => reason.Contains("PARTIAL", StringComparison.Ordinal);

    internal Dictionary<string, object?> Telemetry(long tradeFromMs, long windowEndMs, IReadOnlyList<ClosedCycle> closed,
        IReadOnlyDictionary<string, int> decisions, ExpAbFlags ab, string outDir)
    {
        if (!Enabled) throw new Wave2Failure("EXP_ED60_TELEMETRY_WHEN_OFF");
        ExpAbFlags.AssertNoExitAfterWindowEnd(windowEndMs, closed);
        // flush the counters incremented after the last H1 step (sub-hour / end of window) into the window-end week
        FlushDecisions(WeekStart(Math.Max(tradeFromMs, windowEndMs - 1)), Month(windowEndMs - 1), decisions);
        var openFam = _open.ToDictionary(kv => kv.Key, kv => kv.Value.Family, StringComparer.Ordinal);
        var classById = _open.ToDictionary(kv => kv.Key, kv => kv.Value.AssetClass, StringComparer.Ordinal);
        var seg62 = tradeFromMs + First62DaysMs;

        // (1)+(4) temporal / family x class x segment attribution on closed legs (BRUT, costs, swap, NET separately)
        var temporal = new SortedDictionary<string, (Dictionary<string, object?> K, decimal[] V)>(StringComparer.Ordinal);
        long unknownFamilyLegs = 0;
        foreach (var c in closed)
        {
            var fam = FamilyOf(c, openFam);
            var cls = classById.GetValueOrDefault(c.Id, "");
            if (string.IsNullOrEmpty(cls)) cls = "NOT_OBSERVED_AT_OPEN";
            var seg = c.ExitMs < seg62 ? "FIRST_62D" : "AFTER_62D";
            var sem = Month(c.ExitMs).CompareTo("2025-01") < 0 ? "2024-11..12" : "2025-01..";
            var leg = IsPartial(c.ExitReason ?? "") ? "PARTIAL_REDUCTION" : "FULL_EXIT";
            var k = string.Join("|", Month(c.ExitMs), seg, sem, fam, cls, c.Symbol, leg);
            if (!temporal.TryGetValue(k, out var a))
                temporal[k] = a = (new Dictionary<string, object?> { ["exitMonth"] = Month(c.ExitMs), ["segment62d"] = seg, ["semester"] = sem, ["family"] = fam,
                    ["assetClass"] = cls, ["symbol"] = c.Symbol, ["legType"] = leg }, new decimal[7]);
            var v = a.V; v[0]++; v[1] += c.GrossMidEur; v[2] += c.SpreadCostEur; v[3] += c.CommissionEur; v[4] += c.SlippageEur; v[5] += c.SwapEur; v[6] += c.NetEur;
        }
        var temporalRows = temporal.Values.Select(a => new Dictionary<string, object?>(a.K)
        {
            ["legs"] = (long)a.V[0], ["grossMidEur_BRUT"] = a.V[1], ["spreadCostEur"] = a.V[2], ["commissionEur"] = a.V[3], ["slippageEur"] = a.V[4],
            ["costsSpreadCommissionSlippageEur"] = a.V[2] + a.V[3] + a.V[4], ["swapEur_signed"] = a.V[5], ["netEur_NET"] = a.V[6],
        }).ToList();

        // (6) per-position geometry (MFE definition identical to expAb.givebackExecutedPositions)
        var posRows = new List<Dictionary<string, object?>>();
        var geo = new SortedDictionary<string, (Dictionary<string, object?> K, decimal[] V)>(StringComparer.Ordinal);
        long n20 = 0, n20Gave = 0, n20GaveNotArmed = 0, n20GaveNotArmedBelowHalfD0 = 0, n20GaveArmed = 0, n20GaveTrackAUnobserved = 0, n20GaveMinLotNoPartial = 0;
        var privPos = new StringBuilder("position_id,opp_key,symbol,family,asset_class,direction,horizon,decision_ms,entry_ms,final_exit_ms,units_entry,min_units," +
            "d0_bps,mfe_bps_h1close,realized_exec_bps,mfe_over_d0,break_even_armed,track_a_partial,track_a_observed,partial_legs,partial_net_eur,remainder_net_eur," +
            "gross_mid_eur,spread_eur,commission_eur,slippage_eur,swap_eur,net_eur,final_exit_reason\n");
        foreach (var g in closed.GroupBy(c => c.Id, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var legs = g.OrderBy(c => c.ExitMs).ToList();
            var first = legs[0]; var last = legs[^1];
            var units = legs.Sum(x => x.Units);
            if (first.EntryExec <= 0m || units <= 0m) continue;
            var realized = (double)(legs.Sum(x => x.Direction * (x.ExitExec - x.EntryExec) / x.EntryExec * x.Units) / units * 10_000m);
            var known = ab.Ed60TrackAState(g.Key, out var armed, out var trackAPartial, out var mfeH1);
            var mfe = Math.Max(Math.Max(0d, mfeH1), realized > 0d ? realized : 0d);
            _open.TryGetValue(g.Key, out var o);
            var d0Bps = o is not null && o.EntryExec > 0m ? (double)(o.StopDistance / o.EntryExec * 10_000m) : double.NaN;
            var ratio = double.IsFinite(d0Bps) && d0Bps > 0d ? mfe / d0Bps : double.NaN;
            var bucket = !double.IsFinite(ratio) ? "D0_UNKNOWN" : ratio < 0.25d ? "MFE_LT_0.25D0" : ratio < 0.5d ? "MFE_0.25_0.5D0" : ratio < 1d ? "MFE_0.5_1D0" : "MFE_GE_1D0";
            var partialLegs = legs.Where(x => IsPartial(x.ExitReason ?? "")).ToList();
            var pNet = partialLegs.Sum(x => x.NetEur);
            var net = legs.Sum(x => x.NetEur);
            var mfe20 = mfe >= 20d;
            var gave = mfe20 && realized <= 0d;
            if (mfe20) n20++;
            if (gave)
            {
                n20Gave++;
                if (!known) n20GaveTrackAUnobserved++;
                else if (armed) n20GaveArmed++;
                else { n20GaveNotArmed++; if (double.IsFinite(ratio) && ratio < 0.5d) n20GaveNotArmedBelowHalfD0++; }
                if (o is not null && o.Units < 2m * o.MinUnits) n20GaveMinLotNoPartial++;
            }
            var k = string.Join("|", mfe20 ? "MFE_GE_20BPS" : "MFE_LT_20BPS", gave ? "REALIZED_LE_0" : "REALIZED_GT_0", known ? (armed ? "ARMED" : "NOT_ARMED") : "TRACK_A_UNOBSERVED",
                bucket, partialLegs.Count > 0 ? "HAD_PARTIAL" : "NO_PARTIAL", last.ExitReason ?? "");
            if (!geo.TryGetValue(k, out var a))
                geo[k] = a = (new Dictionary<string, object?> { ["mfeClass"] = mfe20 ? "MFE_GE_20BPS" : "MFE_LT_20BPS", ["realizedClass"] = gave ? "REALIZED_LE_0" : (mfe20 ? "REALIZED_GT_0" : (realized <= 0d ? "REALIZED_LE_0" : "REALIZED_GT_0")),
                    ["trackABreakEven"] = known ? (armed ? "ARMED" : "NOT_ARMED") : "TRACK_A_UNOBSERVED", ["mfeOverD0Bucket"] = bucket,
                    ["partial"] = partialLegs.Count > 0 ? "HAD_PARTIAL" : "NO_PARTIAL", ["finalExitReason"] = last.ExitReason ?? "" }, new decimal[5]);
            a.V[0]++; a.V[1] += net; a.V[2] += pNet; a.V[3] += net - pNet; a.V[4] += (decimal)(double.IsFinite(d0Bps) ? d0Bps : 0d);
            privPos.Append(string.Join(",", g.Key, o?.OppKey ?? "", first.Symbol, FamilyOf(first, openFam), o?.AssetClass ?? "", first.Direction.ToString(Inv), first.Horizon.ToString(Inv),
                (o?.DecisionMs ?? 0L).ToString(Inv), first.EntryMs.ToString(Inv), last.ExitMs.ToString(Inv), F(o?.Units ?? 0m), F(o?.MinUnits ?? 0m),
                Fd(d0Bps), Fd(mfe), Fd(realized), Fd(ratio), known && armed ? "1" : "0", known && trackAPartial ? "1" : "0", known ? "1" : "0",
                partialLegs.Count.ToString(Inv), F(pNet), F(net - pNet), F(legs.Sum(x => x.GrossMidEur)), F(legs.Sum(x => x.SpreadCostEur)),
                F(legs.Sum(x => x.CommissionEur)), F(legs.Sum(x => x.SlippageEur)), F(legs.Sum(x => x.SwapEur)), F(net), last.ExitReason ?? "")).Append('\n');
        }
        var geoRows = geo.Values.Select(a => new Dictionary<string, object?>(a.K)
        {
            ["positions"] = (long)a.V[0], ["netEur_NET"] = a.V[1], ["partialLegsNetEur"] = a.V[2], ["remainderNetEur"] = a.V[3],
            ["meanD0Bps"] = a.V[0] > 0 ? a.V[4] / a.V[0] : 0m,
        }).ToList();

        // (2)+(7) allocator input decomposition aggregates (by month x reason x cause)
        var alloc = new SortedDictionary<string, (Dictionary<string, object?> K, double[] V)>(StringComparer.Ordinal);
        var privAlloc = new StringBuilder("decision_ms,opp_key,symbol,family,asset_class,horizon,direction,allocator_reason,no_net_edge_cause,raw_gross_bps,calibrator_gross_bps," +
            "calibrator_eff_obs,warmup_weight,trust_multiplier,blended_gross_bps,calibrated_gross_bps,stop_tail_bps,gross_per_unit_eur,cost_per_unit_eur,stop_tail_per_unit_eur," +
            "eur_per_bp_per_unit,edge_per_unit_eur,volume_units,min_units,precap_units,frontier_volume,breaker_tripped,equity_eur\n");
        foreach (var r in _alloc)
        {
            var k = string.Join("|", Month(r.DecisionMs), r.Reason, r.Cause, r.Family, r.AssetClass);
            if (!alloc.TryGetValue(k, out var a))
                alloc[k] = a = (new Dictionary<string, object?> { ["month"] = Month(r.DecisionMs), ["allocatorReason"] = r.Reason, ["noNetEdgeCause"] = r.Cause,
                    ["family"] = r.Family, ["assetClass"] = r.AssetClass }, new double[9]);
            var v = a.V; v[0]++; v[1] += r.RawBps; v[2] += r.BlendedBps; v[3] += r.CalibratedBps; v[4] += r.Trust; v[5] += r.WarmupW;
            var costBps = r.UnitEurPerBp > 0m ? (double)(r.CostPu / r.UnitEurPerBp) : 0d; v[6] += costBps;
            v[7] += r.Trust < 1d ? 1d : 0d; v[8] += r.BreakerTripped ? 1d : 0d;
            privAlloc.Append(string.Join(",", r.DecisionMs.ToString(Inv), OppKey(r.DecisionMs, r.Symbol, r.Horizon, r.Direction), r.Symbol, r.Family, r.AssetClass,
                r.Horizon.ToString(Inv), r.Direction.ToString(Inv), r.Reason, r.Cause, Fd(r.RawBps), Fd(r.CalBps), Fd(r.EffObs), Fd(r.WarmupW), Fd(r.Trust),
                Fd(r.BlendedBps), Fd(r.CalibratedBps), Fd(r.StopTailBps), F(r.GrossPu), F(r.CostPu), F(r.StopTailPu), F(r.UnitEurPerBp), F(r.EdgePu),
                F(r.Volume), F(r.MinUnits), F(r.PreCapUnits), F(r.FrontierVolume), r.BreakerTripped ? "1" : "0", F(r.Equity))).Append('\n');
        }
        var allocRows = alloc.Values.Select(a => new Dictionary<string, object?>(a.K)
        {
            ["evaluations"] = (long)a.V[0], ["meanRawGrossBps"] = a.V[1] / a.V[0], ["meanBlendedGrossBps"] = a.V[2] / a.V[0],
            ["meanCalibratedGrossBps"] = a.V[3] / a.V[0], ["meanTrustMultiplier"] = a.V[4] / a.V[0], ["meanWarmupWeight"] = a.V[5] / a.V[0],
            ["meanExpectedCostBps"] = a.V[6] / a.V[0], ["trustBelowOne"] = (long)a.V[7], ["breakerTripped"] = (long)a.V[8],
        }).ToList();

        // (3) weekly funnel + exact admission / fill / close reconciliation
        var fullClosedIds = closed.Where(c => !IsPartial(c.ExitReason ?? "")).GroupBy(c => c.Id, StringComparer.Ordinal).ToList();
        var closedIds = new HashSet<string>(closed.Select(c => c.Id), StringComparer.Ordinal);
        var weekly = new SortedDictionary<long, long[]>(); // [fullExits, hard21EligibleExits, partialLegs, entriesByEntryWeek]
        long[] W(long ms) { var w = WeekStart(ms); if (!weekly.TryGetValue(w, out var r)) weekly[w] = r = new long[4]; return r; }
        foreach (var c in closed)
        {
            if (IsPartial(c.ExitReason ?? "")) { W(c.ExitMs)[2]++; continue; }
            W(c.ExitMs)[0]++;
            if (CleanSlateFitnessEvaluator.IsHard21EligibleExitReason(c.ExitReason)) W(c.ExitMs)[1]++;
        }
        foreach (var g in closed.GroupBy(c => c.Id, StringComparer.Ordinal)) W(g.Min(x => x.EntryMs))[3]++;
        var allWeeks = new SortedSet<long>(_week.Keys.Concat(weekly.Keys).Concat(_weekDecisions.Keys));
        var weekRows = allWeeks.Select(w =>
        {
            var a = _week.GetValueOrDefault(w) ?? new long[4];
            var b = weekly.GetValueOrDefault(w) ?? new long[4];
            var d = _weekDecisions.GetValueOrDefault(w) ?? new SortedDictionary<string, long>(StringComparer.Ordinal);
            return new Dictionary<string, object?>
            {
                ["weekStartUtc"] = WeekKey(w), ["h1Steps"] = a[2], ["tradableSignalsPassed"] = a[0], ["rawCandidates"] = a[1], ["positionsOpened"] = a[3],
                ["decisionsByReason"] = d.ToDictionary(x => x.Key, x => (object?)x.Value), ["fullExitsByExitWeek"] = b[0], ["hard21EligibleExitsByExitWeek"] = b[1],
                ["partialLegsByExitWeek"] = b[2], ["closedPositionsByEntryWeek"] = b[3],
            };
        }).ToList();
        long admits = decisions.Where(kv => kv.Key.StartsWith("ADMIT", StringComparison.Ordinal)).Sum(kv => (long)kv.Value);
        long fillSkips = decisions.GetValueOrDefault("SKIP_CROSSED_FILL_QUOTE") + decisions.GetValueOrDefault("SKIP_NO_NEXT_EXECUTABLE_QUOTE") + decisions.GetValueOrDefault("SKIP_UNEXECUTED_ACTIVE_CLOSE");
        var opened = _open.Count;
        var closedNotOpened = closedIds.Count(id => !_open.ContainsKey(id));
        var openNotClosed = _open.Keys.Count(id => !closedIds.Contains(id));
        var recon = new Dictionary<string, object?>
        {
            ["admitDecisions"] = admits, ["fillSkips_SKIP_CROSSED_FILL_QUOTE"] = (long)decisions.GetValueOrDefault("SKIP_CROSSED_FILL_QUOTE"),
            ["fillSkips_SKIP_NO_NEXT_EXECUTABLE_QUOTE"] = (long)decisions.GetValueOrDefault("SKIP_NO_NEXT_EXECUTABLE_QUOTE"),
            ["fillSkips_SKIP_UNEXECUTED_ACTIVE_CLOSE"] = (long)decisions.GetValueOrDefault("SKIP_UNEXECUTED_ACTIVE_CLOSE"),
            ["positionsOpened"] = (long)opened, ["admitEqualsOpenedPlusFillSkips"] = admits == opened + fillSkips,
            ["closedPositionIds"] = (long)closedIds.Count, ["fullExitPositionIds"] = (long)fullClosedIds.Count,
            ["closedIdsNotOpened"] = (long)closedNotOpened, ["openedIdsNotClosedAtEnd"] = (long)openNotClosed,
            ["idChainClosed"] = closedNotOpened == 0,
        };
        if (closedNotOpened != 0) throw new Wave2Failure("EXP_ED60_CLOSED_ID_WITHOUT_OPEN_FAIL_CLOSED");

        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, PrivateAllocatorFile), privAlloc.ToString());
        File.WriteAllText(Path.Combine(outDir, PrivatePositionsFile), privPos.ToString());

        return new Dictionary<string, object?>
        {
            ["schema"] = Schema, ["scope"] = Scope, ["decisionNeutral"] = true, ["replayCloudParityClaimed"] = false, ["economicVerdict"] = "UNDEMONSTRATED",
            ["preregistration"] = "team/quant-ed60-forensic-causal-pr.md (Ed. 60 E250-E252; DIRECTOR ask-ikywfh)",
            ["windowEndUtcMs"] = windowEndMs, ["tradeFromUtcMs"] = tradeFromMs, ["first62DaysEndUtcMs"] = seg62,
            ["privateFiles"] = new List<object?> { PrivateAllocatorFile, PrivatePositionsFile },
            ["hookFaults"] = _hookFaults, ["firstHookFault"] = _firstFault,
            ["familyIntegrity"] = new Dictionary<string, object?>
            {
                ["closedLegs"] = (long)closed.Count, ["unknownFamilyLegs"] = unknownFamilyLegs, ["familyAuthority"] = "ClosedCycle.FamilyId (set from Position.FamilyId at every close / partial); fail-closed on empty or mismatch",
            },
            ["temporalAttribution"] = new Dictionary<string, object?>
            {
                ["definition"] = "closed legs by exit month x segment62d (tradeFrom + 62 days) x semester x family x asset class x symbol x leg type; BRUT, spread, commission, slippage, swap (signed), NET separately",
                ["rows"] = temporalRows,
            },
            ["allocatorInputDecomposition"] = new Dictionary<string, object?>
            {
                ["definition"] = "one evaluation per candidate that reached allocator.Evaluate (two-tier caps already passed => financeable at min lot); edge = grossPerUnit - costPerUnit (allocator comparison); REJECT_NO_NET_EDGE cause = first channel whose removal makes the same comparison positive: XIXA_TRUST_MULTIPLIER > EDGE_CALIBRATOR_SHRINK > STOP_TAIL_COST_MEMORY > RAW_PREDICTION_NOT_ABOVE_COST",
                ["evaluations"] = (long)_alloc.Count,
                ["rows"] = allocRows,
            },
            ["weeklyFunnel"] = new Dictionary<string, object?>
            {
                ["definition"] = "ISO week (Monday 00:00 UTC, Core GetIsoWeekStartUtcMs): tradable signals -> raw candidates -> decisions by reason (delta of the native counters per H1 step) -> positions opened; exits by exit week",
                ["rows"] = weekRows,
            },
            ["admissionReconciliation"] = recon,
            ["monthlyDecisions"] = _monthDecisions.ToDictionary(kv => kv.Key, kv => (object?)kv.Value.ToDictionary(x => x.Key, x => (object?)x.Value)),
            ["positionGeometry"] = new Dictionary<string, object?>
            {
                ["definition"] = "MFE = best executable H1 close since entry vs entry exec (same as expAb.givebackExecutedPositions); D0 = initial stop distance / entry exec; Track A break-even arms at 1.0*D0",
                ["reachedMfe20Bps"] = n20, ["reachedMfe20BpsExitedAtOrBelow0"] = n20Gave,
                ["gaveBackNotArmed"] = n20GaveNotArmed, ["gaveBackNotArmedMfeBelowHalfD0"] = n20GaveNotArmedBelowHalfD0, ["gaveBackArmed"] = n20GaveArmed,
                ["gaveBackTrackAUnobserved"] = n20GaveTrackAUnobserved, ["gaveBackVolumeBelow2MinLot"] = n20GaveMinLotNoPartial,
                ["rows"] = geoRows,
            },
        };
    }

    private static string F(decimal v) => v.ToString("0.##########", Inv);
    private static string Fd(double v) => double.IsFinite(v) ? v.ToString("R", Inv) : "";

    internal static void SelfTest(Action<bool, string> check)
    {
        static ExpEd60Forensic P(string json) { using var d = JsonDocument.Parse(json); return Parse(d.RootElement.Clone()); }
        static bool Fails(Action a, string code) { try { a(); return false; } catch (Wave2Failure f) { return f.Message == code; } }
        check(!P("{}").Enabled && !P("{\"expEd60ForensicTelemetry\": false}").Enabled && P("{\"expEd60ForensicTelemetry\": true}").Enabled &&
              Fails(() => P("{\"expEd60ForensicTelemetry\": 1}"), "INPUT_EXP_ED60_FORENSIC_FLAG_INVALID") &&
              Fails(() => P("{\"expEd60ForensicTelemetry\": \"true\"}"), "INPUT_EXP_ED60_FORENSIC_FLAG_INVALID"),
            "ED60_W2E_FLAG_PARSE_FAIL_CLOSED");
        // NO_NET_EDGE cause ladder (unit 1 EUR / bp / unit; cost 10, stop tail 4)
        check(NoNetEdgeCause(11d, 12d, 1m, 10m, 4m) == CauseTrust && NoNetEdgeCause(9d, 12d, 1m, 10m, 4m) == CauseCalibrator &&
              NoNetEdgeCause(5d, 8d, 1m, 10m, 4m) == CauseStopTail && NoNetEdgeCause(5d, 6d, 1m, 10m, 4m) == CauseStructural &&
              NoNetEdgeCause(10d, 10d, 1m, 10m, 0m) == CauseStructural,
            "ED60_W2E_NO_NET_EDGE_CAUSE_LADDER");
        // family authority: FLOOR_GUARD leg closed before any Track A observation keeps its entry family; UNKNOWN / empty fail closed
        var fg = new ClosedCycle { Id = "C30", Symbol = "GBPUSD", ExitReason = "FLOOR_GUARD", FamilyId = "PISTAB_B2_VOLREGIME" };
        check(FamilyOf(fg, null) == "PISTAB_B2_VOLREGIME" &&
              FamilyOf(new ClosedCycle { Id = "X" }, new Dictionary<string, string> { ["X"] = "PISTAB_B1_LEADLAG" }) == "PISTAB_B1_LEADLAG" &&
              Fails(() => FamilyOf(new ClosedCycle { Id = "Y", ExitReason = "FLOOR_GUARD" }, null), "EXP_ED60_FAMILY_UNKNOWN_FAIL_CLOSED") &&
              Fails(() => FamilyOf(new ClosedCycle { Id = "Y", FamilyId = "UNKNOWN" }, null), "EXP_ED60_FAMILY_UNKNOWN_FAIL_CLOSED") &&
              Fails(() => FamilyOf(new ClosedCycle { Id = "Z", FamilyId = "A" }, new Dictionary<string, string> { ["Z"] = "B" }), "EXP_ED60_FAMILY_MISMATCH_FAIL_CLOSED"),
            "ED60_W2E_FAMILY_AUTHORITY_FAIL_CLOSED");
        // OFF identity: every hook is a no-op
        var off = P("{}");
        off.ObserveTradable(0L, 5); off.ObserveRawCandidates(0L, 5); off.ObserveStep(0L, new Dictionary<string, int> { ["ADMIT"] = 1 });
        off.ObserveOpen(0L, new Position { Id = "C1", Symbol = "S" }, "fx", 1m);
        off.ObserveAllocator(0L, "S", 24, 1, "F", "fx", 1d, 1d, 1d, 1d, 1d, 1d, 0d, 1m, 1m, 1m, 2m, 0m, "REJECT_NO_NET_EDGE", 0m, false, 1m, 1m, 0m, 300m);
        check(off._alloc.Count == 0 && off._open.Count == 0 && off._week.Count == 0 && off._weekDecisions.Count == 0 &&
              Fails(() => off.Telemetry(0L, 1L, Array.Empty<ClosedCycle>(), new Dictionary<string, int>(), ExpAbFlags.Parse(JsonDocument.Parse("{}").RootElement.Clone()), Path.GetTempPath()), "EXP_ED60_TELEMETRY_WHEN_OFF"),
            "ED60_W2E_OFF_IDENTITY");
        // ON: decision deltas per step, admission identity, ID chain and family authority on a FLOOR_GUARD leg without Track A state
        var on = P("{\"expEd60ForensicTelemetry\": true}");
        const long t0 = 1_731_000_000_000L;
        var dec = new Dictionary<string, int>(StringComparer.Ordinal) { ["ADMIT"] = 2, ["SKIP_CROSSED_FILL_QUOTE"] = 1 };
        on.ObserveStep(t0, dec);
        on.ObserveOpen(t0, new Position { Id = "C1", Symbol = "GBPUSD", Horizon = 24, Direction = 1, Units = 1000m, EntryExec = 1.25m, StopDistance = 0.005m, EntryMs = t0 + 300_000L, FamilyId = "PISTAB_B2_VOLREGIME" }, "fx", 1000m);
        dec["REJECT_NO_NET_EDGE"] = 3;
        var legs = new List<ClosedCycle> { new() { Id = "C1", Symbol = "GBPUSD", Horizon = 24, Direction = 1, Units = 1000m, EntryExec = 1.25m, ExitExec = 1.249m, EntryMs = t0 + 300_000L, ExitMs = t0 + 600_000L, ExitReason = "FLOOR_GUARD", NetEur = -0.6m, FamilyId = "PISTAB_B2_VOLREGIME" } };
        var tmp = Path.Combine(Path.GetTempPath(), "ed60-selftest-" + Guid.NewGuid().ToString("N"));
        var tel = on.Telemetry(t0 - 86_400_000L, t0 + 86_400_000L, legs, dec, ExpAbFlags.Parse(JsonDocument.Parse("{}").RootElement.Clone()), tmp);
        var rc = (Dictionary<string, object?>)tel["admissionReconciliation"]!;
        var tr = (List<Dictionary<string, object?>>)((Dictionary<string, object?>)tel["temporalAttribution"]!)["rows"]!;
        check((bool)rc["admitEqualsOpenedPlusFillSkips"]! && (long)rc["positionsOpened"]! == 1 && (bool)rc["idChainClosed"]! &&
              tr.Count == 1 && (string)tr[0]["family"]! == "PISTAB_B2_VOLREGIME" && (string)tr[0]["assetClass"]! == "fx" &&
              File.Exists(Path.Combine(tmp, PrivateAllocatorFile)) && File.Exists(Path.Combine(tmp, PrivatePositionsFile)),
            "ED60_W2E_RECONCILIATION_AND_FLOOR_GUARD_FAMILY");
        try { Directory.Delete(tmp, true); } catch (IOException) { }
        var orphan = P("{\"expEd60ForensicTelemetry\": true}");
        check(Fails(() => orphan.Telemetry(t0 - 86_400_000L, t0 + 86_400_000L, legs, dec, ExpAbFlags.Parse(JsonDocument.Parse("{}").RootElement.Clone()), Path.Combine(Path.GetTempPath(), "ed60-orphan-" + Guid.NewGuid().ToString("N"))), "EXP_ED60_CLOSED_ID_WITHOUT_OPEN_FAIL_CLOSED"),
            "ED60_W2E_CLOSED_ID_WITHOUT_OPEN_FAIL_CLOSED");
    }
}

internal sealed partial class ExpAbFlags
{
    /// <summary>ED60 read-only accessor of the Track A state of a position (observer only; never mutates).</summary>
    internal bool Ed60TrackAState(string id, out bool armed, out bool partialTaken, out double mfeH1Bps)
    {
        armed = false; partialTaken = false; mfeH1Bps = 0d;
        if (_mfe.TryGetValue(id, out var mf) && mf.Entry > 0m) mfeH1Bps = Math.Max(0d, (double)(mf.Dir * (mf.Best - mf.Entry) / mf.Entry * 10_000m));
        if (!_aState.TryGetValue(id, out var s)) return false;
        armed = s.BreakEvenArmed; partialTaken = s.PartialTaken;
        return true;
    }

    /// <summary>
    /// ED60 FLOOR_GUARD UNKNOWN family fix: the family of a closed leg comes from ClosedCycle.FamilyId (set from Position.FamilyId at
    /// every close / partial). The former lazy bookkeeping (_familyById filled only inside ApplyPistaA, which the evaluator skips
    /// while FloorGuardPending or before the first H1 close after entry) left legs closed before the first Track A observation as
    /// "UNKNOWN" (V1 GBPUSD FLOOR_GUARD 2024-11, -0.599764 EUR; V3B ETHUSD STOP 2024-11). Fail-closed on empty / UNKNOWN / mismatch.
    /// </summary>
    internal static string ResolveClosedFamily(ClosedCycle c, IReadOnlyDictionary<string, string> familyById) => ExpEd60Forensic.FamilyOf(c, familyById);

    /// <summary>ED60 discriminating selftest of the FLOOR_GUARD UNKNOWN family fix (kills the mutant that restores the "UNKNOWN" fallback).</summary>
    private static void SelfTestEd60Family(Action<bool, string> check, ExpAbProtectionState canonical, long end)
    {
        static ExpAbFlags P(string json) { using var d = JsonDocument.Parse(json); return Parse(d.RootElement.Clone()); }
        static bool Fails(Action a, string code) { try { a(); return false; } catch (Wave2Failure f) { return f.Message == code; } }
        var tel = P("{\"expAbPistaAAsymmetricExit\": true, \"expAbC1V1V2PassiveTelemetry\": true}");
        // V1 GBPUSD 2024-11 shape: FLOOR_GUARD leg of a position that ApplyPistaA never observed (no _familyById entry)
        var legs = new List<ClosedCycle> { new() { Id = "C30", Symbol = "GBPUSD", Horizon = 24, Direction = 1, ExitMs = end - 86_400_000L, ExitReason = "FLOOR_GUARD",
            GrossMidEur = -0.3991809745651276m, NetEur = -0.599763988086123m, FamilyId = "PISTAB_B2_VOLREGIME" } };
        var t = tel.Telemetry(end, legs, canonical);
        var fh = (List<Dictionary<string, object?>>)((Dictionary<string, object?>)t["symbolMonthExitReasonFamilyHorizon"]!)["rows"]!;
        check(fh.Count == 1 && (string)fh[0]["family"]! == "PISTAB_B2_VOLREGIME" && (string)fh[0]["exitReason"]! == "FLOOR_GUARD" && !fh.Any(r => (string)r["family"]! == "UNKNOWN"),
            "ED60_W2E_FLOOR_GUARD_LEG_KEEPS_ENTRY_FAMILY");
        var orphan = new List<ClosedCycle> { new() { Id = "C31", Symbol = "GBPUSD", Horizon = 24, ExitMs = end - 86_400_000L, ExitReason = "FLOOR_GUARD", NetEur = -1m } };
        check(Fails(() => tel.Telemetry(end, orphan, canonical), "EXP_ED60_FAMILY_UNKNOWN_FAIL_CLOSED"), "ED60_W2E_UNKNOWN_FAMILY_FAILS_RUN_CLOSED");
    }
}
