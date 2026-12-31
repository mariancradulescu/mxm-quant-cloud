using System.Globalization;

namespace Mxm.E513Replay;

public static class Analysis
{
    public static readonly string[] PlaceboPrimary = { "P20661", "P20876", "P21010", "P21277", "P21672", "P21998" };
    public static readonly string[] FxCases = { "P19951", "P20296", "P20365", "P22188" };
    public const decimal GapDenominator = 59.371967m;
    public const decimal RejectSum = 29.685984m;
    public const decimal RefGross = 17.025785m, RefCosts = 9.758737m, RefSwap = 0m, RefNet = 7.267048m;

    public static string Short(string id) => id.Contains('-') ? id[(id.LastIndexOf('-') + 1)..] : id;

    static decimal Identity(Money m) => m.Gross - m.Spread - m.Commissions - m.Slippage - m.Conversion + m.Swap - m.Net;

    static object MoneyOut(Money m) => new
    {
        brut = m.Gross, spread = m.Spread, comision = m.Commissions, slippage = m.Slippage,
        conversie = m.Conversion, costuri = m.Costs, swap = m.Swap, net = m.Net,
    };

    static (double lo, double hi) Percentile(List<double> xs)
    {
        xs.Sort();
        int n = xs.Count;
        int lo = (int)Math.Floor(0.025 * (n - 1));
        int hi = (int)Math.Ceiling(0.975 * (n - 1));
        return (xs[lo], xs[hi]);
    }

    // Bootstrap pe cicluri: suma reesantionata. Seed fix.
    public static (double lo, double hi) BootCycles(double[] d)
    {
        var rng = new Random(Program.Seed);
        var sums = new List<double>(Program.BootN);
        for (int b = 0; b < Program.BootN; b++)
        {
            double s = 0;
            for (int i = 0; i < d.Length; i++) s += d[rng.Next(d.Length)];
            sums.Add(s);
        }
        return Percentile(sums);
    }

    // Bootstrap pe clustere: se reesantioneaza clusterele (ora cererii), cu toate ciclurile lor.
    public static (double lo, double hi) BootClusters(double[] d, long[] cluster)
    {
        var groups = d.Select((v, i) => (v, c: cluster[i])).GroupBy(x => x.c).Select(g => g.Sum(x => x.v)).ToArray();
        var rng = new Random(Program.Seed);
        var sums = new List<double>(Program.BootN);
        for (int b = 0; b < Program.BootN; b++)
        {
            double s = 0;
            for (int i = 0; i < groups.Length; i++) s += groups[rng.Next(groups.Length)];
            sums.Add(s);
        }
        return Percentile(sums);
    }

