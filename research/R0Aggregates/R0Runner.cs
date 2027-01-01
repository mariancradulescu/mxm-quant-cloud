using System.Security.Cryptography;
using Mxm.Core;
using Mxm.Core.CleanSlate;
using static Mxm.Research.R0.R0Stats;

namespace Mxm.Research.R0;

internal sealed partial class R0Engine
{
    public const string Schema = "mxm.r0.feasibility-aggregates.v1";

    public JsonObject Build(Dictionary<string, TermsRow> terms, string parityStatus, JsonObject parity, JsonObject dataProv, JsonObject codeProv,
        ISet<string> exotic)
    {
        if (parityStatus is not ("IDENTICAL" or "MISMATCH" or "NOT_RUN")) throw new R0Failure("R0_PARITY_STATUS_INVALID");
        if (OosRowsSeen != 0 || PrefixRowsUsed != 0) throw new R0Failure("R0_DEV_BOUNDARY_VIOLATION");
        var ordered = Symbols.OrderBy(x => x.Name, StringComparer.Ordinal).ToList();
        var refMids = new Dictionary<string, decimal?[]>(StringComparer.Ordinal);
        foreach (var s in ordered) refMids[s.Name] = Enumerable.Range(0, 5).Select(p => RefMid(s, p)).ToArray();
        var fx = new FxRefs(refMids);
        var gapsToFill = new List<JsonObject>();
        var symJ = new JsonObject(); var records = new JsonArray();
        var analyses = new Dictionary<string, SymAnalysis>(StringComparer.Ordinal);
        foreach (var s in ordered)
        {
            terms.TryGetValue(s.Name, out var t);
            var a = Analyze(s, t, fx, refMids, exotic, gapsToFill);
            analyses[s.Name] = a; symJ[s.Name] = a.Block;
            foreach (var r in a.Records) records.Add(r);
        }
        // correlations (mid log returns of valid windows) per quarter. QUANT m-5: primary universe = symbols passing the minimum lot
        // (default or expC1, spec 4.8); the all-symbols matrix is kept, labelled. QUANT M-3: n_pair < 200 => SUPPRESSED_LOW_N.
        var fundable = ordered.Where(x => analyses[x.Name].PassDefault || analyses[x.Name].PassExpC1).Select(x => x.Name).ToArray();
        var corr = CorrelationBlock(fundable, analyses, "PASSES_MIN_LOT_DEFAULT_OR_EXPC1");
        var corrAll = CorrelationBlock(ordered.Select(x => x.Name).ToArray(), analyses, "ALL_SYMBOLS_LABELLED_SECONDARY");
        var tickSyms = ordered.Count(x => x.Source == "TICKS");
        var reasons = new JsonArray();
        if (parityStatus != "IDENTICAL") reasons.Add("PARITY_" + parityStatus);
        if (tickSyms == 0) reasons.Add("NO_TICK_SYMBOLS");
        var code = (JsonObject)codeProv.DeepClone();
        code["coreDllSha256"] = FileSha(typeof(NativeTickBarAggregator).Assembly.Location);
        code["toolDllSha256"] = FileSha(typeof(R0Engine).Assembly.Location);
        return new JsonObject
        {
            ["schema"] = Schema, ["schemaVersion"] = 1, ["generatedBy"] = "research/R0Aggregates", ["readOnly"] = true, ["ordersPlaced"] = 0,
            ["rawBarsPublished"] = false, ["rawTicksPublished"] = false,
            ["oos_rows_seen"] = OosRowsSeen, ["prefix_rows_used"] = PrefixRowsUsed, ["preWindowRowsSkipped"] = PreWindowRowsSkipped,
            ["parityStatus"] = parityStatus, ["usableForR0"] = reasons.Count == 0, ["usableForR0Reasons"] = reasons,
            ["window"] = new JsonObject { ["fromUtc"] = DateOf(From), ["toUtcExclusive"] = DateOf(To), ["periods"] = Arr(PeriodKeys.Select(x => (JsonNode?)JsonValue.Create(x))) },
            ["rules"] = Rules(),
            ["spreadWeighting"] = new JsonObject { ["primary"] = "TIME_WEIGHTED_1MIN_LAST_QUOTE", ["secondary"] = "EVENT_WEIGHTED_TICK_HISTOGRAM", ["barOnlySource"] = "M5_EDGE_SAMPLE" },
            ["provenance"] = new JsonObject
            {
                ["data"] = dataProv.DeepClone(), ["code"] = code, ["parity"] = parity.DeepClone(),
                ["coreSources"] = new JsonObject
                {
                    ["barRule"] = "src/Mxm.Core/NativeTickBarAggregator.cs",
                    ["gapFloor"] = AssetClassGapFloorReadOnly.SourceFile + ":" + AssetClassGapFloorReadOnly.SourceLinesDefaults,
                    ["gapFloorClassifier"] = AssetClassGapFloorReadOnly.SourceFile + ":" + AssetClassGapFloorReadOnly.SourceLinesClassifier,
                    ["worstCaseLoss"] = "src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs:478-523",
                    ["commission"] = "src/Mxm.Core/NativeBrokerContractCosts.cs:Quote/QuoteCurrentAlgo",
                    ["swap"] = "src/Mxm.Core/NativeBrokerContractCosts.cs:391",
                    ["fxTwoHop"] = "src/Mxm.Core/CleanSlate/ContractTermsAuthority.cs:277-335",
                    ["adverseSlippage"] = "src/Mxm.Core/CleanSlate/ContractTermsAuthority.cs:187-188",
                    ["spreadFilter"] = "src/Mxm.Core/CleanSlate/CausalUnitEconomicsAdapter.cs:379-413",
                    ["minLotLimits"] = "src/Mxm.Core/CleanSlate/NativeExecutiveAuthority.cs:20-21",
                    ["tierConversion"] = CloudTierConversion.Source,
                },
                ["declaredDivergences"] = Arr(DeclaredDivergences.Select(x => (JsonNode?)JsonValue.Create(x))),
            },
            ["symbols"] = symJ, ["records"] = records, ["correlation"] = corr, ["correlationAllSymbols"] = corrAll,
            ["gapsToFill"] = Arr(gapsToFill.Select(x => (JsonNode?)x)),
        };
    }

