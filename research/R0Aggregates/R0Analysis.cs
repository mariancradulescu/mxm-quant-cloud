using Mxm.Core;
using Mxm.Core.CleanSlate;
using static Mxm.Research.R0.R0Stats;

namespace Mxm.Research.R0;

internal sealed class SymAnalysis
{
    public JsonObject Block = new();
    public List<JsonObject> Records = new();
    public List<WinRet>[] Wins = new List<WinRet>[6];
    public bool PassDefault, PassExpC1;
}

internal sealed partial class R0Engine
{
    private static JsonObject PeriodMap(Func<int, JsonNode?> f) { var o = new JsonObject(); for (var p = 0; p < 5; p++) o[PeriodKeys[p]] = f(p); return o; }
    private static JsonObject KeyMap(string[] keys, Func<int, JsonNode?> f) { var o = new JsonObject(); for (var i = 0; i < keys.Length; i++) o[keys[i]] = f(i); return o; }
    private static double Frac(List<double> v, double thr) => v.Count == 0 ? double.NaN : v.Count(x => Math.Abs(x) > thr) / (double)v.Count;
    private static readonly string[] AbsBpsKeys = { "5", "10", "20", "35", "50", "100" };
    private static readonly double[] AbsBps = { 5, 10, 20, 35, 50, 100 };
    public static readonly decimal[] PGrid = { 300m, 325.18m, 350m, 400m };
    private static readonly string[] PGridKeys = { "300", "325.18", "350", "400" };

    /// <summary>
    /// QUANT M-1: gap basis. n &gt;= 30: WCL basis = max(p99, class floor). 0 &lt; n &lt; 30: p99 SUPPRESSED_LOW_N and the basis
    /// (and gapMaxWithFloor) = max(observed max, class floor), so the published WCL is never below an observed gap; the raw max
    /// itself stays unpublished. n = 0: class floor.
    /// </summary>
    public static (double P99, double MaxObs, double MaxWithFloor, double WclBasis, string P99Status) GapBasis(List<double> pct, double floorPct)
    {
        if (pct.Count == 0) return (double.NaN, double.NaN, floorPct, floorPct, "NO_GAPS");
        var a = pct.ToArray(); Array.Sort(a);
        var mx = a[^1]; var mwf = Math.Max(mx, floorPct);
        if (pct.Count < MinCellN) return (double.NaN, mx, mwf, mwf, "SUPPRESSED_LOW_N");
        var p99 = Quantile(a, 0.99);
        return (p99, mx, mwf, Math.Max(p99, floorPct), "OK");
    }

    /// <summary>Core adverse slippage per side = max(tick, spread, MinAdverseSlippageFractionOfPrice * mid) (ContractTermsAuthority.cs:187-188); QUANT m-7 cost variant.</summary>
    public static decimal CoreAdverseSlipPerSide(decimal tk, decimal spref, decimal mref) => Math.Max(tk, Math.Max(spref, ContinuousRiskConfig.Canonical.MinAdverseSlippageFractionOfPrice * mref));

    /// <summary>
    /// QUANT M-2 / prereg amendment A2 (principal authority): with an empty book at E = P, MinimumLotFeasibility.Check
    /// (src/Mxm.Core/CleanSlate/MinimumLotFeasibility.cs:50-53, uFactor) admits iff WCL_min &lt;= FactorCapFraction * (E - AdmissionFloorFraction * P),
    /// i.e. DD = 1 - E/P &lt; DD_blocaj = (1 - AdmissionFloorFraction) - WCL_min / (FactorCapFraction * P) = 0.28 - 2.5 * WCL_min / P.
    /// Only Core constants are used (no Core function returns this value).
    /// </summary>
    public static decimal DdBlocajCore(decimal wclMin, decimal p) =>
        (1m - NativeContinuousRiskAllocator.AdmissionFloorFraction) - wclMin / (NativeContinuousRiskAllocator.FactorCapFraction * p);

    /// <summary>WCL_min over the factor-cap room at a fresh start (E = P): &gt;= 1 means blocked before the first trade.</summary>
    public static decimal WclToDdRoomRatio(decimal wclMin, decimal p) =>
        wclMin / (NativeContinuousRiskAllocator.FactorCapFraction * (p - NativeContinuousRiskAllocator.AdmissionFloorEur(p)));