    public static Dictionary<string, object?> Run(Input input, bool expectRealCohort = true)
    {
        var invalid = new List<string>();
        var cycles = input.Cycles;
        if (input.Schema != "mxm.e513.replay-input.v1") invalid.Add("SCHEMA " + input.Schema);
        if (expectRealCohort && cycles.Count != 41) invalid.Add($"COHORT_SIZE {cycles.Count}");
        if (cycles.Select(c => c.Id).Distinct().Count() != cycles.Count) invalid.Add("DUPLICATE_ID");

        var rows = new List<Dictionary<string, object?>>();
        decimal maxManagedId = 0m, maxScenId = 0m, maxProdId = 0m;
        foreach (var c in cycles)
        {
            if (c.OpenedAt >= Program.CutoffMs || c.ClosedAt >= Program.CutoffMs || c.AuthorityEnd >= Program.CutoffMs
                || c.Quotes.Any(q => q.At >= Program.CutoffMs) || c.M15.Any(b => b.CloseAt >= Program.CutoffMs) || c.H1.Any(b => b.CloseAt >= Program.CutoffMs))
                invalid.Add("OOS_CUTOFF " + c.Id);
            if (expectRealCohort && c.OpenedAt >= Program.CohortCutMs) invalid.Add("OUTSIDE_COHORT " + c.Id);
            if (c.Side is not (1 or -1) || c.Units <= 0m) invalid.Add("OPERANDS " + c.Id);
            decimal fragUnits = c.ManagedFragments.Sum(f => f.Units);
            // volumul total inchis (toate fragmentele) trebuie sa fie egal cu volumul la fill
            if (Math.Abs(fragUnits - c.Units) > 0.000000001m) invalid.Add($"VOLUME {c.Id} fragments={fragUnits} fill={c.Units}");

            var managed = Engine.Managed(c);
            maxManagedId = Math.Max(maxManagedId, Engine.ManagedIdentityResidual(c));
            var scen = Engine.Scenario(c);
            var scenTf = Engine.Scenario(c, targetFirst: true);
            var prod = Engine.ProductionLike(c);
            int swapMin = input.SwapTimeUtcMinute ?? Engine.DefaultSwapTimeUtcMinute;
            bool swapUnres = scen.ExitAt is long sx && Engine.CrossesRollover(c.ClosedAt, sx, swapMin);
            bool swapUnresTf = scenTf.ExitAt is long tx && Engine.CrossesRollover(c.ClosedAt, tx, swapMin);
            bool swapUnresProd = prod.ExitAt is long px && Engine.CrossesRollover(c.ClosedAt, px, swapMin);
            maxScenId = Math.Max(maxScenId, Math.Abs(Identity(scen.Money)));
            maxProdId = Math.Max(maxProdId, Math.Abs(Identity(prod.Money)));
            if (scen.Censored) invalid.Add("SCENARIO_CENSORED " + c.Id + " " + scen.ExitCause);

            string g = Engine.Group(c);
            rows.Add(new Dictionary<string, object?>
            {
                ["id"] = c.Id,
                ["group"] = g,
                ["fxCase"] = FxCases.Contains(Short(c.Id)),
                ["symbol"] = c.Symbol,
                ["side"] = c.Side,
                ["units"] = c.Units,
                ["requestedAt"] = c.RequestedAt,
                ["openedAt"] = c.OpenedAt,
                ["managedClosedAt"] = c.ClosedAt,
                ["authorityEnd"] = c.AuthorityEnd,
                ["terminalReason"] = c.TerminalReason,
                ["forecastRevalEur"] = c.ForecastRevalEur,
                ["managed"] = MoneyOut(managed),
                ["scenario"] = MoneyOut(scen.Money),
                ["scenarioExitCause"] = scen.ExitCause,
                ["scenarioExitAt"] = scen.ExitAt,
                ["delta"] = scen.Money.Net - managed.Net,
                ["deltaSwapNote"] = swapUnres ? "fără swap, SWAP_UNRESOLVED" : "fără swap; intervalul nu trece de rollover",
                ["swapUnresolved"] = swapUnres,
                ["intrabarAmbiguous"] = scen.Ambiguous,
                ["scenarioLevelBid"] = scen.LevelBid,
                ["scenarioTargetFirst"] = MoneyOut(scenTf.Money),
                ["scenarioTargetFirstExitCause"] = scenTf.ExitCause,
                ["scenarioTargetFirstExitAt"] = scenTf.ExitAt,
                ["deltaTargetFirst"] = scenTf.Money.Net - managed.Net,
                ["swapUnresolvedTargetFirst"] = swapUnresTf,
                ["swapUnresolvedProductionLike"] = swapUnresProd,
                ["globalProtectionWouldClose"] = GlobalMark(input, c, scen.ExitAt),
                ["deltaComponents"] = new
                {
                    brut = scen.Money.Gross - managed.Gross, spread = scen.Money.Spread - managed.Spread,
                    comision = scen.Money.Commissions - managed.Commissions, slippage = scen.Money.Slippage - managed.Slippage,
                    conversie = scen.Money.Conversion - managed.Conversion, swap = scen.Money.Swap - managed.Swap,
                },
                ["productionLike"] = MoneyOut(prod.Money),
                ["productionLikeExitCause"] = prod.ExitCause,
                ["productionLikeExitAt"] = prod.ExitAt,
                ["productionLikeEvents"] = prod.Events.Take(200).ToList(),
                ["productionLikeCensored"] = prod.Censored,
                ["deltaProd"] = prod.Money.Net - managed.Net,
                ["gapProd"] = c.ForecastRevalEur - prod.Money.Net,
            });
        }

        decimal D(Dictionary<string, object?> r, string k) => (decimal)r[k]!;
        string G(Dictionary<string, object?> r) => (string)r["group"]!;
        bool In(Dictionary<string, object?> r, params string[] gs) => gs.Contains(G(r));

        var primary = rows.Where(r => In(r, "G_UNK", "G_ECO")).ToList();
        decimal sumDelta = primary.Sum(r => D(r, "delta"));
        decimal gapPrimary = primary.Sum(r => (decimal)r["forecastRevalEur"]! - ManagedNet(r));
        decimal R = gapPrimary != 0m ? sumDelta / gapPrimary : 0m;

        var managedAll = SumMoney(cycles.Select(Engine.Managed));
        bool repro = Math.Abs(managedAll.Gross - RefGross) <= Program.Tol && Math.Abs(managedAll.Costs - RefCosts) <= Program.Tol
            && Math.Abs(managedAll.Swap - RefSwap) <= Program.Tol && Math.Abs(managedAll.Net - RefNet) <= Program.Tol;
        if (expectRealCohort && !repro) invalid.Add("MANAGED_REPRODUCTION");
        if (maxManagedId > Program.Tol) invalid.Add("MANAGED_IDENTITY");
        if (maxScenId > Program.Tol) invalid.Add("SCENARIO_IDENTITY");

        var placebo = rows.Where(r => PlaceboPrimary.Contains(Short((string)r["id"]!))).ToList();
        bool placeboOk = placebo.Count == PlaceboPrimary.Length
            && placebo.All(r => Math.Abs(D(r, "delta")) <= 0.01m)
            && Math.Abs(placebo.Sum(r => D(r, "delta"))) <= 0.05m;
        if (expectRealCohort && !placeboOk) invalid.Add("PLACEBO");

        double[] dd = primary.Select(r => (double)D(r, "delta")).ToArray();
        long[] cl = primary.Select(r => (long)r["requestedAt"]! / Program.Hour).ToArray();
        var ci = dd.Length > 0 ? BootCycles(dd) : (0, 0);
        var cic = dd.Length > 0 ? BootClusters(dd, cl) : (0, 0);

        string verdict;
        if (invalid.Count > 0) verdict = "NEINTERPRETABIL";
        else if (ci.lo > 0 && sumDelta >= RejectSum) verdict = "H0_RESPINS_IN_FAVOAREA_H1";
        else if (ci.lo > 0 && R > 0m && R < 0.50m) verdict = "CONTRIBUTIE_PARTIALA_H0_NERESPINS";
        else verdict = "H0_NERESPINS";

        object GroupAgg(string name, Func<Dictionary<string, object?>, bool> pred)
        {
            var xs = rows.Where(pred).ToList();
            return new
            {
                group = name, n = xs.Count,
                sumDelta = xs.Sum(r => D(r, "delta")),
                managedNet = xs.Sum(ManagedNet),
                scenarioNet = xs.Sum(r => MoneyNet(r, "scenario")),
                forecast = xs.Sum(r => (decimal)r["forecastRevalEur"]!),
                sumDeltaProd = xs.Sum(r => D(r, "deltaProd")),
                productionLikeNet = xs.Sum(r => MoneyNet(r, "productionLike")),
                gapProd = xs.Sum(r => D(r, "gapProd")),
            };
        }

        var prodPrimary = primary.Select(r => (double)D(r, "deltaProd")).ToArray();
        var prodCi = prodPrimary.Length > 0 ? BootCycles(prodPrimary) : (0, 0);
        var gapProdPrimary = primary.Select(r => (double)D(r, "gapProd")).ToArray();
        var gapProdCi = gapProdPrimary.Length > 0 ? BootCycles(gapProdPrimary) : (0, 0);

        return new Dictionary<string, object?>
        {
            ["schema"] = "mxm.e513.replay-result.v2",
            ["status"] = invalid.Count == 0 ? "OK" : "INVALID",
            ["invalidReasons"] = invalid,
            ["verdictPrimary"] = verdict,
            ["engine"] = "Primitive monetare Mxm.Core (ClosedPriceMoney, EstimateNetOrUnknown, NativeJointPathOpportunity.Resolve). Deciziile gestionate sunt AnnualMonetaryBook research. Niciun verdict KILL.",
            ["primary"] = new
            {
                population = "G_UNK ∪ G_ECO",
                n = primary.Count,
                sumDelta,
                gapForecastMinusManaged = gapPrimary,
                gapDenominatorPrereg = GapDenominator,
                R,
                rejectThresholdSumDelta = RejectSum,
                bootstrapCycles95 = new { lo = ci.lo, hi = ci.hi, seed = Program.Seed, replicates = Program.BootN },
                bootstrapClustersRequestedHour95 = new { lo = cic.lo, hi = cic.hi, clusters = cl.Distinct().Count() },
            },
            ["placebo"] = new
            {
                ids = PlaceboPrimary, n = placebo.Count, pass = placeboOk,
                perId = placebo.Select(r => new { id = r["id"], delta = r["delta"] }),
                sumDelta = placebo.Sum(r => D(r, "delta")),
            },
            ["reconciliation"] = new
            {
                toleranceEur = Program.Tol,
                managedGross = managedAll.Gross, managedCosts = managedAll.Costs, managedSwap = managedAll.Swap, managedNet = managedAll.Net,
                reference = new { brut = RefGross, costuri = RefCosts, swap = RefSwap, net = RefNet },
                managedReproduced = repro,
                maxIdentityResidualManaged = maxManagedId,
                maxIdentityResidualScenario = maxScenId,
                maxIdentityResidualProductionLike = maxProdId,
                productionLikeInterpretable = maxProdId <= Program.Tol,
            },
            ["groups"] = new[]
            {
                GroupAgg("G_UNK", r => G(r) == "G_UNK"),
                GroupAgg("G_UNK_STALE", r => G(r) == "G_UNK" && !(bool)r["fxCase"]!),
                GroupAgg("G_UNK_FX", r => G(r) == "G_UNK" && (bool)r["fxCase"]!),
                GroupAgg("G_ECO", r => G(r) == "G_ECO"),
                GroupAgg("G_TGT", r => G(r) == "G_TGT"),
                GroupAgg("G_PROT", r => G(r) == "G_PROT"),
                GroupAgg("ALL", r => true),
            },
            ["intrabarAmbiguity"] = AmbiguityBlock(rows, primary, gapPrimary),
            ["rollover"] = RolloverBlock(rows, primary, gapPrimary, input),
            ["globalProtection"] = GlobalBlock(rows, primary, gapPrimary, input),
            ["sellFeeInput"] = SellFeeBlock(cycles),
            ["productionLikeSecondaryDescriptive"] = new
            {
                label = ProductionLikeLabel,
                rules = "STOP_LOSS + HORIZON_EXIT + HOLD pe sursa necunoscuta + FLOOR_GUARD doar pe G_PROT; fara gestiune activa",
                note = "Descriptiv. Nu intra in criteriul H0. " + ProductionLikeLabel + ".",
                swapUnresolvedIds = rows.Where(r => (bool)r["swapUnresolvedProductionLike"]!).Select(r => r["id"]).ToList(),
                sumDeltaProdPrimary = primary.Sum(r => D(r, "deltaProd")),
                bootstrapCycles95DeltaProd = new { lo = prodCi.lo, hi = prodCi.hi },
                sumGapProdPrimary = primary.Sum(r => D(r, "gapProd")),
                bootstrapCycles95GapProd = new { lo = gapProdCi.lo, hi = gapProdCi.hi },
            },
            ["perId"] = rows,
        };
    }