    public static JsonNode? RhoCell(int n, double rho) => n == 0 ? null : n < MinPairN ? JsonValue.Create("SUPPRESSED_LOW_N") : Num(rho);

    private static JsonObject CorrelationBlock(string[] names, Dictionary<string, SymAnalysis> analyses, string universe)
    {
        var corr = new JsonObject { ["universe"] = universe, ["minPairN"] = MinPairN };
        foreach (var h in new[] { 2, 3, 5 })
        {
            var n = names.Length;
            var maps = names.Select(nm => Enumerable.Range(0, 5).Select(p => analyses[nm].Wins[h].Where(w => p == 0 || Pq(w.EndMs - 1) == p).ToDictionary(w => w.OpenMs, w => w.Rmid)).ToArray()).ToArray();
            var rho = new double[5, n, n]; var np = new int[5, n, n];
            for (var p = 0; p < 5; p++)
                for (var i = 0; i < n; i++)
                    for (var j = i; j < n; j++)
                    {
                        var a = new List<double>(); var b = new List<double>();
                        foreach (var kv in maps[i][p]) if (maps[j][p].TryGetValue(kv.Key, out var y)) { a.Add(kv.Value); b.Add(y); }
                        var r = PairRho(a, b);
                        rho[p, i, j] = rho[p, j, i] = r; np[p, i, j] = np[p, j, i] = a.Count;
                    }
            var byP = new JsonObject();
            for (var p = 0; p < 5; p++)
            {
                var pp = p;
                byP[PeriodKeys[p]] = new JsonObject
                {
                    ["rho"] = Arr(Enumerable.Range(0, n).Select(i => (JsonNode?)Arr(Enumerable.Range(0, n).Select(j => RhoCell(np[pp, i, j], rho[pp, i, j]))))),
                    ["n"] = Arr(Enumerable.Range(0, n).Select(i => (JsonNode?)Arr(Enumerable.Range(0, n).Select(j => (JsonNode?)JsonValue.Create(np[pp, i, j]))))),
                };
            }
            JsonArray Across(Func<List<double>, double> f) => Arr(Enumerable.Range(0, n).Select(i => (JsonNode?)Arr(Enumerable.Range(0, n).Select(j =>
            {
                var v = Enumerable.Range(1, 4).Select(p => rho[p, i, j]).Where(double.IsFinite).ToList();
                return v.Count == 0 ? null : Num(f(v));
            }))));
            corr[HKeys[h]] = new JsonObject
            {
                ["symbols"] = Arr(names.Select(x => (JsonNode?)JsonValue.Create(x))),
                ["passesMinLot"] = new JsonObject(names.Select(nm => KeyValuePair.Create(nm, (JsonNode?)new JsonObject { ["default"] = analyses[nm].PassDefault, ["expC1"] = analyses[nm].PassExpC1 }))),
                ["byPeriod"] = byP,
                ["acrossQuarters"] = new JsonObject
                {
                    ["mean"] = Across(v => v.Average()), ["sd"] = Across(v => v.Count > 1 ? Math.Sqrt(v.Sum(x => (x - v.Average()) * (x - v.Average())) / (v.Count - 1)) : double.NaN),
                    ["min"] = Across(v => v.Min()), ["max"] = Across(v => v.Max()), ["nQuarters"] = Arr(Enumerable.Range(0, n).Select(i => (JsonNode?)Arr(Enumerable.Range(0, n).Select(j => (JsonNode?)JsonValue.Create(Enumerable.Range(1, 4).Count(p => double.IsFinite(rho[p, i, j]))))))),
                },
                ["minPairN"] = MinPairN,
            };
        }
        return corr;
    }