    public SymAnalysis Analyze(SymState s, TermsRow? t, FxRefs fx, Dictionary<string, decimal?[]> refMids, ISet<string> exotic,
        List<JsonObject> gapsToFill)
    {
        var A = new SymAnalysis();
        var refs = refMids[s.Name];
        var factor = t?.Factor ?? "PENDING_BROKER_COLLECTION";
        var floor = AssetClassGapFloorReadOnly.FloorFor(factor, s.Name);
        var floorPct = (double)floor * 100.0;

        // ---------------- spread (time-weighted primary, event-weighted secondary)
        var byPeriod = Enumerable.Range(0, 5).Select(_ => (new List<double>(), new List<double>())).ToArray();
        var byHour = Enumerable.Range(0, 24).Select(_ => (new List<double>(), new List<double>())).ToArray();
        var bySess = new (List<double>, List<double>)[5, 5];
        for (var i = 0; i < 5; i++) for (var j = 0; j < 5; j++) bySess[i, j] = (new List<double>(), new List<double>());
        var passing = new List<double>(); long passN = 0;
        var fromMin = From / 60_000L;
        for (var i = 0; i < s.SMin.Count; i++)
        {
            var t0 = (fromMin + s.SMin[i]) * 60_000L; double b = s.SBps[i], x = s.SPx[i];
            var p = Pq(t0); var h = HourOf(t0); var se = SessionOf(h);
            byPeriod[0].Item1.Add(b); byPeriod[0].Item2.Add(x); byPeriod[p].Item1.Add(b); byPeriod[p].Item2.Add(x);
            byHour[h].Item1.Add(b); byHour[h].Item2.Add(x);
            bySess[se, 0].Item1.Add(b); bySess[se, 0].Item2.Add(x); bySess[se, p].Item1.Add(b); bySess[se, p].Item2.Add(x);
            if (s.SPass[i]) { passN++; passing.Add(b); }
        }
        double Q(List<double> v, double q) { if (v.Count == 0) return double.NaN; var a = v.ToArray(); Array.Sort(a); return Quantile(a, q); }
        var spP50Bps = Q(byPeriod[0].Item1, 0.5); var spP90Bps = Q(byPeriod[0].Item1, 0.9);
        var spP50Px = new decimal?[5];
        for (var p = 0; p < 5; p++) { var v = Q(byPeriod[p].Item2, 0.5); spP50Px[p] = double.IsFinite(v) ? (decimal)v : null; }
        var tw = new JsonObject
        {
            ["all"] = PeriodMap(p => SpreadQ(byPeriod[p].Item1, byPeriod[p].Item2)),
            ["byHourUtc"] = KeyMap(Enumerable.Range(0, 24).Select(h => h.ToString("D2", CultureInfo.InvariantCulture)).ToArray(), h => SpreadQ(byHour[h].Item1, byHour[h].Item2)),
            ["bySession"] = KeyMap(Sessions, se => PeriodMap(p => SpreadQ(bySess[se, p].Item1, bySess[se, p].Item2))),
            ["ewmaFilter"] = new JsonObject { ["passFrac"] = Num(s.SMin.Count == 0 ? double.NaN : passN / (double)s.SMin.Count), ["passingBps"] = SpreadQ(passing, null), ["maxSpreadToEwmaMultiple"] = 2.0 },
            ["crossedSamples"] = s.CrossedSamples,
        };
        JsonNode? ev = null;
        if (s.Source == "TICKS")
        {
            var sessH = Enumerable.Range(0, 5).Select(_ => new LogHist()).ToArray(); var all = new LogHist();
            for (var h = 0; h < 24; h++) { sessH[SessionOf(h)].AddFrom(s.EvHour[h]); all.AddFrom(s.EvHour[h]); }
            ev = new JsonObject
            {
                ["all"] = all.Block(),
                ["byHourUtc"] = KeyMap(Enumerable.Range(0, 24).Select(h => h.ToString("D2", CultureInfo.InvariantCulture)).ToArray(), h => s.EvHour[h].Block()),
                ["bySession"] = KeyMap(Sessions, se => sessH[se].Block()),
                ["crossedTicks"] = s.CrossedTicks,
                ["histogramResolutionPct"] = 0.5,
            };
        }

        // ---------------- returns, sigma, closures, weekly
        var sil = Silences(s, GapMinSilenceMs);
        var retJ = new JsonObject(); var sigJ = new JsonObject(); var weeklyJ = new JsonObject(); var ctJ = new JsonObject();
        var sigmaAnnual = new double[6];
        var commRtBpsMin = double.NaN;
        var econ = (JsonObject?)null;

        // economics prerequisites (annual)
        string termsStatus = t is null ? "PENDING_BROKER_COLLECTION" : "CAPTURED", fxStatus = "NOT_EVALUATED", tierStatus = "LEVERAGE_TIERS_NOT_COLLECTED";
        decimal? rate0 = t is null ? null : fx.Rate(t.Contract.QuoteAsset, 0);
        if (t is not null) fxStatus = rate0 is null ? "FX_ROUTE_MISSING" : "OK";
        CommQ? commMin = null;
        if (t is not null && rate0 is decimal r0 && refs[0] is decimal m0 && spP50Px[0] is decimal sp0)
        {
            commMin = Commission(t, fx, 0, m0 - sp0 / 2m, m0 + sp0 / 2m, t.Contract.MinimumUnits, out var cst);
            if (commMin is null) termsStatus = "COMMISSION_" + cst;
            else commRtBpsMin = (double)((commMin.Buy + commMin.Sell) / (t.Contract.MinimumUnits * m0 * r0) * 10_000m);
        }
        var slipRt = (double)(2m * SlipBpsPerSide);
        var crt50 = spP50Bps + (double.IsFinite(commRtBpsMin) ? commRtBpsMin : double.NaN) + slipRt;
        var crt90 = spP90Bps + (double.IsFinite(commRtBpsMin) ? commRtBpsMin : double.NaN) + slipRt;
        // QUANT m-7: Core adverse slippage variant per side = max(tick, spread p50, MinAdverseSlippageFractionOfPrice * mid) (ContractTermsAuthority.cs:187-188)
        var slipRtCore = double.NaN;
        if (refs[0] is decimal mref && mref > 0m && spP50Px[0] is decimal spref)
        {
            var tk = t?.PriceDigits is int pdx && pdx is >= 0 and <= 10 ? Pow10Neg(pdx) : 0m;
            var sl = CoreAdverseSlipPerSide(tk, spref, mref);
            slipRtCore = (double)(2m * sl / mref * 10_000m);
        }
        var crt50Core = spP50Bps + (double.IsFinite(commRtBpsMin) ? commRtBpsMin : double.NaN) + slipRtCore;
        var crt90Core = spP90Bps + (double.IsFinite(commRtBpsMin) ? commRtBpsMin : double.NaN) + slipRtCore;
        var validWeeks = new HashSet<string>[6];

        for (var h = 0; h < 6; h++)
        {
            var (valid, weekly, endpoint, closure) = Returns(s, h, sil);
            A.Wins[h] = valid;
            var mid = Enumerable.Range(0, 5).Select(_ => new List<double>()).ToArray();
            var l = Enumerable.Range(0, 5).Select(_ => new List<double>()).ToArray();
            var sh = Enumerable.Range(0, 5).Select(_ => new List<double>()).ToArray();
            foreach (var w in valid)
            {
                var p = Pq(w.EndMs - 1);
                foreach (var pp in new[] { 0, p }) { mid[pp].Add(w.Rmid * 1e4); l[pp].Add(w.Rl * 1e4); sh[pp].Add(w.Rs * 1e4); }
            }
            retJ[HKeys[h]] = new JsonObject
            {
                ["unit"] = "bps_log",
                ["mid"] = PeriodMap(p => new JsonObject { ["signed"] = Stat(mid[p]), ["abs"] = Stat(mid[p].Select(Math.Abs).ToList()) }),
                ["execLong"] = PeriodMap(p => Stat(l[p])),
                ["execShort"] = PeriodMap(p => Stat(sh[p])),
                ["nValid"] = valid.Count, ["nNonAdjacentIncluded"] = endpoint, ["nClosureExcluded"] = closure,
            };
            var sg = new double[5];
            for (var p = 0; p < 5; p++) sg[p] = mid[p].Count >= MinCellN ? Moments(mid[p].ToArray()).Sd / 1e4 : double.NaN;
            sigmaAnnual[h] = sg[0];
            sigJ[HKeys[h]] = PeriodMap(p => Num(sg[p]));
            ctJ[HKeys[h]] = PeriodMap(p => new JsonObject
            {
                ["n"] = mid[p].Count,
                ["crt50"] = KeyMap(KCostKeys, k => mid[p].Count >= MinCellN && double.IsFinite(crt50) ? Num(Frac(mid[p], KCost[k] * crt50)) : null),
                ["crt90"] = KeyMap(KCostKeys, k => mid[p].Count >= MinCellN && double.IsFinite(crt90) ? Num(Frac(mid[p], KCost[k] * crt90)) : null),
            });
            var wj = new JsonObject();
            foreach (var kv in weekly.OrderBy(k => k.Key, StringComparer.Ordinal))
                wj[kv.Key] = new JsonObject { ["valid"] = kv.Value[0], ["nonAdjacentIncluded"] = kv.Value[1], ["closureExcluded"] = kv.Value[2],
                    ["gapFlag"] = (kv.Value[3] & 2) != 0 ? "NON_WEEKEND_CLOSURE" : (kv.Value[3] & 1) != 0 ? "WEEKEND_ONLY" : "NONE" };
            weeklyJ[HKeys[h]] = wj;
            validWeeks[h] = weekly.Where(kv => kv.Value[0] > 0).Select(kv => kv.Key).ToHashSet(StringComparer.Ordinal);
        }

        // ---------------- gaps (M5 silences > 1h)
        var gapEv = new List<(double Pct, bool Weekend, long End)>();
        var m5 = s.Bars[0]; var idxByOpen = new Dictionary<long, int>(m5.Count);
        for (var i = 0; i < m5.Count; i++) idxByOpen[m5[i].OpenUtcMs] = i;
        foreach (var g in sil)
        {
            var a = m5[idxByOpen[g.PrevOpen]]; var b = m5[idxByOpen[g.NextOpen]];
            var pct = Math.Abs((double)(b.MidOpen / a.MidClose) - 1.0) * 100.0;
            gapEv.Add((pct, TouchesSaturday(g.Start, g.End), g.End));
        }
        var allPct = gapEv.Select(x => x.Pct).ToList();
        var gb = GapBasis(allPct, floorPct);
        double gapP99 = gb.P99, gapMaxObs = gb.MaxObs, gapMaxWithFloor = gb.MaxWithFloor, wclGapPct = gb.WclBasis;
        JsonObject GapCell(List<double> v) => new()
        {
            ["n"] = v.Count,
            ["q"] = v.Count >= MinCellN ? Arr(Q9.Select(q => Num(Q(v, q)))) : null,
            ["max"] = v.Count >= MinCellN ? Num(v.Max()) : (v.Count == 0 ? null : JsonValue.Create("SUPPRESSED_LOW_N")),
            ["countGt"] = KeyMap(GapThrKeys, k => v.Count(x => x > GapThr[k])),
        };
        var types = new[] { "ALL", "OVERNIGHT", "WEEKEND" };
        var perWeek = new SortedDictionary<string, List<double>>(StringComparer.Ordinal);
        foreach (var g in gapEv) { var wk = IsoWeek(g.End - 1); if (!perWeek.TryGetValue(wk, out var lst)) perWeek[wk] = lst = new(); lst.Add(g.Pct); }
        var nWeeks = Math.Max(1, (int)Math.Round((To - From) / (7.0 * D1)));
        var ratios = allPct.Select(x => x / floorPct).ToList();
        var gapsJ = new JsonObject
        {
            ["gapFloorPct"] = Num(floorPct),
            ["gapFloorSource"] = AssetClassGapFloorReadOnly.SourceFile + ":" + AssetClassGapFloorReadOnly.SourceLinesDefaults,
            ["gapP99Pct"] = Num(gapP99),
            ["gapMaxObserved"] = allPct.Count >= MinCellN ? Num(gapMaxObs) : (allPct.Count == 0 ? null : JsonValue.Create("SUPPRESSED_LOW_N")),
            ["gapP99Status"] = gb.P99Status,
            ["gapMaxWithFloor"] = Num(gapMaxWithFloor),
            ["wclGapBasisPct"] = Num(wclGapPct),
            ["wclGapBasisRule"] = gb.P99Status == "OK" ? "MAX_P99_CLASS_FLOOR" : gb.P99Status == "SUPPRESSED_LOW_N" ? "MAX_OBSERVED_CLASS_FLOOR_LOW_N" : "CLASS_FLOOR_NO_GAPS",
            ["byType"] = KeyMap(types, ti => PeriodMap(p => GapCell(gapEv.Where(g => (ti == 0 || (ti == 2) == g.Weekend) && (p == 0 || Pq(g.End - 1) == p)).Select(g => g.Pct).ToList()))),
            ["perIsoWeek"] = new JsonObject(perWeek.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)new JsonObject { ["n"] = kv.Value.Count, ["countGt"] = KeyMap(GapThrKeys, k => kv.Value.Count(x => x > GapThr[k])) }))),
            ["weeklyCountGt"] = KeyMap(GapThrKeys, k => Num(allPct.Count(x => x > GapThr[k]) / (double)nWeeks)),
            ["ratioToClassFloor"] = new JsonObject
            {
                ["countGt"] = KeyMap(new[] { "0.5", "1", "2" }, k => ratios.Count(x => x > new[] { 0.5, 1.0, 2.0 }[k])),
                ["q"] = ratios.Count >= MinCellN ? Arr(Q9.Select(q => Num(Q(ratios, q)))) : null,
            },
        };

        // ---------------- economics (Core)
        var byHJ = new JsonObject(); var passByH = new JsonObject();
        JsonArray volumesForRecord(int h) => byHJ[HKeys[h]] is JsonObject o && o["volumes"] is JsonArray a ? (JsonArray)a.DeepClone() : new JsonArray();
        if (t is not null && rate0 is decimal rate && refs[0] is decimal mid0 && spP50Px[0] is decimal spx && commMin is not null)
        {
            var c = t.Contract;
            var pip = c.PipPosition is int pp && pp is >= 0 and <= 10 ? Pow10Neg(pp) : (decimal?)null;
            var point = t.PriceDigits is int pd && pd is >= 0 and <= 10 ? Pow10Neg(pd) : (decimal?)null;
            var units = LotMult.Select(m => Snap(c, c.MinimumUnits * m)).Distinct().Where(u => u is not null).Select(u => u!.Value).ToList();
            decimal MarginLin(decimal u) => t.MarginPerUnitEur * u;
            var tiered0 = TieredMargin(t, fx, c.MinimumUnits, mid0, rate, out tierStatus);
            var grid = new JsonArray();
            var commByU = new Dictionary<decimal, CommQ?>();
            foreach (var u in units)
            {
                var cq = Commission(t, fx, 0, mid0 - spx / 2m, mid0 + spx / 2m, u, out _); commByU[u] = cq;
                grid.Add(new JsonObject
                {
                    ["label"] = "minLot_x" + (u / c.MinimumUnits).ToString("0.####", CultureInfo.InvariantCulture),
                    ["units"] = Num(u), ["notionalEur"] = Num(u * mid0 * rate), ["marginLinearEur"] = Num(MarginLin(u)),
                    ["marginTieredEur"] = Num(TieredMargin(t, fx, u, mid0, rate, out _)),
                    ["commRtEur"] = cq is null ? null : Num(cq.Buy + cq.Sell), ["pipValueEur"] = pip is null ? null : Num(pip.Value * rate * u),
                });
            }
            var atPct = new JsonObject();
            foreach (var pct in MarginPcts)
            {
                var budget = pct / 100m * Cap;
                var target = t.MarginPerUnitEur > 0m ? budget / t.MarginPerUnitEur : 0m;
                var u = Snap(c, target);
                var st = u is null ? "BELOW_MIN_LOT" : (target > c.MaximumUnits ? "CAPPED_AT_MAX" : "OK");
                atPct[pct.ToString(CultureInfo.InvariantCulture)] = new JsonObject { ["units"] = Num(u), ["status"] = st };
            }
            var commRows = PeriodMap(p =>
            {
                if (refs[p] is not decimal mp || spP50Px[p] is not decimal sp || fx.Rate(c.QuoteAsset, p) is not decimal rp) return null;
                var cq = Commission(t, fx, p, mp - sp / 2m, mp + sp / 2m, c.MinimumUnits, out _);
                if (cq is null) return null;
                var notional = c.MinimumUnits * mp * rp;
                return new JsonObject
                {
                    ["units"] = Num(c.MinimumUnits), ["buyEur"] = Num(cq.Buy), ["sellEur"] = Num(cq.Sell), ["rtEur"] = Num(cq.Buy + cq.Sell),
                    ["rtBps"] = Num((cq.Buy + cq.Sell) / notional * 10_000m), ["perUnitEur"] = Num(cq.PerUnit), ["floorEur"] = Num(cq.Floor),
                    ["floorBinding"] = cq.PerUnit * c.MinimumUnits < cq.Floor,
                };
            });
            JsonObject swap;
            if (t.AccountSwapFree == true) swap = new JsonObject { ["status"] = "SWAP_FREE_ACCT", ["longEur"] = 0, ["shortEur"] = 0, ["longBps"] = 0, ["shortBps"] = 0 };
            else if (c.SwapCalculationType is not int ctype || c.LongSwap is not decimal ls || c.ShortSwap is not decimal ss)
                swap = new JsonObject { ["status"] = "SWAP_TERMS_UNDECLARED", ["longEur"] = null, ["shortEur"] = null, ["longBps"] = null, ["shortBps"] = null };
            else
            {
                var lu = NativeBrokerContractCosts.SwapAmountPerUnitQuote(ctype, ls, mid0, pip, point);
                var su = NativeBrokerContractCosts.SwapAmountPerUnitQuote(ctype, ss, mid0, pip, point);
                var notional = c.MinimumUnits * mid0 * rate;
                swap = new JsonObject
                {
                    ["status"] = lu is null || su is null ? "SWAP_CALC_UNSUPPORTED" : "OK",
                    ["longEur"] = lu is null ? null : Num(lu.Value * c.MinimumUnits * rate), ["shortEur"] = su is null ? null : Num(su.Value * c.MinimumUnits * rate),
                    ["longBps"] = lu is null ? null : Num(lu.Value * c.MinimumUnits * rate / notional * 10_000m),
                    ["shortBps"] = su is null ? null : Num(su.Value * c.MinimumUnits * rate / notional * 10_000m),
                };
            }
            swap["tripleWeekday"] = c.TripleSwapWeekday; swap["chargeWeekends"] = c.ChargeSwapAtWeekends;
            swap["calculationType"] = c.SwapCalculationType; swap["longRaw"] = c.LongSwap is decimal lsr ? Num(lsr) : null; swap["shortRaw"] = c.ShortSwap is decimal ssr ? Num(ssr) : null;
            swap["swapTimeUtcMinute"] = c.SwapTimeUtcMinute; swap["swapPeriodHours"] = c.SwapPeriodHours; swap["projection"] = "D13_CURRENT_TERMS_PROJECTED";
            var gapW = (decimal)(wclGapPct / 100.0); var gapMaxW = (decimal)(gapMaxWithFloor / 100.0);
            for (var h = 0; h < 6; h++)
            {
                var sigma = sigmaAnnual[h];
                var vols = new JsonArray(); JsonObject pass = new() { ["default"] = false, ["expC1"] = false };
                JsonObject dd = new() { ["0.72"] = null, ["0.701"] = null, ["ddBlocajCore"] = null, ["ddBlocajCoreByP"] = null, ["wclToDdRoomRatio"] = null, ["wclMinEur"] = null };
                var mlf = "NOT_EVALUATED";
                foreach (var u in units)
                {
                    var cq = commByU[u];
                    var w = new JsonObject();
                    for (var k = 0; k < StopMult.Length; k++)
                        w[StopKeys[k]] = double.IsFinite(sigma) && cq is not null ? Num(Wcl(t, s.Name, mid0, rate, u, StopMult[k] * sigma, gapW, spx, cq)) : null;
                    vols.Add(new JsonObject
                    {
                        ["label"] = "minLot_x" + (u / c.MinimumUnits).ToString("0.####", CultureInfo.InvariantCulture), ["units"] = Num(u),
                        ["marginEur"] = Num(MarginLin(u)), ["wclEur"] = w,
                        ["wclEurGapMaxWithFloor"] = double.IsFinite(sigma) && cq is not null ? Num(Wcl(t, s.Name, mid0, rate, u, sigma, gapMaxW, spx, cq)) : null,
                    });
                    if (u == c.MinimumUnits && double.IsFinite(sigma) && cq is not null && Wcl(t, s.Name, mid0, rate, u, sigma, gapW, spx, cq) is decimal wmin)
                    {
                        var mm = MarginLin(u);
                        var pd2 = mm <= DefaultMaxMargin && wmin <= DefaultMaxWcl;
                        var pe = wmin <= ExpC1MaxWcl && mm <= ExpC1MaxMargin;
                        pass = new JsonObject { ["default"] = pd2, ["expC1"] = pe };
                        dd = new JsonObject
                        {
                            ["0.72"] = Num((1 - 0.72) - (double)(wmin / Cap)), ["0.701"] = Num((1 - 0.701) - (double)(wmin / Cap)),
                            ["ddBlocajCore"] = Num(DdBlocajCore(wmin, Cap)),
                            ["ddBlocajCoreByP"] = KeyMap(PGridKeys, i => Num(DdBlocajCore(wmin, PGrid[i]))),
                            ["wclToDdRoomRatio"] = Num(WclToDdRoomRatio(wmin, Cap)), ["wclMinEur"] = Num(wmin),
                        };
                        mlf = pe ? "FEASIBLE_AT_MIN_LOT" : "REJECT_AT_MIN_LOT";
                        if (h == 2) { A.PassDefault = pd2; A.PassExpC1 = pe; }
                    }
                }
                passByH[HKeys[h]] = pass.DeepClone();
                byHJ[HKeys[h]] = new JsonObject
                {
                    ["sigma"] = Num(sigma),
                    ["stopDistancePx"] = KeyMap(StopKeys, k => double.IsFinite(sigma) ? Num((decimal)(StopMult[k] * sigma) * mid0) : null),
                    ["volumes"] = vols, ["passesMinLot"] = pass, ["ddEffAtMinLot"] = dd,
                    ["minLotFeasibilityCheckEquivalent"] = mlf,
                };
            }
            // QUANT deviation 2: recompute WCL (H1, min lot, 1 sigma) with the RAW declared gap = p99; Core applies the class floor
            // (EffectiveGapFraction = max(declared, floor)), so the difference to the published WCL must be exactly 0 when n >= 30.
            JsonObject dev2;
            {
                var u0 = c.MinimumUnits; var cq0 = commByU.TryGetValue(u0, out var q0) ? q0 : null; var sg1 = sigmaAnnual[2];
                decimal? wPub = double.IsFinite(sg1) && cq0 is not null ? Wcl(t, s.Name, mid0, rate, u0, sg1, gapW, spx, cq0) : null;
                decimal? wRaw = double.IsFinite(sg1) && cq0 is not null && double.IsFinite(gapP99) ? Wcl(t, s.Name, mid0, rate, u0, sg1, (decimal)(gapP99 / 100.0), spx, cq0) : null;
                decimal? wMax = double.IsFinite(sg1) && cq0 is not null ? Wcl(t, s.Name, mid0, rate, u0, sg1, gapMaxW, spx, cq0) : null;
                dev2 = new JsonObject
                {
                    ["gapP99Pct"] = Num(gapP99), ["gapFloorPct"] = Num(floorPct), ["wclGapBasisPct"] = Num(wclGapPct), ["gapP99Status"] = gb.P99Status,
                    ["floorActive"] = double.IsFinite(gapP99) ? gapP99 < floorPct : null,
                    ["wclMinLotH1PublishedEur"] = Num(wPub), ["wclMinLotH1RawP99Eur"] = Num(wRaw),
                    ["rawP99MinusPublishedEur"] = wPub is decimal a1 && wRaw is decimal b1 ? Num(b1 - a1) : null,
                    ["gapMaxMinusPublishedEur"] = wPub is decimal a2 && wMax is decimal b2 ? Num(b2 - a2) : null,
                };
            }
            econ = new JsonObject
            {
                ["fx"] = new JsonObject { ["quoteAsset"] = c.QuoteAsset, ["quoteToEurByQuarter"] = PeriodMap(p => Num(fx.Rate(c.QuoteAsset, p))),
                    ["usdToEurAnnual"] = Num(fx.Rate("USD", 0)), ["route"] = c.QuoteAsset == "EUR" ? "IDENTITY" : c.QuoteAsset == "USD" ? "INVERSE_EURUSD_REF_MID" : "CORE_TWO_HOP_USD" },
                ["commission"] = commRows, ["swap"] = swap,
                ["marginPerUnitEur"] = Num(t.MarginPerUnitEur), ["marginBasis"] = "D13_CURRENT_LINEAR_MARGIN",
                ["minUnits"] = Num(c.MinimumUnits), ["stepUnits"] = Num(c.VolumeStepUnits), ["maxUnits"] = Num(c.MaximumUnits),
                ["volumeGrid"] = grid, ["volumesAtMarginPctOf300"] = atPct, ["byH"] = byHJ,
                ["passesMinLot"] = new JsonObject { ["default"] = A.PassDefault, ["expC1"] = A.PassExpC1, ["basis"] = "H1_STOP_1SIGMA_ANNUAL_REF_GAP_MAX_P99_FLOOR" },
                ["tieredMarginMinLotEur"] = Num(tiered0),
                ["deviation2"] = dev2,
            };
        }
        else
        {
            for (var h = 0; h < 6; h++) passByH[HKeys[h]] = new JsonObject { ["default"] = false, ["expC1"] = false };
            if (t is null) gapsToFill.Add(new JsonObject { ["code"] = "TERMS_PENDING_BROKER_COLLECTION", ["symbol"] = s.Name });
            else gapsToFill.Add(new JsonObject { ["code"] = fxStatus == "OK" ? "ECONOMICS_UNAVAILABLE_" + termsStatus : "FX_ROUTE_MISSING", ["symbol"] = s.Name });
        }

        // ---------------- coverage
        long firstBar = m5.Count > 0 ? m5[0].OpenUtcMs : 0, lastBar = m5.Count > 0 ? m5[^1].OpenUtcMs : 0;
        long maxSil = 0; for (var i = 1; i < m5.Count; i++) maxSil = Math.Max(maxSil, m5[i].OpenUtcMs - m5[i - 1].OpenUtcMs - M5);
        var complete = m5.Count > 0 && firstBar <= From + 5 * D1 && lastBar >= To - 5 * D1 && maxSil <= 5 * D1;
        if (!complete) gapsToFill.Add(new JsonObject { ["code"] = "COVERAGE_INCOMPLETE", ["symbol"] = s.Name });

        A.Block = new JsonObject
        {
            ["assetClass"] = t?.AssetClass ?? "PENDING_BROKER_COLLECTION", ["factor"] = factor, ["source"] = s.Source,
            ["spreadWeighting"] = s.Source == "TICKS" ? "TIME_WEIGHTED_1MIN_LAST_QUOTE" : "M5_EDGE_SAMPLE",
            ["universeStatus"] = exotic.Contains(s.Name) ? "EXCLUDED_EXOTIC_PREREG_S2" : "INCLUDED",
            ["termsStatus"] = termsStatus, ["fxStatus"] = fxStatus, ["tierStatus"] = tierStatus,
            ["coverage"] = new JsonObject
            {
                ["ticksBid"] = s.TicksBid, ["ticksAsk"] = s.TicksAsk, ["barRowsM5"] = s.BarRows, ["nonPositivePriceSkipped"] = s.NonPositive,
                ["barsM5"] = m5.Count, ["oneSidedBucketsM5"] = s.OneSidedM5,
                ["firstBarDateUtc"] = m5.Count > 0 ? DateOf(firstBar) : null, ["lastBarDateUtc"] = m5.Count > 0 ? DateOf(lastBar) : null,
                ["maxSilenceHours"] = Num(maxSil / 3_600_000.0), ["coverageStatus"] = complete ? "COMPLETE" : "INCOMPLETE",
                ["edgeStatus"] = s.Source == "TICKS" ? "NOT_APPLICABLE" : complete ? "EDGE_COMPLETE" : "EDGE_PARTIAL",
                ["weeksAllHValid"] = validWeeks.Aggregate((x, y) => x.Intersect(y, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal)).Count,
            },
            ["refPriceByQuarter"] = PeriodMap(p => Num(refs[p])),
            ["sigmaByQuarter"] = sigJ,
            ["returns"] = retJ,
            ["costThresholds"] = ctJ,
            ["costRt"] = new JsonObject
            {
                ["spreadP50Bps"] = Num(spP50Bps), ["spreadP90Bps"] = Num(spP90Bps), ["commRtBps"] = Num(commRtBpsMin), ["slipRtBps"] = Num(slipRt),
                ["crt50Bps"] = Num(crt50), ["crt90Bps"] = Num(crt90), ["commSource"] = "CORE_NATIVE_BROKER_COSTS_MIN_LOT_ANNUAL_REF",
                ["slipSource"] = "PREREG_S4_WAVE2_CANONICAL_0_5_BPS_PER_SIDE",
                ["slipRtBpsCore"] = Num(slipRtCore), ["crt50BpsCore"] = Num(crt50Core), ["crt90BpsCore"] = Num(crt90Core),
                ["slipSourceCore"] = "CORE_ADVERSE_SLIPPAGE_MAX_TICK_SPREAD_P50_2E5_MID",
                ["spreadTimeFracGt25Bps"] = Num(Frac(byPeriod[0].Item1, 25)), ["spreadTimeFracGt50Bps"] = Num(Frac(byPeriod[0].Item1, 50)),
            },
            ["spread"] = new JsonObject { ["timeWeighted"] = tw, ["eventWeighted"] = ev },
            ["economics"] = econ,
            ["passesMinLot"] = new JsonObject { ["default"] = A.PassDefault, ["expC1"] = A.PassExpC1 },
            ["passesMinLotByH"] = passByH,
            ["gaps"] = gapsJ,
            ["weekly"] = weeklyJ,
        };

        // ---------------- prereg §9 records
        for (var h = 0; h < 6; h++)
        {
            var allMid = A.Wins[h].Select(w => w.Rmid * 1e4).ToList();
            var abs = allMid.Select(Math.Abs).ToList();
            var ok = abs.Count >= MinCellN;
            var sa = abs.ToArray(); Array.Sort(sa);
            var ma = ok ? Moments(sa) : (double.NaN, double.NaN, double.NaN, double.NaN);
            var ms = ok ? Moments(allMid.ToArray()) : (double.NaN, double.NaN, double.NaN, double.NaN);
            var absRet = new JsonObject();
            string[] qk = { "p01", "p05", "p10", "p25", "p50", "p75", "p90", "p95", "p99" };
            for (var i = 0; i < 9; i++) absRet[qk[i]] = ok ? Num(Quantile(sa, Q9[i])) : null;
            absRet["mean"] = Num(ma.Item1); absRet["sd"] = Num(ma.Item2); absRet["kurtosis"] = Num(ma.Item4);
            var e = A.Block["economics"] as JsonObject; var sw = e?["swap"] as JsonObject;
            var rec = new JsonObject
            {
                ["symbol"] = s.Name, ["H"] = HKeys[h], ["n"] = abs.Count, ["absRet"] = absRet,
                ["ret"] = new JsonObject { ["mean"] = Num(ms.Item1), ["sd"] = Num(ms.Item2) },
                ["fracAbsRetGtKxCostRt"] = KeyMap(KCostKeys, k => ok && double.IsFinite(crt50) ? Num(Frac(allMid, KCost[k] * crt50)) : null),
                ["costRtBps"] = new JsonObject { ["spread"] = Num(spP50Bps), ["commission"] = Num(commRtBpsMin), ["slippage"] = Num(slipRt), ["total"] = Num(crt50),
                    ["slippageCore"] = Num(slipRtCore), ["totalCore"] = Num(crt50Core) },
                ["fracAbsGtBps"] = KeyMap(AbsBpsKeys, k => ok ? Num(Frac(allMid, AbsBps[k])) : null),
                ["fracExecPositive"] = new JsonObject
                {
                    ["long"] = ok ? Num(A.Wins[h].Count(w => w.Rl > 0) / (double)A.Wins[h].Count) : null,
                    ["short"] = ok ? Num(A.Wins[h].Count(w => w.Rs > 0) / (double)A.Wins[h].Count) : null,
                },
                ["spreadBpsByHourUtc"] = KeyMap(Enumerable.Range(0, 24).Select(x => x.ToString("D2", CultureInfo.InvariantCulture)).ToArray(), x => Q5Obj(byHour[x].Item1)),
                ["spreadBpsBySession"] = KeyMap(Sessions, se => Q5Obj(bySess[se, 0].Item1)),
                ["swapPerNight"] = new JsonObject
                {
                    ["longEur"] = sw?["longEur"]?.DeepClone(), ["shortEur"] = sw?["shortEur"]?.DeepClone(), ["longBps"] = sw?["longBps"]?.DeepClone(),
                    ["shortBps"] = sw?["shortBps"]?.DeepClone(), ["tripleWeekday"] = sw?["tripleWeekday"]?.DeepClone(), ["chargeWeekends"] = sw?["chargeWeekends"]?.DeepClone(),
                },
                ["volumes"] = volumesForRecord(h),
                ["volumesAtMarginPctOf300"] = KeyMap(MarginPcts.Select(x => x.ToString(CultureInfo.InvariantCulture)).ToArray(),
                    i => e?["volumesAtMarginPctOf300"]?[MarginPcts[i].ToString(CultureInfo.InvariantCulture)]?["units"]?.DeepClone()),
                ["gapFloorPct"] = Num(floorPct),
                ["gaps"] = new JsonObject { ["weeklyCountGt"] = gapsJ["weeklyCountGt"]!.DeepClone() },
                ["oos_rows_seen"] = 0, ["prefix_rows_used"] = 0,
                ["spreadWeighting"] = A.Block["spreadWeighting"]!.DeepClone(), ["source"] = s.Source,
                ["passesMinLot"] = passByH[HKeys[h]]!.DeepClone(),
                ["refPriceByQuarter"] = A.Block["refPriceByQuarter"]!.DeepClone(), ["sigmaByQuarter"] = sigJ[HKeys[h]]!.DeepClone(),
                ["gapMaxObserved"] = gapsJ["gapMaxObserved"]?.DeepClone(), ["gapMaxWithFloor"] = gapsJ["gapMaxWithFloor"]?.DeepClone(),
            };
            A.Records.Add(rec);
        }
        return A;
    }

    private static JsonObject Q5Obj(List<double> v)
    {
        var o = new JsonObject();
        string[] k = { "p50", "p75", "p90", "p95", "p99" };
        if (v.Count < MinCellN) { foreach (var x in k) o[x] = null; return o; }
        var a = v.ToArray(); Array.Sort(a);
        for (var i = 0; i < 5; i++) o[k[i]] = Num(Quantile(a, Q5[i]));
        return o;
    }
}