    // m5 / A6: telemetrie de input pentru SellFeePerUnit. Absenta campului NU este eroare: fallback ExitFeePerUnit, identic cu Core.
    // "Afectat de latura sell" = ciclul are o executie sell: iesirea unui long sau intrarea unui short (executionSide < 0 in NativeFundedLedger.Fee).
    // Pentru fiecare brat contrafactual se raporteaza cotatia de iesire folosita si daca aceasta poarta SellFeePerUnit.
    static object SellFeeBlock(List<Cycle> cycles)
    {
        var quotes = cycles.SelectMany(c => c.Quotes.Prepend(c.EntryQuote)).ToList();
        int present = quotes.Count(q => q.SellFeePerUnit is not null);
        int negative = quotes.Count(q => q.SellFeePerUnit is < 0m);
        var ids = new List<object>();
        foreach (var c in cycles)
        {
            var scen = Engine.Scenario(c);
            var scenTf = Engine.Scenario(c, targetFirst: true);
            var prod = Engine.ProductionLike(c);
            object ExitInfo(ArmResult a)
            {
                Q? xq = a.ExitAt is long t ? c.Quotes.FirstOrDefault(q => q.At == t) : null;
                return new { exitAt = a.ExitAt, exitCause = a.ExitCause, sellFeePresent = xq?.SellFeePerUnit is not null, sellFeePerUnit = xq?.SellFeePerUnit };
            }
            ids.Add(new
            {
                id = c.Id,
                side = c.Side,
                sellLeg = c.Side > 0 ? "LONG_EXIT" : "SHORT_ENTRY",
                entrySellFeePresent = c.Side < 0 && c.EntryQuote.SellFeePerUnit is not null,
                entrySellFeePerUnit = c.Side < 0 ? c.EntryQuote.SellFeePerUnit : null,
                scenario = c.Side > 0 ? ExitInfo(scen) : null,
                scenarioTargetFirst = c.Side > 0 ? ExitInfo(scenTf) : null,
                productionLike = c.Side > 0 ? ExitInfo(prod) : null,
            });
        }
        return new
        {
            sellFeeInput = present > 0 ? "PRESENT" : "ABSENT",
            status = present > 0 ? "OK" : "SELL_FEE_INPUT_ABSENT (fallback ExitFeePerUnit, identic cu Core)",
            quotesTotal = quotes.Count,
            quotesWithSellFeePresent = present,
            quotesWithNegativeSellFee = negative,
            rule = "NativeFundedLedger.Fee: latura sell (executionSide<0) foloseste SellFeePerUnit ?? ExitFeePerUnit; latura buy foloseste ExitFeePerUnit. Floor-ul ExitFeeFloor se aplica pe ambele laturi. SellFeePerUnit<0 => cotatie invalida.",
            affectedRule = "executii pe latura sell: iesirile long (SCENARIO, SCENARIO target-first, PRODUCTION_LIKE) si intrarile short",
            affectedCount = ids.Count,
            affectedIds = ids,
            note = "Telemetrie de input. Nu modifica NET-ul, verdictul primar sau H0.",
        };
    }