    public static readonly string[] DeclaredDivergences =
    {
        "CLOUD_BARS_ARE_BROKER_BID_TRENDBARS_R0_USES_BID_ASK_TICK_BARS",
        "TIER_CONVERSION_REPLICA_CLOUD_SOURCE_TEXT_PINNED_NOT_EXECUTED_CALGO",
        "LEVERAGE_TIERS_NOT_COLLECTED_LINEAR_MARGIN_D13",
        "CORRELATION_MIN_PAIR_N_200_PRIMARY_MIN_LOT_UNIVERSE_ALL_SYMBOLS_SECONDARY",
        "SLIPPAGE_COSTRT_0_5BPS_PER_SIDE_WCL_USES_CORE_ADVERSE_SLIPPAGE",
        "TIME_WEIGHTED_SPREAD_STALE_QUOTE_60MIN_NOT_SAMPLED",
        "EVENT_WEIGHTED_SPREAD_LOG_HISTOGRAM_0_5PCT_ALL_PERIOD_ONLY",
        "PASSES_MIN_LOT_SYMBOL_LEVEL_H1_1SIGMA",
        "FX_QUARTERLY_REFERENCE_MID_NOT_CAUSAL_BID_ASK",
        "TERMS_D13_CURRENT_CAPTURE_PROJECTED_BACKWARD",
        "SESSION_SCHEDULE_D15_NOT_APPLIED_WEEKLY_BLOCKS_OBSERVED_ONLY",
        "EXPECTED_BLOCKS_D15_NOT_IMPLEMENTED",
        "DD_BLOCAJ_CORE_A2_FROM_CORE_CONSTANTS_MINIMUMLOTFEASIBILITY_50_53",
        "MIN_LOT_FEASIBILITY_CHECK_EQUIVALENT_PASSES_MIN_LOT_EXPC1_EMPTY_BOOK",
        "GAP_LOW_N_WCL_BASIS_MAX_OBSERVED_CLASS_FLOOR_RAW_MAX_UNPUBLISHED",
        "WCL_CORE_EFFECTIVE_GAP_FLOOR_IDEMPOTENT_OVER_MAX_P99_FLOOR",
        "BAR_DIVERGENCE_LEVEL1_VENDORED_CTRADER_REFERENCE_FA251739_ON_CORE_PORT_BARS",
        "BAR_DIVERGENCE_CLOUD_LIVE_QUOTE_FALLBACK_EXCLUDED",
    };

