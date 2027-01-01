using Mxm.Core;
using Mxm.Core.CleanSlate;

namespace Mxm.Research.R0;

/// <summary>Deterministic synthetic self-test (no data, no network). Exit 0 only when every check passes.</summary>
internal static class SelfTest
{
    private static int _n, _fail;
    private static void Check(bool ok, string name) { _n++; if (!ok) { _fail++; Console.Error.WriteLine("SELFTEST_FAIL:" + name); } }
    private static bool Throws(Action a, string code)
    {
        try { a(); return false; }
        catch (R0Failure f) { return f.Code == code; }
        catch (ArgumentException e) { return e.Message == code; }
    }

    public static NativeObservedContractTerms Contract(string sym, string quote) => new(sym, quote, R0Engine.DevFromMs, 1000m, 1000m, 10_000_000m, 100_000m,
        1, 3_500_000_000L, 1, 0L, "USD", 0, 0, -1m, 0.2m, 4, 24, 1260, 3, false, 0);

    public static Dictionary<string, TermsRow> SyntheticTerms() => new(StringComparer.Ordinal)
    {
        ["EURUSD"] = new TermsRow { Symbol = "EURUSD", AssetClass = "fx", Factor = "fx", Contract = Contract("EURUSD", "USD"), MarginPerUnitEur = 0.0333m, PriceDigits = 5 },
        ["USDJPY"] = new TermsRow { Symbol = "USDJPY", AssetClass = "fx", Factor = "fx", Contract = Contract("USDJPY", "JPY") with { PipPosition = 2 }, MarginPerUnitEur = 0.0333m, PriceDigits = 3 },
    };

    /// <summary>Synthetic two-symbol tick stream (deterministic LCG); returns per-symbol ordered ticks.</summary>
    public static List<(long At, int Ord, int Side, long Px)>[] SyntheticTicks(int days)
    {
        var res = new[] { new List<(long, int, int, long)>(), new List<(long, int, int, long)>() };
        ulong seed = 12345;
        double Rnd() { seed = seed * 6364136223846793005UL + 1442695040888963407UL; return (seed >> 11) / (double)(1UL << 53); }
        double[] px = { 1.10000, 150.000 };
        for (long m = 0; m < days * 1440L; m++)
        {
            var t = R0Engine.DevFromMs + m * 60_000L;
            var dow = (t / R0Engine.D1 + 4) % 7;
            if (dow == 6) continue; // Saturday closed -> weekend silences
            if (m % 1440 == 600 && m / 1440 == 3) { m += 180; continue; } // one 3h mid-week closure
            for (var o = 0; o < 2; o++)
            {
                px[o] *= Math.Exp((Rnd() - 0.5) * 0.0006);
                var bid = (long)Math.Round(px[o] * 100_000);
                var sp = 2 + (long)(Rnd() * 6);
                res[o].Add((t + 1000 + o, o, 0, bid));
                res[o].Add((t + 2000 + o, o, 1, bid + sp));
            }
        }
        return res;
    }

    public static JsonObject BuildFrom(IEnumerable<(long At, int Ord, int Side, long Px)> stream)
    {
        var e = new R0Engine(R0Engine.DevFromMs, R0Engine.DevUntilMs, 0.5m);
        var st = new[] { e.AddSymbol("EURUSD", "TICKS"), e.AddSymbol("USDJPY", "TICKS") };
        foreach (var (at, o, s, p) in stream) e.OnTick(st[o], at, s, p);
        e.FinishIngestion();
        return e.Build(SyntheticTerms(), "IDENTICAL", new JsonObject { ["status"] = "IDENTICAL" }, new JsonObject(), new JsonObject(), new HashSet<string>());
    }