    public const string ProductionLikeLabel = "limită inferioară de fidelitate, nu replică CleanSlate";

    static object AmbiguityBlock(List<Dictionary<string, object?>> rows, List<Dictionary<string, object?>> primary, decimal gap)
    {
        decimal D(Dictionary<string, object?> r, string k) => (decimal)r[k]!;
        var amb = rows.Where(r => (bool)r["intrabarAmbiguous"]!).ToList();
        decimal sf = primary.Sum(r => D(r, "delta"));
        decimal tf = primary.Sum(r => D(r, "deltaTargetFirst"));
        return new
        {
            definition = "STOP si TARGET atinse in aceeasi bara M15 (NativePathExit.Ambiguous)",
            count = amb.Count,
            ids = amb.Select(r => r["id"]).ToList(),
            countPrimary = amb.Count(r => (string)r["group"]! is "G_UNK" or "G_ECO"),
            primaryRule = "STOP_FIRST (conservatoare, intra in H0)",
            sumDeltaStopFirst = sf,
            RStopFirst = gap != 0m ? sf / gap : 0m,
            sensitivity = "TARGET_FIRST, in afara H0",
            sumDeltaTargetFirst = tf,
            RTargetFirst = gap != 0m ? tf / gap : 0m,
        };
    }

    // m4 / A5: protectia globala ar inchide contrafactualul SCENARIO daca exista un eveniment global
    // cu OpenedAt < At <= momentul iesirii SCENARIO (stop-first). Marcaj descriptiv; nu schimba NET-ul si nu intra in H0.
    static object GlobalMark(Input input, Cycle c, long? scenarioExitAt)
    {
        if (input.GlobalProtectionEvents is null)
            return new { status = "GLOBAL_PROTECTION_MARK_UNAVAILABLE", wouldClose = (bool?)null, at = (long?)null, reason = (string?)null, thresholdPct = (decimal?)null, drawdownPct = (decimal?)null };
        if (scenarioExitAt is not long exitAt)
            return new { status = "SCENARIO_EXIT_UNKNOWN", wouldClose = (bool?)null, at = (long?)null, reason = (string?)null, thresholdPct = (decimal?)null, drawdownPct = (decimal?)null };
        var ev = input.GlobalProtectionEvents.Where(e => e.At > c.OpenedAt && e.At <= exitAt).OrderBy(e => e.At).FirstOrDefault();
        return new { status = "OK", wouldClose = (bool?)(ev is not null), at = ev?.At, reason = ev?.Reason, thresholdPct = ev?.ThresholdPct, drawdownPct = ev?.DrawdownPct };
    }