    private JsonObject Rules() => new()
    {
        ["returns"] = "LOG_NON_OVERLAPPING_CONSECUTIVE_EXISTING_UTC_GRID_BARS", ["d1AnchorUtc"] = "00:00", ["h8AnchorsUtc"] = "00/08/16",
        ["closureExclusion"] = "M5_SILENCE_GT_MAX_2H_1H_IN_WINDOW_SPAN", ["sessionsUtc"] = new JsonObject
        { ["ASIA"] = "[0,7)", ["LONDON"] = "[7,12)", ["OVERLAP"] = "[12,16)", ["NY"] = "[16,21)", ["ROLLOVER"] = "[21,24)" },
        ["quantiles"] = "HF7", ["minCellN"] = MinCellN, ["minPairN"] = MinPairN, ["staleQuoteMinutes"] = 60,
        ["slippageBpsPerSide"] = Num(SlipBpsPerSide), ["gapSilenceMinHours"] = 1, ["gapThresholdsPct"] = Arr(GapThr.Select(x => Num(x))),
        ["stopSigmaMultiples"] = Arr(StopMult.Select(x => Num(x))), ["lotMultiples"] = Arr(LotMult.Select(x => (JsonNode?)JsonValue.Create(x))),
        ["marginPctOf300"] = Arr(MarginPcts.Select(x => (JsonNode?)JsonValue.Create(x))), ["capitalEur"] = Num(Cap),
        ["passesMinLot"] = new JsonObject
        {
            ["default"] = new JsonObject { ["maxMarginEur"] = Num(DefaultMaxMargin), ["maxWclEur"] = Num(DefaultMaxWcl) },
            ["expC1"] = new JsonObject { ["maxWclEur"] = Num(ExpC1MaxWcl), ["maxMarginEur"] = Num(ExpC1MaxMargin) },
        },
        ["ddEffFloorFractions"] = Arr(new[] { 0.72, 0.701 }.Select(x => Num(x))),
        ["oosBoundaryUtcMs"] = DevUntilMs,
    };

    public static string FileSha(string path) => string.IsNullOrEmpty(path) || !File.Exists(path) ? "" : Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}

internal static class R0Runner
{
    /// <summary>Test/fixture entry: same ingestion and emitter as the job, ticks only (no bar-only symbols, no aggregates).</summary>
    public static void EmitDivergenceOnly(string tickFile, string[] tickSyms, long from, long to, string termsPath, string outDir)
    {
        var eng = new R0Engine(from, to, 0.5m);
        var states = tickSyms.Select(s => eng.AddSymbol(s, "TICKS")).ToArray();
        TickReader.Read(tickFile, tickSyms.Length, (at, o, side, px) => eng.OnTick(states[o], at, side, px));
        eng.FinishIngestion();
        DivergenceEmitter.Write(eng, TermsLoader.Load(termsPath, eng.From), outDir);
    }