    public static int Run()
    {
        // 1. canonical price text identical to Python str(Decimal(v)/Decimal(100000))
        Check(NativeTickBarAggregator.FormatScaled(110000) == "1.1" && NativeTickBarAggregator.FormatScaled(100000) == "1" &&
              NativeTickBarAggregator.FormatScaled(1) == "0.00001" && NativeTickBarAggregator.FormatScaled(12345678) == "123.45678" &&
              NativeTickBarAggregator.FormatScaled(15000000) == "150", "format_scaled");
        Check(Throws(() => NativeTickBarAggregator.ParseScaled("1.000001"), "NATIVE_TICK_BAR_PRICE_SCALE"), "parse_scale_guard");

        // 2. UTC anchors: H8 at 00/08/16, D1 at 00:00
        var h8 = new NativeTickBarAggregator(NativeTickBarAggregator.H8Ms);
        var t0 = R0Engine.DevFromMs;
        h8.Add(t0 + 8 * 3_600_000L - 1, 0, 100); h8.Add(t0 + 8 * 3_600_000L - 1, 1, 101);
        h8.Add(t0 + 8 * 3_600_000L, 0, 100); h8.Add(t0 + 8 * 3_600_000L, 1, 101);
        var hb = h8.Bars();
        Check(hb.Count == 2 && hb[0].OpenUtcMs == t0 && hb[1].OpenUtcMs == t0 + 8 * 3_600_000L, "h8_anchor");
        Check(Throws(() => new NativeTickBarAggregator(7 * 3_600_000L), "NATIVE_TICK_BAR_PERIOD_INVALID"), "period_guard");

        // 3. one-sided buckets never become bars; non-positive prices skipped
        var a1 = new NativeTickBarAggregator(NativeTickBarAggregator.H1Ms);
        a1.Add(t0, 0, 100); a1.Add(t0 + 3_600_000L, 0, 100); a1.Add(t0 + 3_600_000L, 1, 0); a1.Add(t0 + 3_600_000L, 1, 102);
        Check(a1.Bars().Count == 1 && a1.OneSidedBuckets == 1 && a1.SkippedNonPositivePrice == 1 && a1.OneSidedBucketList().Count == 1 && a1.OneSidedBucketList()[0].Side == 0, "one_sided_and_zero");

        // 4. AddBar(M5) == direct ticks for H1/H4/H8/D1 ; reverse sub-bar order fail-closed
        var ticks = SyntheticTicks(10)[0];
        var m5 = new NativeTickBarAggregator(NativeTickBarAggregator.M5Ms);
        foreach (var (at, _, s, p) in ticks) m5.Add(at, s, p);
        foreach (var per in new[] { NativeTickBarAggregator.H1Ms, NativeTickBarAggregator.H4Ms, NativeTickBarAggregator.H8Ms, NativeTickBarAggregator.D1Ms })
        {
            var d = new NativeTickBarAggregator(per); var u = new NativeTickBarAggregator(per);
            foreach (var (at, _, s, p) in ticks) d.Add(at, s, p);
            foreach (var b in m5.Bars()) u.AddBar(b);
            Check(NativeTickBarAggregator.CanonicalCsv(new Dictionary<string, List<NativeTickBar>> { ["X"] = d.Bars() }) ==
                  NativeTickBarAggregator.CanonicalCsv(new Dictionary<string, List<NativeTickBar>> { ["X"] = u.Bars() }), "addbar_equals_ticks_" + per);
        }
        var rev = new NativeTickBarAggregator(NativeTickBarAggregator.H1Ms); var mb = m5.Bars();
        rev.AddBar(mb[1]);
        Check(Throws(() => rev.AddBar(mb[0]), "NATIVE_TICK_BAR_SUBBAR_ORDER"), "addbar_reverse_guard");
        Check(Throws(() => rev.AddBar(mb[1]), "NATIVE_TICK_BAR_SUBBAR_ORDER"), "addbar_duplicate_guard");

        // 4b. closure threshold max(2H, 1h) exactly (QUANT answer 2): a 90 min silence is NOT a closure at H1, a 150 min one is
        var hAgg = new NativeTickBarAggregator(NativeTickBarAggregator.H1Ms);
        for (var k = 0; k < 3; k++) { hAgg.Add(t0 + k * 3_600_000L + 1, 0, 110000); hAgg.Add(t0 + k * 3_600_000L + 2, 1, 110010 + k); }
        var symR = new SymState("X", "TICKS") { Bars = new List<NativeTickBar>[R0Engine.TfMs.Length] };
        for (var k = 0; k < symR.Bars.Length; k++) symR.Bars[k] = new List<NativeTickBar>();
        symR.Bars[3] = hAgg.Bars();
        var short90 = R0Engine.Returns(symR, 2, new List<(long, long, long, long)> { (t0 + 70 * 60_000L, t0 + 160 * 60_000L, t0, t0 + 2 * 3_600_000L) });
        var long150 = R0Engine.Returns(symR, 2, new List<(long, long, long, long)> { (t0 + 70 * 60_000L, t0 + 220 * 60_000L, t0, t0 + 3 * 3_600_000L) });
        Check(symR.Bars[3].Count == 3 && short90.Closure == 0 && short90.Valid.Count == 2 && long150.Closure == 2 && long150.Valid.Count == 0, "closure_threshold_2h");
        // 4c. spec M5/M6/M7: non-overlapping returns between consecutive bars, mid = (bid_c + ask_c) / 2,
        //     exec long = ln(bid_c[k] / ask_c[k-1]), exec short = ln(bid_c[k-1] / ask_c[k]) (short enters at BID, exits at ASK)
        var rbars = symR.Bars[3];
        double MidOf(NativeTickBar b) => ((double)b.BidClose + (double)b.AskClose) / 2.0;
        var okRet = short90.Valid.Count == 2;
        for (var k = 1; okRet && k < rbars.Count; k++)
        {
            var w = short90.Valid[k - 1];
            okRet = w.OpenMs == rbars[k].OpenUtcMs && Math.Abs(w.Rmid - Math.Log(MidOf(rbars[k]) / MidOf(rbars[k - 1]))) < 1e-15;
        }
        Check(okRet, "returns_non_overlapping_mid");
        Check(rbars.All(b => b.MidClose == (b.BidClose + b.AskClose) / 2m && b.MidClose != b.BidClose), "mid_close_is_bid_ask_mean");
        var okExec = true;
        for (var k = 1; okExec && k < rbars.Count; k++)
        {
            var w = short90.Valid[k - 1];
            okExec = Math.Abs(w.Rl - Math.Log((double)rbars[k].BidClose / (double)rbars[k - 1].AskClose)) < 1e-15 &&
                     Math.Abs(w.Rs - Math.Log((double)rbars[k - 1].BidClose / (double)rbars[k].AskClose)) < 1e-15 && w.Rs < 0 && w.Rl < 0;
        }
        Check(okExec, "exec_returns_bid_ask_sides");
        // 4d. spec M10: sessions ASIA [0,7) LONDON [7,12) OVERLAP [12,16) NY [16,21) ROLLOVER [21,24)
        Check(Enumerable.Range(0, 24).All(h => R0Engine.SessionOf(h) == (h < 7 ? 0 : h < 12 ? 1 : h < 16 ? 2 : h < 21 ? 3 : 4)) &&
              R0Engine.SessionOf(23) == 4 && R0Engine.SessionOf(21) == 4 && R0Engine.SessionOf(20) == 3 && R0Engine.Sessions[4] == "ROLLOVER", "sessions_rollover_21_24");

        // 5. OOS fail-closed and prefix excluded (prefix_rows_used stays 0)
        var e = new R0Engine(R0Engine.DevFromMs, R0Engine.DevUntilMs, 0.5m);
        var s1 = e.AddSymbol("EURUSD", "TICKS");
        e.OnTick(s1, R0Engine.DevFromMs - 1, 0, 110000);
        Check(e.PreWindowRowsSkipped == 1 && e.PrefixRowsUsed == 0, "prefix_excluded");
        Check(Throws(() => e.OnTick(s1, R0Engine.DevUntilMs, 0, 110000), "R0_OOS_ROW_SEEN") && e.OosRowsSeen == 1, "oos_tick_guard");
        var e2 = new R0Engine(R0Engine.DevFromMs, R0Engine.DevUntilMs, 0.5m);
        var s2 = e2.AddSymbol("HK50", "M5_EDGE_SAMPLE");
        Check(Throws(() => e2.OnM5Bar(s2, R0Engine.DevUntilMs - 60_000L, 1, 1, 1, 1, 2, 2, 2, 2, 1, 1), "R0_OOS_ROW_SEEN"), "oos_bar_guard");
        Check(Throws(() => new R0Engine(R0Engine.DevFromMs, R0Engine.DevUntilMs + 1, 0.5m), "R0_WINDOW_NOT_DEV_2024_2025"), "window_guard");
        var e3 = new R0Engine(R0Engine.DevFromMs, R0Engine.DevUntilMs, 0.5m); var s3 = e3.AddSymbol("X", "TICKS");
        e3.OnTick(s3, R0Engine.DevFromMs + 10, 0, 1); 
        Check(Throws(() => e3.OnTick(s3, R0Engine.DevFromMs + 5, 0, 1), "R0_TICK_ORDER_VIOLATION"), "tick_order_guard");

        // 6. full synthetic build + shuffle invariance (cross-symbol interleaving permuted; per-symbol order kept)
        var per2 = SyntheticTicks(70);
        var merged = per2[0].Concat(per2[1]).OrderBy(x => x.At).ThenBy(x => x.Ord).ToList();
        var outA = BuildFrom(merged);
        var shuffled = new List<(long, int, int, long)>(); int i0 = 0, i1 = 0; ulong sd = 99;
        while (i0 < per2[0].Count || i1 < per2[1].Count)
        {
            sd = sd * 6364136223846793005UL + 1; var pick = (sd >> 33) % 2 == 0;
            if ((pick && i0 < per2[0].Count) || i1 >= per2[1].Count) shuffled.Add(per2[0][i0++]); else shuffled.Add(per2[1][i1++]);
        }
        var outB = BuildFrom(shuffled);
        static string Strip(JsonObject o) { var c = (JsonObject)o.DeepClone(); ((JsonObject)c["provenance"]!)["code"] = null; return c.ToJsonString(); }
        Check(Strip(outA) == Strip(outB), "shuffle_invariance");
        var mm = BuildFrom(merged.Take(20_000));
        var e4 = new R0Engine(R0Engine.DevFromMs, R0Engine.DevUntilMs, 0.5m);
        var st4 = new[] { e4.AddSymbol("EURUSD", "TICKS"), e4.AddSymbol("USDJPY", "TICKS") };
        foreach (var (at, o, sd2, p) in merged.Take(20_000)) e4.OnTick(st4[o], at, sd2, p);
        e4.FinishIngestion();
        var mis = e4.Build(SyntheticTerms(), "MISMATCH", new JsonObject { ["status"] = "MISMATCH" }, new JsonObject(), new JsonObject(), new HashSet<string>());
        Check(mm["usableForR0"]!.GetValue<bool>() && !mis["usableForR0"]!.GetValue<bool>() && mis["usableForR0Reasons"]!.ToJsonString().Contains("PARITY_MISMATCH"), "parity_gate_marks_unusable");
        Check(outA["oos_rows_seen"]!.GetValue<long>() == 0 && outA["prefix_rows_used"]!.GetValue<long>() == 0, "output_boundary_zero");
        Check(((JsonArray)outA["records"]!).Count == 12, "records_count");
        var eu = (JsonObject)outA["symbols"]!["EURUSD"]!;
        Check(eu["economics"] is JsonObject && eu["fxStatus"]!.GetValue<string>() == "OK", "economics_present");
        Check(outA["symbols"]!["USDJPY"]!["fxStatus"]!.GetValue<string>() == "OK", "fx_two_hop_jpy");
        var h1 = (JsonObject)eu["returns"]!["H1"]!;
        Check(h1["nClosureExcluded"]!.GetValue<int>() >= 1 && h1["nValid"]!.GetValue<int>() > 500, "closure_exclusion_applied");
        var m15 = (JsonObject)eu["returns"]!["M15"]!;
        Check(m15["nClosureExcluded"]!.GetValue<int>() >= 1, "closure_exclusion_m15");
        Check(eu["gaps"]!["byType"]!["OVERNIGHT"]!["ALL"]!["max"]?.GetValue<string>() == "SUPPRESSED_LOW_N", "gap_low_n_suppressed");
        var gj = (JsonObject)eu["gaps"]!;
        Check(gj["gapP99Status"]!.GetValue<string>() == "SUPPRESSED_LOW_N" && gj["gapP99Pct"] is null &&
              gj["wclGapBasisPct"]!.GetValue<double>() == gj["gapMaxWithFloor"]!.GetValue<double>() &&
              gj["gapMaxWithFloor"]!.GetValue<double>() >= gj["gapFloorPct"]!.GetValue<double>(), "gap_low_n_published_basis");
        // spec M15: the asset-class gap floor is applied in the published analysis (EURUSD = fx = 2 %), basis never below it
        Check(gj["gapFloorPct"]!.GetValue<double>() == 2.0 && gj["wclGapBasisPct"]!.GetValue<double>() >= 2.0 && gj["gapMaxWithFloor"]!.GetValue<double>() >= 2.0, "gap_class_floor_published_fx_2pct");
        var ddj = eu["economics"]!["byH"]!["H1"]!["ddEffAtMinLot"]!;
        Check(Math.Abs(ddj["ddBlocajCore"]!.GetValue<double>() - (0.28 - 2.5 * ddj["wclMinEur"]!.GetValue<double>() / 300.0)) < 1e-5, "dd_blocaj_core_published");
        Check(outA["correlation"]!["universe"]!.GetValue<string>() == "PASSES_MIN_LOT_DEFAULT_OR_EXPC1" &&
              outA["correlationAllSymbols"]!["H1"]!["symbols"]!.AsArray().Count == 2, "correlation_universes");

        // 7. HF7 quantile, Core constants, tier conversion reconciliation, gap floors
        Check(Math.Abs(R0Stats.Quantile(Enumerable.Range(1, 10).Select(x => (double)x).ToArray(), 0.25) - 3.25) < 1e-12, "hf7_quantile");
        // spec M9: G2 EXCESS kurtosis (Excel KURT / pandas kurt reference: 1..10 -> -1.2), G1 skew 0, sample SD sqrt(55/6)
        var mo = R0Stats.Moments(Enumerable.Range(1, 10).Select(x => (double)x).ToArray());
        Check(Math.Abs(mo.Kurt - (-1.2)) < 1e-12 && Math.Abs(mo.Skew) < 1e-12 && Math.Abs(mo.Sd - Math.Sqrt(55.0 / 6.0)) < 1e-12 && mo.Mean == 5.5, "moments_excess_kurtosis_g2");
        Check(R0Engine.DefaultMaxMargin == 105m && R0Engine.DefaultMaxWcl == 13.5m && R0Engine.ExpC1MaxWcl == 33.6m && R0Engine.ExpC1MaxMargin == 150m, "min_lot_limits");
        // QUANT m-4: replica self-consistency + Cloud's <= 0 rejection (Cloud source text pinned by the Python test, not executed)
        Check(CloudTierConversion.VolumeThresholdEur(1_000_000m, 0.92m) == 920_000m && CloudTierConversion.VolumeThresholdEur(250_000m, 1m / 1.0850m) == 250_000m / 1.0850m &&
              CloudTierConversion.VolumeThresholdEur(0m, 0.92m) is null && CloudTierConversion.VolumeThresholdEur(-5m, 0.92m) is null &&
              CloudTierConversion.VolumeThresholdEur(decimal.MaxValue, 2m) is null, "tier_conversion_replica_self_consistency");

        // 8. QUANT M-1: low-n gap basis never below the observed max (1 <= n <= 29, observed > class floor)
        var lowN = new List<double> { 0.4, 0.9, 3.7, 1.2, 0.3 };
        var gbl = R0Engine.GapBasis(lowN, 2.0);
        Check(gbl.P99Status == "SUPPRESSED_LOW_N" && double.IsNaN(gbl.P99) && gbl.WclBasis == 3.7 && gbl.MaxWithFloor == 3.7, "gap_low_n_basis_max_observed");
        var gblLow = R0Engine.GapBasis(new List<double> { 0.4, 0.9 }, 2.0);
        Check(gblLow.WclBasis == 2.0 && gblLow.MaxWithFloor == 2.0 && R0Engine.GapBasis(new List<double>(), 2.0).P99Status == "NO_GAPS", "gap_low_n_basis_floor_when_below");
        var many = Enumerable.Range(1, 40).Select(i => i * 0.1).ToList();
        var gbm = R0Engine.GapBasis(many, 2.0);
        Check(gbm.P99Status == "OK" && Math.Abs(gbm.P99 - R0Stats.Quantile(many.ToArray(), 0.99)) < 1e-12 && gbm.WclBasis == Math.Max(gbm.P99, 2.0), "gap_basis_n_ge_30");

        // 9. QUANT deviation 2: WCL recomputed with the RAW gap = p99 equals the published WCL (basis max(p99, floor)) when p99 >= floor,
        //    and Core's EffectiveGapFraction makes a raw p99 below the floor collapse to the floor (idempotent, no double counting)
        var fxr = new FxRefs(new Dictionary<string, decimal?[]>(StringComparer.Ordinal) { ["EURUSD"] = new decimal?[] { 1.1m, 1.1m, 1.1m, 1.1m, 1.1m } });
        var tEu = SyntheticTerms()["EURUSD"]; var rateEu = fxr.Rate("USD", 0)!.Value;
        var cqEu = new R0Engine(R0Engine.DevFromMs, R0Engine.DevUntilMs, 0.5m).Commission(tEu, fxr, 0, 1.09995m, 1.10005m, 1000m, out _)!;
        decimal? W(decimal g) => R0Engine.Wcl(tEu, "EURUSD", 1.1m, rateEu, 1000m, 0.004, g, 0.0001m, cqEu);
        var p99Hi = (decimal)(gbm.P99 / 100.0); var basisHi = (decimal)(gbm.WclBasis / 100.0);
        Check(W(p99Hi) is decimal w1 && W(basisHi) is decimal w2 && w1 - w2 == 0m && W(0.01m) == W(0.02m) && W(0.03m) > W(0.02m), "deviation2_raw_p99_diff_zero");
        // 9b. spec M11: WCL slippage = max(tick, spread, MinAdverseSlippageFractionOfPrice * mid) (ContractTermsAuthority.cs:187-188).
        //     At mid 1.1 the 0.00002*mid term (2.2e-5) dominates tick 1e-5 and a zero spread, so WCL(spread 0) == WCL(spread 2.2e-5);
        //     spreads below it do not change WCL and a wide spread raises it (slippage is load-bearing in the Core WCL).
        decimal? WS(decimal sp) => R0Engine.Wcl(tEu, "EURUSD", 1.1m, rateEu, 1000m, 0.004, 0.02m, sp, cqEu);
        var slipFloor = ContinuousRiskConfig.Canonical.MinAdverseSlippageFractionOfPrice * 1.1m;
        Check(slipFloor == 0.000022m && WS(0m) is decimal ws0 && WS(slipFloor) == ws0 && WS(0.00001m) == ws0 && WS(0.001m) > ws0, "wcl_slippage_min_adverse_2e5_mid");
        // spec M11 (cost variant, QUANT m-7): the Core slippage used in costRt.slipRtBpsCore keeps the 0.00002*mid term
        Check(R0Engine.CoreAdverseSlipPerSide(0.00001m, 0m, 1.1m) == 0.000022m && R0Engine.CoreAdverseSlipPerSide(0.00001m, 0.00002m, 1.1m) == 0.000022m &&
              R0Engine.CoreAdverseSlipPerSide(0.00001m, 0.0001m, 1.1m) == 0.0001m && R0Engine.CoreAdverseSlipPerSide(0.001m, 0m, 1.1m) == 0.001m, "cost_slip_core_min_adverse_2e5_mid");
        // spec M12: per-side commission minimum (floor) applies when the linear fee is below it (Core EffectiveSideCommissionEur)
        var tFl = new TermsRow { Symbol = "EURUSD", AssetClass = "fx", Factor = "fx", Contract = Contract("EURUSD", "USD") with { PreciseMinimumWire = 1_000_000_000L }, MarginPerUnitEur = 0.0333m, PriceDigits = 5 };
        var cqFl = new R0Engine(R0Engine.DevFromMs, R0Engine.DevUntilMs, 0.5m).Commission(tFl, fxr, 0, 1.09995m, 1.10005m, 1000m, out var stFl);
        Check(stFl == "OK" && cqFl is not null && cqFl.Floor > 0m && cqFl.Floor > cqFl.PerUnit * 1000m && cqFl.Buy == cqFl.Floor && cqFl.Sell == cqFl.Floor &&
              cqEu.Floor == 0m && cqEu.Buy > 0m && cqEu.Buy < cqFl.Buy, "commission_per_side_floor");
        // spec M14: R0 WCL is a PENDING exposure, so the entry commission (comm.Buy) is part of it: +1 EUR entry cost => +1 EUR WCL
        var wBase = R0Engine.Wcl(tEu, "EURUSD", 1.1m, rateEu, 1000m, 0.004, 0.02m, 0.0001m, cqEu);
        var wEntry = R0Engine.Wcl(tEu, "EURUSD", 1.1m, rateEu, 1000m, 0.004, 0.02m, 0.0001m, cqEu with { Buy = cqEu.Buy + 1m });
        Check(wBase is decimal wb && wEntry is decimal we && Math.Abs(we - wb - 1m) < 0.001m, "wcl_includes_entry_cost_pending");

        // 10. QUANT M-2: DD_blocaj A2 = 0.28 - 2.5 * WCL_min / P through Core constants (independent literal oracle here)
        Check(R0Engine.DdBlocajCore(13.5m, 300m) == 0.28m - 2.5m * 13.5m / 300m && R0Engine.DdBlocajCore(33.6m, 300m) == 0m &&
              R0Engine.WclToDdRoomRatio(33.6m, 300m) == 1m, "dd_blocaj_core_a2");

        // 11. QUANT M-3 / spec M18: correlations need n_pair >= 200
        var ra = Enumerable.Range(0, 250).Select(i => Math.Sin(i * 0.37)).ToList(); var rb = ra.Select((x, i) => x + 0.1 * Math.Cos(i)).ToList();
        Check(R0Stats.MinPairN == 200 && double.IsNaN(R0Stats.PairRho(ra.Take(199).ToList(), rb.Take(199).ToList())) &&
              double.IsFinite(R0Stats.PairRho(ra.Take(200).ToList(), rb.Take(200).ToList())) &&
              R0Engine.RhoCell(199, 0.5) is JsonValue sv1 && sv1.TryGetValue<string>(out var sstr1) && sstr1 == "SUPPRESSED_LOW_N" && R0Engine.RhoCell(0, double.NaN) is null, "correlation_min_pair_200");
        // spec M18 (published cell): n == 0 -> null, 0 < n < 200 -> SUPPRESSED_LOW_N, n >= 200 -> rho
        Check(R0Engine.RhoCell(0, 0.5) is null && R0Engine.RhoCell(199, 0.5) is JsonValue sv2 && sv2.TryGetValue<string>(out var sstr2) && sstr2 == "SUPPRESSED_LOW_N" &&
              R0Engine.RhoCell(200, 0.5) is JsonValue dv2 && dv2.TryGetValue<double>(out var dd2) && dd2 == 0.5, "rho_cell_suppressed_below_200");

        // 12. QUANT m-1 / m-2: last minute sampled; prefix_rows_used measured on aggregated data
        var e5 = new R0Engine(R0Engine.DevFromMs, R0Engine.DevUntilMs, 0.5m); var s5 = e5.AddSymbol("EURUSD", "TICKS");
        e5.OnTick(s5, R0Engine.DevFromMs - 30_000L, 0, 110000);
        e5.OnTick(s5, R0Engine.DevFromMs + 1_000L, 0, 110000); e5.OnTick(s5, R0Engine.DevFromMs + 2_000L, 1, 110010);
        e5.OnTick(s5, R0Engine.DevFromMs + 61_000L, 0, 110000); e5.OnTick(s5, R0Engine.DevFromMs + 62_000L, 1, 110020);
        e5.FinishIngestion();
        Check(s5.SMin.Count == 2 && s5.SMin[1] == 1 && e5.PrefixRowsUsed == 0 && e5.PreWindowRowsSkipped == 1, "last_minute_sampled_prefix_measured");
        Check(AssetClassGapFloorReadOnly.FxFloor == 0.020m && AssetClassGapFloorReadOnly.IndexFloor == 0.025m && AssetClassGapFloorReadOnly.MetalFloor == 0.030m &&
              AssetClassGapFloorReadOnly.EnergyFloor == 0.030m && AssetClassGapFloorReadOnly.EquityFloor == 0.030m && AssetClassGapFloorReadOnly.CryptoFloor == 0.050m, "gap_floors");
        Check(AssetClassGapFloorReadOnly.FloorFor("fx", "EURUSD") == 0.020m, "gap_floor_classifier");

        Console.WriteLine(_fail == 0 ? "R0_SELFTEST_OK checks=" + _n : "R0_SELFTEST_FAILED failed=" + _fail + " of " + _n);
        return _fail == 0 ? 0 : 1;
    }
}