    static bool? MarkOf(Dictionary<string, object?> r)
    {
        var m = r["globalProtectionWouldClose"]!;
        return (bool?)m.GetType().GetProperty("wouldClose")!.GetValue(m);
    }

    static string MarkStatus(Dictionary<string, object?> r)
    {
        var m = r["globalProtectionWouldClose"]!;
        return (string)m.GetType().GetProperty("status")!.GetValue(m)!;
    }

    static object GlobalBlock(List<Dictionary<string, object?>> rows, List<Dictionary<string, object?>> primary, decimal gap, Input input)
    {
        decimal D(Dictionary<string, object?> r, string k) => (decimal)r[k]!;
        const string rule = "eveniment global cu OpenedAt < At <= iesirea SCENARIO stop-first; sensibilitate in afara H0; NET-ul SCENARIO nu este modificat";
        if (input.GlobalProtectionEvents is null)
            return new { status = "GLOBAL_PROTECTION_MARK_UNAVAILABLE", rule,
                required = "Input.GlobalProtectionEvents: lista (posibil goala) de {At: long ms UTC, Reason: string, ThresholdPct: decimal|null, DrawdownPct: decimal|null}, evenimentele de protectie globala de portofoliu (FLOOR_GUARD / protectia DD globala care a inchis G_PROT) din rularea 49748176630, in fereastra cohortei" };
        var marked = rows.Where(r => MarkOf(r) == true).ToList();
        var unknown = rows.Where(r => MarkOf(r) is null).ToList();
        var kept = primary.Where(r => MarkOf(r) != true).ToList();
        decimal withAll = primary.Sum(r => D(r, "delta"));
        decimal without = kept.Sum(r => D(r, "delta"));
        decimal gapKept = kept.Sum(r => (decimal)r["forecastRevalEur"]! - ManagedNet(r));
        return new
        {
            status = unknown.Count == 0 ? "OK" : "PARTIAL_SCENARIO_EXIT_UNKNOWN",
            rule,
            events = input.GlobalProtectionEvents.Count,
            count = marked.Count,
            ids = marked.Select(r => new { id = r["id"], mark = r["globalProtectionWouldClose"] }).ToList(),
            unknownIds = unknown.Select(r => r["id"]).ToList(),
            withMarked = new { n = primary.Count, sumDelta = withAll, R = gap != 0m ? withAll / gap : 0m },
            withoutMarked = new { n = kept.Count, sumDelta = without, R = gapKept != 0m ? without / gapKept : 0m, gapDenominator = gapKept },
        };
    }