    public static void RunFromPlanFile(string planPath, string outPath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(planPath));
        var root = doc.RootElement;
        if (root.GetProperty("schema").GetString() != "mxm.r0.plan.v1") throw new R0Failure("R0_PLAN_SCHEMA_UNKNOWN");
        var eng = new R0Engine(root.GetProperty("fromMs").GetInt64(), root.GetProperty("toMs").GetInt64(),
            decimal.Parse(root.GetProperty("slippageBpsPerSide").GetString()!, CultureInfo.InvariantCulture));
        var tickSyms = root.GetProperty("tickSymbols").EnumerateArray().Select(x => x.GetString()!).ToArray();
        string? tickFile = root.TryGetProperty("tickFile", out var tf) && tf.ValueKind == JsonValueKind.String ? tf.GetString() : null;
        var states = tickSyms.Select(s => eng.AddSymbol(s, "TICKS")).ToArray();
        if (tickFile is not null) TickReader.Read(tickFile, tickSyms.Length, (at, o, side, px) => eng.OnTick(states[o], at, side, px));
        else if (tickSyms.Length > 0) throw new R0Failure("R0_TICK_FILE_MISSING");
        foreach (var bs in root.GetProperty("barSources").EnumerateArray())
            LoadM5Csv(eng, eng.AddSymbol(bs.GetProperty("symbol").GetString()!, "M5_EDGE_SAMPLE"), bs.GetProperty("m5Csv").GetString()!);
        eng.FinishIngestion();
        var terms = TermsLoader.Load(root.GetProperty("terms").GetString()!, eng.From);
        if (root.TryGetProperty("divergenceDir", out var dd) && dd.ValueKind == JsonValueKind.String)
            DivergenceEmitter.Write(eng, terms, dd.GetString()!);
        var parity = JsonNode.Parse(root.GetProperty("parity").GetRawText())!.AsObject();
        var exotic = new HashSet<string>(root.GetProperty("exoticExcluded").EnumerateArray().Select(x => x.GetString()!), StringComparer.Ordinal);
        var outJ = eng.Build(terms, parity["status"]!.GetValue<string>(), parity,
            JsonNode.Parse(root.GetProperty("dataProvenance").GetRawText())!.AsObject(),
            JsonNode.Parse(root.GetProperty("codeProvenance").GetRawText())!.AsObject(), exotic);
        var tmp = outPath + ".tmp";
        File.WriteAllText(tmp, outJ.ToJsonString(new JsonSerializerOptions { WriteIndented = false }), new UTF8Encoding(false));
        File.Move(tmp, outPath, true);
    }

    public static void LoadM5Csv(R0Engine eng, SymState s, string path)
    {
        using var r = new StreamReader(path);
        var header = r.ReadLine() ?? throw new R0Failure("R0_BAR_CSV_EMPTY");
        var h = header.Trim().Split(',');
        string[] need = { "open_ms", "bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c" };
        if (h.Length < 9 || !need.SequenceEqual(h.Take(9))) throw new R0Failure("R0_BAR_CSV_HEADER");
        var hasTicks = h.Length >= 11 && h[9] == "bid_ticks" && h[10] == "ask_ticks";
        string? line;
        while ((line = r.ReadLine()) is not null)
        {
            if (line.Length == 0) continue;
            var f = line.TrimEnd('\r').Split(',');
            if (f.Length < 9) throw new R0Failure("R0_BAR_CSV_ROW");
            long P(int i)
            {
                try { return NativeTickBarAggregator.ParseScaled(f[i]); }
                catch (ArgumentException) { throw new R0Failure("R0_BAR_PRICE_SCALE_OR_PARSE"); }
            }
            var open = long.Parse(f[0], CultureInfo.InvariantCulture);
            long bn = 1, an = 1;
            if (hasTicks && f.Length >= 11) { bn = Math.Max(1, long.Parse(f[9], CultureInfo.InvariantCulture)); an = Math.Max(1, long.Parse(f[10], CultureInfo.InvariantCulture)); }
            eng.OnM5Bar(s, open, P(1), P(2), P(3), P(4), P(5), P(6), P(7), P(8), bn, an);
        }
    }
}