    static object RolloverBlock(List<Dictionary<string, object?>> rows, List<Dictionary<string, object?>> primary, decimal gap, Input input)
    {
        decimal D(Dictionary<string, object?> r, string k) => (decimal)r[k]!;
        int minute = input.SwapTimeUtcMinute ?? Engine.DefaultSwapTimeUtcMinute;
        string source = input.SwapTimeUtcMinute is int m
            ? (input.SwapTimeSource ?? "SwapTimeUtcMinute furnizat in replay-input") + $" ({m} minute UTC)"
            : "implicit 22:00 UTC (SwapTimeUtcMinute=1320): docs/CMR1_AUTHENTIC_PUBLIC_RECEIPT_20261111.json L29 si docs/ESD1_AUTHENTIC_PUBLIC_RECEIPT_20261112.json L958 @c2fdf9ff; terms.json din custodie nu a fost citit local";
        var unres = rows.Where(r => (bool)r["swapUnresolved"]!).ToList();
        var kept = primary.Where(r => !(bool)r["swapUnresolved"]!).ToList();
        decimal withAll = primary.Sum(r => D(r, "delta"));
        decimal without = kept.Sum(r => D(r, "delta"));
        decimal gapKept = kept.Sum(r => (decimal)r["forecastRevalEur"]! - ManagedNet(r));
        return new
        {
            rolloverUtc = $"{minute / 60:00}:{minute % 60:00}",
            swapTimeUtcMinute = minute,
            source,
            interval = "(min(inchidere gestionata, iesire contrafactuala), max(...)] ; rollover zilnic, inclusiv weekend (conservator)",
            count = unres.Count,
            ids = unres.Select(r => r["id"]).ToList(),
            note = "Pe ID-urile marcate, delta este raportat ca: fără swap, SWAP_UNRESOLVED",
            withUnresolved = new { n = primary.Count, sumDelta = withAll, R = gap != 0m ? withAll / gap : 0m },
            withoutUnresolved = new { n = kept.Count, sumDelta = without, R = gapKept != 0m ? without / gapKept : 0m, gapDenominator = gapKept },
        };
    }

    static decimal ManagedNet(Dictionary<string, object?> r) => NetOf(r["managed"]!);
    static decimal MoneyNet(Dictionary<string, object?> r, string k) => NetOf(r[k]!);
    static decimal NetOf(object o) => (decimal)o.GetType().GetProperty("net")!.GetValue(o)!;
    static Money SumMoney(IEnumerable<Money> xs) => Engine.Sum(xs);
}
