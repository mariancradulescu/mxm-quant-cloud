// MXM Gate 1 (TEAM_ASSIGNMENT 2026-12-24 17:43): verification of the cBot PreFlowMarketEvidence path on AUTHENTIC custodied
// Dev Bid/Ask ticks (annual 2024-10-01..2025-10-01 custody, 13 symbols). Runs ONLY inside the protected custody workflow
// (mxm-wave2-custody-evaluation.yml, engine gate1_preflow_evidence_verify, no network). Reads the decrypted tick stream
// (<qiBq: unix_ms, symbol ordinal, side 0=bid/1=ask, price*1e5) and writes AGGREGATE counts only (no prices, no ticks).
// Scenario (per symbol, per weekly slot): a long position opened at the authentic ask, an unknown-pre-equity 100 EUR deposit
// 2 h later, close 1 h after the flow at the authentic bid. The verification exercises exactly the cBot code path:
// CleanSlatePreFlowEvidenceFactory (plan -> planner conversion -> tick loads -> BuildEvidence from extracted Bid/Ask points)
// -> PreCashFlowEquityIntervalBuilder ([L, H] vs authentic truth) -> restart (ReconstructFromBrokerLedger, cBot-shaped)
// -> cBot-shaped continuous live session (restart-parity shadow) -> live vs restart decision. Positions/flows are SYNTHETIC
// (no broker account involved); ticks are AUTHENTIC. Not an economic evaluation.
#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;

static class Gate1AuthenticPreFlowVerify
{
    private static readonly string[] Roster = { "AAPL.US", "BTCUSD", "ETHUSD", "EURJPY", "EURUSD", "GBPUSD", "GER40-F",
        "SpotBrent", "SpotCrude", "US500", "USDJPY", "XAGUSD", "XAUUSD" };
    private const long AnnualFrom = 1_727_740_800_000L;   // 2024-10-01T00:00:00Z
    private const long AnnualUntil = 1_759_276_800_000L;  // 2025-10-01T00:00:00Z
    private const long FirstWednesday = 1_727_827_200_000L; // 2024-10-02T00:00:00Z (Wednesday)
    private const long Minute = 60_000L, Hour = 3_600_000L, Week = 7L * 86_400_000L;
    private static readonly long[] SlotHours = { 9L, 15L };
    private const long Tol = CleanSlatePreFlowEvidenceFactory.DefaultClockToleranceMs;

    // Quote assets: FX = last 3 letters; non-FX declared from the Pepperstone contract roster (assumption, reported).
    private static string QuoteOf(string s) => s switch
    {
        "GER40-F" => "EUR",
        "AAPL.US" or "US500" or "SpotBrent" or "SpotCrude" => "USD",
        _ => s.Length == 6 ? s.Substring(3) : "?",
    };

    private sealed record Slot(int Index, long T0)
    {
        public long Tf => T0 + 2 * Hour + 17_000L;
        public long Tc => Tf + Hour;
        public long Tcap => Tc + Minute;
        public long Ts => T0 - 30 * Minute;
        public long WinStart => T0 - 40 * Minute;
        public long WinEnd => Tcap + Minute;
    }

    private struct Pt { public long Ms; public long Bid; public long Ask; }

    // IA5-m1 (2026-12-24 18:58) exit codes: 0 = verified; 2 = live looser than restart (SYNC or OnBar);
    // 3 = NOTHING evaluated (evaluated == 0); 4 = at least one scenario threw; 5 = scenarios evaluated but ZERO OnBar
    // comparisons. Declared choice: individual onBarSkipped_noQuote scenarios (no quote one minute after capture, e.g. market
    // closed) are reported, not failed; a run in which every OnBar comparison was skipped fails (5).
    public const int ExitOk = 0, ExitLiveLooser = 2, ExitNothingEvaluated = 3, ExitScenarioExceptions = 4, ExitNoOnBarComparison = 5;
    // PF51646-m1 (TEAM_DIRECTION 2026-12-24 21:02): the verdict also requires a CORRECT pre-flow interval.
    // 6 = at least one evaluated scenario has the truth OUTSIDE the demonstrated interval; 7 = at least one plan differs from
    // the expected cBot plan (planMismatch); 8 = at least one evaluated scenario has the interval REFUSED by
    // PreCashFlowEquityIntervalBuilder (key "intervalRefused:<refusal>"). Precedence: the existing 2, 3, 4, 5 keep their
    // meaning and are checked first; then 6, 7, 8. Legitimate restart/live HOLDs (restartHolds / liveHolds, e.g.
    // WINDOW_WORST_CASE_DD_AT_OR_ABOVE_OWNER_LIMIT, HISTORICAL_PEAK_COVERAGE_GAP:INTERNAL_BAR_GAP, RESTART_PARITY_HOLD) are
    // decision outcomes, not interval refusals, and never count towards 8.
    public const int ExitTruthOutsideInterval = 6, ExitPlanMismatch = 7, ExitIntervalRefused = 8;
    // PR1284-m1 / PR1284-i1 (TEAM_DIRECTION 2026-12-24 21:52): OWNER 17:35 forbids accepting ANY risk divergence between
    // continuous live operation and restart reconstruction, not only the permissive (looser) one.
    // 9 = live drawdown differs from restart drawdown while both may open (liveDdHigher or liveDdLower > 0);
    // 10 = live is STRICTER than restart on SYNC (liveStricterThanRestart) or OnBar (onBarLiveStricterThanRestart);
    // 11 = classification incomplete (PR1284-i1): evaluated != planExact + planMismatch, or
    //      evaluated != intervalDemonstrated + sum(intervalRefused / intervalRefused:*), or
    //      evaluated != truthInsideInterval + truthOutsideInterval + interval refusals.
    // Precedence: 2, 3, 4, 5, 6, 7, 8 keep their meaning and order; then 9, 10, 11. Legitimate HOLDs taken identically by
    // live and restart are counted as liveEqualsRestartDecision / onBarLiveEqualsRestart, never as Stricter, so they pass.
    public const int ExitDdDivergence = 9, ExitLiveStricter = 10, ExitClassificationIncomplete = 11;

    public static int Run(string ticksGz, string outJson) => Run(ticksGz, outJson, null);

    /// <param name="faultInjector">Self-check hook only (null in the protected workflow): called before each scenario.</param>
    public static int Run(string ticksGz, string outJson, Action<long, string>? faultInjector) => Run(ticksGz, outJson, faultInjector, intrabarRangeObserved: false);

    // IA-1285-M3 (TEAM_DIRECTION_2026-12-24_2337): cBot-shaped adapters (same config the cBot uses: chart H1 bar period and the
    // restart-grade intrabar peak shared by live and restart).
    private static CleanSlateCloudConfig CbotConfig() =>
        CleanSlateCloudConfig.CreateLiveOperational() with { BarPeriodMs = Hour, RestartGradeIntrabarPeak = true };

    /// <param name="intrabarRangeObserved">IA-1285-M3 self-check hook: false (default, protected workflow) = quotes declare no range
    /// (High = Ask, Low = Bid, cBot capture shape); true = quotes carry the real Bid range of the hour ending at the quote instant with
    /// IntrabarRangeObserved = true (cBot MarketData.GetBars shape).</param>
    public static int Run(string ticksGz, string outJson, Action<long, string>? faultInjector, bool intrabarRangeObserved)
    {
        var slots = new List<Slot>();
        for (var w = 0; ; w++)
        {
            var any = false;
            foreach (var h in SlotHours)
            {
                var t0 = FirstWednesday + w * Week + h * Hour;
                var s = new Slot(slots.Count, t0);
                if (s.WinEnd >= AnnualUntil) continue;
                slots.Add(s); any = true;
            }
            if (!any) break;
        }
        var n = Roster.Length;
        var pts = new List<Pt>[slots.Count, n];
        var lastBid = new long[slots.Count, n];
        var lastAsk = new long[slots.Count, n];
        long total = 0, zero = 0, inWindow = 0, outOfOrder = 0, minMs = long.MaxValue, maxMs = long.MinValue;
        var lastMs = new long[slots.Count, n];

        using (var fs = File.OpenRead(ticksGz))
        using (var gz = new GZipStream(fs, CompressionMode.Decompress))
        {
            var buf = new byte[21 * 65536];
            var carry = 0;
            while (true)
            {
                var read = gz.Read(buf, carry, buf.Length - carry);
                if (read <= 0) break;
                var len = carry + read;
                var recs = len / 21;
                for (var i = 0; i < recs; i++)
                {
                    var o = i * 21;
                    var ms = BinaryPrimitives.ReadInt64LittleEndian(buf.AsSpan(o, 8));
                    var ord = BinaryPrimitives.ReadInt32LittleEndian(buf.AsSpan(o + 8, 4));
                    var side = buf[o + 12];
                    var px = BinaryPrimitives.ReadInt64LittleEndian(buf.AsSpan(o + 13, 8));
                    total++;
                    if (ord < 0 || ord >= n || side > 1) throw new InvalidDataException("TICKS_CORRUPT_INVALID_RECORD");
                    if (px <= 0) { zero++; continue; }
                    if (ms < minMs) minMs = ms;
                    if (ms > maxMs) maxMs = ms;
                    var rel = ms - FirstWednesday;
                    if (rel < 0) continue;
                    var wk = rel / Week;
                    foreach (var h in SlotHours)
                    {
                        var idx = (int)(wk * SlotHours.Length + Array.IndexOf(SlotHours, h));
                        if (idx >= slots.Count) continue;
                        var sl = slots[idx];
                        if (ms < sl.WinStart || ms > sl.WinEnd) continue;
                        inWindow++;
                        if (side == 0) lastBid[idx, ord] = px; else lastAsk[idx, ord] = px;
                        if (lastBid[idx, ord] <= 0 || lastAsk[idx, ord] <= 0) continue;
                        var list = pts[idx, ord] ??= new List<Pt>();
                        if (list.Count > 0 && ms < lastMs[idx, ord]) outOfOrder++;
                        if (list.Count > 0 && list[^1].Ms == ms)
                            list[^1] = new Pt { Ms = ms, Bid = lastBid[idx, ord], Ask = lastAsk[idx, ord] };
                        else
                            list.Add(new Pt { Ms = ms, Bid = lastBid[idx, ord], Ask = lastAsk[idx, ord] });
                        lastMs[idx, ord] = ms;
                    }
                }
                carry = len - recs * 21;
                if (carry > 0) Buffer.BlockCopy(buf, recs * 21, buf, 0, carry);
            }
            if (carry != 0) throw new InvalidDataException("TICKS_CORRUPT_TRAILING_PARTIAL_RECORD");
        }
        for (var i = 0; i < slots.Count; i++)
            for (var j = 0; j < n; j++)
                pts[i, j]?.Sort(static (a, b) => a.Ms.CompareTo(b.Ms));

        var perSymbol = new SortedDictionary<string, Dictionary<string, long>>(StringComparer.Ordinal);
        var reasons = new SortedDictionary<string, long>(StringComparer.Ordinal);
        var widths = new List<decimal>();
        var truthMisses = new List<decimal>();
        void Inc(string sym, string key) { var d = perSymbol.TryGetValue(sym, out var x) ? x : perSymbol[sym] = new(StringComparer.Ordinal); d[key] = d.TryGetValue(key, out var v) ? v + 1 : 1; }

        for (var si = 0; si < slots.Count; si++)
        {
            var sl = slots[si];
            for (var j = 0; j < n; j++)
            {
                var sym = Roster[j];
                try
                {
                    faultInjector?.Invoke(sl.T0, sym);
                    var outcome = RunScenario(sl, sym, (s) => { var k = Array.IndexOf(Roster, s); return k < 0 ? null : pts[si, k]; }, intrabarRangeObserved);
                    Inc(sym, "scenarios");
                    foreach (var key in outcome.Keys) Inc(sym, key);
                    if (outcome.Reason is not null) reasons[outcome.Reason] = reasons.TryGetValue(outcome.Reason, out var rv) ? rv + 1 : 1;
                    if (outcome.Width.HasValue) widths.Add(outcome.Width.Value);
                    if (outcome.TruthMissEur.HasValue) truthMisses.Add(outcome.TruthMissEur.Value);
                }
                catch (Exception ex)
                {
                    Inc(sym, "scenarios");
                    Inc(sym, "EXCEPTION:" + ex.GetType().Name);
                }
            }
        }

        decimal? Q(List<decimal> l, double q) { if (l.Count == 0) return null; var o = l.OrderBy(x => x).ToList(); return o[(int)Math.Min(o.Count - 1, Math.Floor(q * o.Count))]; }
        var totals = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var d in perSymbol.Values) foreach (var kv in d) totals[kv.Key] = (totals.TryGetValue(kv.Key, out var t) ? t : 0) + kv.Value;
        var result = new Dictionary<string, object?>
        {
            ["schema"] = "mxm.gate1.preflow-authentic-verify.v1",
            ["dataLabel"] = "AUTHENTIC_DEV_CUSTODY_TICKS_2024-10-01..2025-10-01 (positions/flows synthetic; no economic qualification)",
            ["economicStatus"] = "UNDEMONSTRATED",
            ["tickRecords"] = total, ["zeroPriceRecords"] = zero, ["recordsInScenarioWindows"] = inWindow, ["outOfOrderPoints"] = outOfOrder,
            ["firstTickUtc"] = minMs == long.MaxValue ? null : DateTimeOffset.FromUnixTimeMilliseconds(minMs).ToString("O"),
            ["lastTickUtc"] = maxMs == long.MinValue ? null : DateTimeOffset.FromUnixTimeMilliseconds(maxMs).ToString("O"),
            ["slots"] = slots.Count, ["slotHoursUtc"] = SlotHours, ["clockToleranceMs"] = Tol,
            ["quoteAssetAssumption"] = "FX: last 3 letters; GER40-F=EUR; AAPL.US/US500/SpotBrent/SpotCrude=USD",
            ["totals"] = totals, ["perSymbol"] = perSymbol, ["restartRefusalReasons"] = reasons,
            ["intervalWidthEur"] = new { count = widths.Count, p50 = Q(widths, 0.5), p90 = Q(widths, 0.9), max = widths.Count == 0 ? (decimal?)null : widths.Max() },
            ["truthOutsideIntervalEur"] = new { count = truthMisses.Count, max = truthMisses.Count == 0 ? (decimal?)null : truthMisses.Max() },
        };
        long Tot(string k) => totals.TryGetValue(k, out var v) ? v : 0;
        var exceptions = totals.Where(kv => kv.Key.StartsWith("EXCEPTION:", StringComparison.Ordinal)).Sum(kv => kv.Value);
        var onBarCompared = Tot("onBarLiveEqualsRestart") + Tot("onBarLiveLooserThanRestart") + Tot("onBarLiveStricterThanRestart");
        var intervalRefused = totals.Where(kv => kv.Key == "intervalRefused" || kv.Key.StartsWith("intervalRefused:", StringComparison.Ordinal)).Sum(kv => kv.Value);
        var exit = DecideExit(totals);
        result["intervalRefused"] = intervalRefused;
        result["failClosedCounters"] = new SortedDictionary<string, long>(StringComparer.Ordinal)
        {
            ["truthOutsideInterval"] = Tot("truthOutsideInterval"),
            ["planMismatch"] = Tot("planMismatch"),
            ["intervalRefused"] = intervalRefused,
            ["liveDdHigher"] = Tot("liveDdHigher"),
            ["liveDdLower"] = Tot("liveDdLower"),
            ["liveStricterThanRestart"] = Tot("liveStricterThanRestart"),
            ["onBarLiveStricterThanRestart"] = Tot("onBarLiveStricterThanRestart"),
        };
        result["classificationComplete"] = ClassificationComplete(totals);
        result["informationalCounters"] = new SortedDictionary<string, long>(StringComparer.Ordinal)
        {
            ["liveFirstExtractionDoesNotSpanFlow_reextract"] = Tot("liveFirstExtractionDoesNotSpanFlow_reextract"),
        };
        result["scenarioExceptions"] = exceptions;
        result["onBarComparisons"] = onBarCompared;
        result["onBarSkippedNoQuote"] = Tot("onBarSkipped_noQuote");
        result["exitCode"] = exit;
        result["verdict"] = exit switch
        {
            ExitOk => "VERIFIED_NO_LIVE_LOOSER_THAN_RESTART",
            ExitLiveLooser => "FAILED_LIVE_LOOSER_THAN_RESTART",
            ExitNothingEvaluated => "FAILED_NOTHING_EVALUATED",
            ExitScenarioExceptions => "FAILED_SCENARIO_EXCEPTIONS",
            ExitNoOnBarComparison => "FAILED_NO_ONBAR_COMPARISON",
            ExitTruthOutsideInterval => "FAILED_TRUTH_OUTSIDE_INTERVAL",
            ExitPlanMismatch => "FAILED_PLAN_MISMATCH",
            ExitIntervalRefused => "FAILED_INTERVAL_REFUSED",
            ExitDdDivergence => "FAILED_LIVE_RESTART_DD_DIVERGENCE",
            ExitLiveStricter => "FAILED_LIVE_STRICTER_THAN_RESTART",
            ExitClassificationIncomplete => "FAILED_CLASSIFICATION_INCOMPLETE",
            _ => "FAILED_UNKNOWN_EXIT",
        };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outJson))!);
        File.WriteAllText(outJson, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("GATE1_PREFLOW_AUTHENTIC " + JsonSerializer.Serialize(totals));
        Console.WriteLine("GATE1_PREFLOW_AUTHENTIC_VERDICT " + result["verdict"] + " exit=" + exit);
        return exit;
    }

    /// <summary>PF51646-m1: pure exit rule over the aggregate totals (also used to re-evaluate recorded aggregate artifacts).</summary>
    public static int DecideExit(IReadOnlyDictionary<string, long> totals)
    {
        long Tot(string k) => totals.TryGetValue(k, out var v) ? v : 0;
        var exceptions = totals.Where(kv => kv.Key.StartsWith("EXCEPTION:", StringComparison.Ordinal)).Sum(kv => kv.Value);
        var intervalRefused = totals.Where(kv => kv.Key == "intervalRefused" || kv.Key.StartsWith("intervalRefused:", StringComparison.Ordinal)).Sum(kv => kv.Value);
        var onBarCompared = Tot("onBarLiveEqualsRestart") + Tot("onBarLiveLooserThanRestart") + Tot("onBarLiveStricterThanRestart");
        var looserAll = Tot("liveLooserThanRestart") + Tot("onBarLiveLooserThanRestart");
        return looserAll > 0 ? ExitLiveLooser
            : Tot("evaluated") == 0 ? ExitNothingEvaluated
            : exceptions > 0 ? ExitScenarioExceptions
            : onBarCompared == 0 ? ExitNoOnBarComparison
            : Tot("truthOutsideInterval") > 0 ? ExitTruthOutsideInterval
            : Tot("planMismatch") > 0 ? ExitPlanMismatch
            : intervalRefused > 0 ? ExitIntervalRefused
            : Tot("liveDdHigher") + Tot("liveDdLower") > 0 ? ExitDdDivergence
            : Tot("liveStricterThanRestart") + Tot("onBarLiveStricterThanRestart") > 0 ? ExitLiveStricter
            : !ClassificationComplete(totals) ? ExitClassificationIncomplete
            : ExitOk;
    }

    /// <summary>
    /// PR1284-i1: every EVALUATED scenario emits exactly one plan key (planExact | planMismatch) and exactly one interval key
    /// (intervalDemonstrated | intervalRefused:&lt;refusals&gt;); a demonstrated interval then emits exactly one truth key
    /// (truthInsideInterval | truthOutsideInterval). Skipped scenarios (skip_NO_MARKET_IN_SLOT, skip_NO_SINGLE_HOP_EUR_CONVERSION)
    /// are never "evaluated" and emit none of these keys; a scenario that throws is counted only as EXCEPTION:* (exit 4).
    /// </summary>
    public static bool ClassificationComplete(IReadOnlyDictionary<string, long> totals)
    {
        long Tot(string k) => totals.TryGetValue(k, out var v) ? v : 0;
        var evaluated = Tot("evaluated");
        var refused = totals.Where(kv => kv.Key == "intervalRefused" || kv.Key.StartsWith("intervalRefused:", StringComparison.Ordinal)).Sum(kv => kv.Value);
        return evaluated == Tot("planExact") + Tot("planMismatch")
            && evaluated == Tot("intervalDemonstrated") + refused
            && evaluated == Tot("truthInsideInterval") + Tot("truthOutsideInterval") + refused;
    }

    private sealed class Outcome
    {
        public readonly List<string> Keys = new();
        public string? Reason;
        public decimal? Width;
        public decimal? TruthMissEur;
    }

    private static Pt? At(List<Pt>? l, long t, long maxAgeMs)
    {
        if (l is null || l.Count == 0) return null;
        int lo = 0, hi = l.Count - 1, best = -1;
        while (lo <= hi) { var m = (lo + hi) / 2; if (l[m].Ms <= t) { best = m; lo = m + 1; } else hi = m - 1; }
        if (best < 0 || t - l[best].Ms > maxAgeMs) return null;
        return l[best];
    }

    private static decimal P(long px) => px / 100_000m;

    private static Outcome RunScenario(Slot sl, string sym, Func<string, List<Pt>?> ticksOf, bool intrabarRangeObserved)
    {
        var o = new Outcome();
        var symTicks = ticksOf(sym);
        var plans = CleanSlateSymbolHistoryPlanner.PlanWindows(new List<(string, long)> { (sym, sl.T0) }, s => Array.IndexOf(Roster, s) >= 0 ? QuoteOf(s) : null,
            s => Array.IndexOf(Roster, s) >= 0, "EUR");
        var conv = CleanSlatePreFlowEvidenceFactory.BuildConversions(plans, new[] { sym });
        if (!conv.TryGetValue(sym, out var c)) { o.Keys.Add("skip_NO_SINGLE_HOP_EUR_CONVERSION"); return o; }
        var fxTicks = c.FxSymbol is null ? null : ticksOf(c.FxSymbol);
        decimal? EurPerQuote(long t)
        {
            if (c.Kind == PreFlowConversionKind.QuoteIsEur) return 1m;
            var f = At(fxTicks, t, 10 * Minute);
            if (f is null) return null;
            var mid = (P(f.Value.Bid) + P(f.Value.Ask)) / 2m;
            return c.Kind == PreFlowConversionKind.InverseEurQuote ? 1m / mid : mid;
        }
        var entry = At(symTicks, sl.T0, 10 * Minute);
        var close = At(symTicks, sl.Tc, 10 * Minute);
        var atFlow = At(symTicks, sl.Tf, 10 * Minute);
        var e0 = EurPerQuote(sl.T0); var ec = EurPerQuote(sl.Tc); var ef = EurPerQuote(sl.Tf);
        if (entry is null || close is null || atFlow is null || e0 is null || ec is null || ef is null) { o.Keys.Add("skip_NO_MARKET_IN_SLOT"); return o; }
        o.Keys.Add("evaluated");
        var entryAsk = P(entry.Value.Ask);
        var units = Math.Max(0.01m, Math.Round(3000m / (entryAsk * e0.Value), 2));
        var net = Math.Round((P(close.Value.Bid) - entryAsk) * units * ec.Value, 2);
        var truth = 300m + (P(atFlow.Value.Bid) - entryAsk) * units * ef.Value;
        var cf = new CloudBrokerCashFlowRaw(10L, sl.Tf, "Deposit", 100m, BalanceAfterEur: 400m);
        var deal = new CloudBrokerDealRaw(1L, sl.Tc, sym, net, BalanceAfterEur: 400m + net, EntryTimeUtcMs: sl.T0, EntryPrice: entryAsk,
            ClosingPrice: P(close.Value.Bid), Direction: 1, VolumeUnits: units, CommissionsEur: 0m, SwapEur: 0m);
        var bal = 400m + net;
        var ledger = new CloudBrokerLedgerSnapshot("auth-dev", "EUR", sl.Tcap, bal, bal, 0m, bal, new[] { cf }, new[] { deal }, Array.Empty<CloudBrokerOpenPositionRaw>());

        // cBot extraction emulation: the loader returns every recorded tick from the required instant back-filled until a tick
        // at/before it exists, up to the extraction moment. Here the history window starts 40 min before entry.
        PreFlowMarketEvidence Extract(CloudBrokerLedgerSnapshot l, long upTo)
        {
            var traded = CleanSlatePreFlowEvidenceFactory.PlanTradedSymbolWindows(l);
            var loads = CleanSlatePreFlowEvidenceFactory.PlanTickLoads(traded, conv);
            var ex = new Dictionary<string, (IReadOnlyList<HistoricalTickPoint> Ticks, bool IsTruncated)>(StringComparer.Ordinal);
            foreach (var kv in loads)
            {
                var src = ticksOf(kv.Key);
                var list = new List<HistoricalTickPoint>();
                if (src is not null) foreach (var p in src) if (p.Ms <= upTo) list.Add(new HistoricalTickPoint(p.Ms, P(p.Bid), P(p.Ask)));
                var truncated = list.Count == 0 || list[0].TimestampUtcMs > kv.Value;
                ex[kv.Key] = (list, truncated);
            }
            return CleanSlatePreFlowEvidenceFactory.BuildEvidence(ex, conv);
        }
        IReadOnlyDictionary<string, HistoricalSymbolCoverage> Coverage(long upTo)
        {
            var d = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal);
            var syms = new List<string> { sym };
            if (c.FxSymbol is not null && c.FxSymbol != sym) syms.Add(c.FxSymbol);
            foreach (var s in syms)
            {
                var plan = CleanSlateSymbolHistoryPlanner.PlanWindows(new List<(string, long)> { (s, sl.T0) }, x => Array.IndexOf(Roster, x) >= 0 ? QuoteOf(x) : null,
                    x => Array.IndexOf(Roster, x) >= 0, "EUR");
                plan.TryGetValue(s, out var ps);
                var bars = new List<HistoricalM1Bar>();
                var src = ticksOf(s);
                if (src is not null)
                {
                    long cur = long.MinValue; decimal hi = 0, lo = 0, cl = 0;
                    foreach (var p in src)
                    {
                        if (p.Ms > upTo) break;
                        var b = p.Ms / Minute * Minute; var bid = P(p.Bid);
                        if (b != cur) { if (cur != long.MinValue) bars.Add(new HistoricalM1Bar(cur, hi, lo, cl)); cur = b; hi = lo = cl = bid; }
                        else { hi = Math.Max(hi, bid); lo = Math.Min(lo, bid); cl = bid; }
                    }
                    if (cur != long.MinValue) bars.Add(new HistoricalM1Bar(cur, hi, lo, cl));
                }
                d[s] = new HistoricalSymbolCoverage(s, bars.Count > 0 ? bars[0].OpenTimeUtcMs : null, bars, null,
                    FxToEurSymbol: ps?.FxToEurSymbol, FxInvert: ps?.FxInvert ?? false, IsQuoteEur: ps?.IsQuoteEur ?? false,
                    IsTruncated: bars.Count == 0, FxLeg2ToEurSymbol: ps?.FxLeg2ToEurSymbol, FxLeg2Invert: ps?.FxLeg2Invert ?? false);
            }
            return d;
        }
        Dictionary<string, CloudBarQuote> Bars(long t)
        {
            var d = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal);
            var q = At(symTicks, t, 10 * Minute); var e = EurPerQuote(t);
            if (q is null || e is null) return d;
            var bid = P(q.Value.Bid); var ask = Math.Max(bid, P(q.Value.Ask));
            var high = ask; var low = bid;
            if (intrabarRangeObserved && symTicks is not null)
            {
                // real Bid range of (t - 1 h, t] from the recorded ticks (Bid-based OHLC, as MarketData.GetBars)
                high = bid; low = bid;
                foreach (var p in symTicks)
                {
                    if (p.Ms <= t - Hour) continue;
                    if (p.Ms > t) break;
                    var pb = P(p.Bid);
                    if (pb > high) high = pb;
                    if (pb < low) low = pb;
                }
            }
            d[sym] = new CloudBarQuote(TimestampUtcMs: t, Symbol: sym, AssetClass: "AUTH", Factor: "AUTH", Family: "AUTH",
                Bid: bid, Ask: ask, High: high, Low: low, EurPerUnitPerPrice: e.Value, IntrabarRangeObserved: intrabarRangeObserved,
                MarginPerUnitEur: 0.003m, EntryCostPerUnitEur: 0m, CloseCostPerUnitEur: 0m, AdverseSlippagePrice: 0m,
                GapFractionQ99: 0.002m, CanCrossClose: false, MinVolumeUnits: 0.01m, VolumeStepUnits: 0.01m, MaxVolumeUnits: 1_000_000m,
                CostBps: 0.0, ObservedMarketPrice: (bid + ask) / 2m, MinimumCommissionEur: 0m, SwapPerDayPerUnitEur: 0m);
            return d;
        }

        // Plan check (the cBot plans exactly this symbol at t_flow - tol).
        var traded0 = CleanSlatePreFlowEvidenceFactory.PlanTradedSymbolWindows(ledger);
        if (traded0.Count == 1 && traded0.TryGetValue(sym, out var req) && req == sl.Tf - Tol) o.Keys.Add("planExact"); else o.Keys.Add("planMismatch");

        var evCap = Extract(ledger, sl.Tcap);
        CleanSlateBrokerLedgerBridge.TryParseCashFlow(cf, out var parsed, out _);
        var iv = PreCashFlowEquityIntervalBuilder.Build(parsed!, CleanSlateBrokerLedgerBridge.BuildPreFlowPositionEvidence(ledger, null), evCap,
            CleanSlateBrokerLedgerBridge.BuildPreFlowBalanceEvents(ledger));
        if (iv.IsDemonstrated)
        {
            o.Keys.Add("intervalDemonstrated");
            o.Width = iv.UpperEur - iv.LowerEur;
            if (truth >= iv.LowerEur - 0.01m && truth <= iv.UpperEur + 0.01m) o.Keys.Add("truthInsideInterval");
            else { o.Keys.Add("truthOutsideInterval"); o.TruthMissEur = Math.Max(iv.LowerEur - truth, truth - iv.UpperEur); }
        }
        else o.Keys.Add("intervalRefused:" + string.Join("|", iv.Refusals.Select(r => r.Split(':')[0])));

        var restartAd = new CleanSlateCloudStatelessAdapter(CbotConfig());
        var restart = restartAd.ReconstructFromBrokerLedger(ledger, 300m, Bars(sl.Tcap), Coverage(sl.Tcap), requireHistoricalPeakCoverage: true, preFlowEvidence: evCap);
        o.Keys.Add(restart.CanOpenNewRisk ? "restartCanOpen" : "restartHolds");
        if (!restart.CanOpenNewRisk) o.Reason = Category(restart.HaltReason);

        // cBot-shaped continuous live session.
        var live = new CleanSlateCloudStatelessAdapter(CbotConfig());
        var flat = new CloudBrokerLedgerSnapshot("auth-dev", "EUR", sl.Ts, 300m, 300m, 0m, 300m, Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());
        live.ReconstructFromBrokerLedger(flat, 300m, Bars(sl.Ts), Coverage(sl.Ts), requireHistoricalPeakCoverage: true, preFlowEvidence: null);
        CloudBrokerOpenPositionRaw Pos(long t, out decimal fl)
        {
            var q = At(symTicks, t, 10 * Minute); var e = EurPerQuote(t) ?? e0.Value;
            fl = q is null ? 0m : Math.Round((P(q.Value.Bid) - entryAsk) * units * e, 2);
            return new CloudBrokerOpenPositionRaw(PositionId: "P1", Symbol: sym, Factor: "AUTH", Family: "AUTH", Direction: 1, VolumeUnits: units,
                EntryTimeUtcMs: sl.T0, EntryPrice: entryAsk, StopPrice: entryAsk * 0.8m, AdverseSlippagePrice: 0m, EurPerUnitPerPrice: e,
                GapFractionQ99: 0.002m, CanCrossClose: false, EntryCostEur: 0m, CloseCostEur: 0m, MinimumCommissionEur: 0m,
                SwapPerDayPerUnitEur: 0m, MarginEur: 30m, FloatingNetProfitEur: fl, BrokerSwapEur: 0m, BrokerCommissionOneWayEur: 0m);
        }
        var t1 = sl.T0 + Minute;
        var p1 = Pos(t1, out var fl1);
        var l1 = new CloudBrokerLedgerSnapshot("auth-dev", "EUR", t1, 300m, 300m + fl1, 30m, 270m + fl1, Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), new[] { p1 });
        live.SynchronizeLiveLedgerDelta(l1, Bars(t1), null, Coverage(t1));
        var t2 = sl.Tf + Minute;
        var p2 = Pos(t2, out var fl2);
        var l2 = l1 with { CapturedAtUtcMs = t2, BalanceEur = 400m, EquityEur = 400m + fl2, FreeMarginEur = 370m + fl2, CashFlows = new[] { cf }, OpenPositions = new[] { p2 } };
        var ev2 = Extract(l2, t2);
        if (CleanSlatePreFlowEvidenceFactory.EvidenceSpansUnknownFlows(ev2, l2, CleanSlatePreFlowEvidenceFactory.PlanTickLoads(CleanSlatePreFlowEvidenceFactory.PlanTradedSymbolWindows(l2), conv)))
            o.Keys.Add("liveFirstExtractionSpansFlow");
        else o.Keys.Add("liveFirstExtractionDoesNotSpanFlow_reextract");
        live.SynchronizeLiveLedgerDelta(l2, Bars(t2), ev2, Coverage(t2));
        var s3 = live.SynchronizeLiveLedgerDelta(ledger, Bars(sl.Tcap), evCap, Coverage(sl.Tcap));
        o.Keys.Add(s3.CanOpenNewRisk ? "liveCanOpen" : "liveHolds");
        if (s3.CanOpenNewRisk == restart.CanOpenNewRisk) o.Keys.Add("liveEqualsRestartDecision");
        else if (s3.CanOpenNewRisk) o.Keys.Add("liveLooserThanRestart");
        else o.Keys.Add("liveStricterThanRestart");
        if (s3.CanOpenNewRisk && restart.CanOpenNewRisk)
        {
            var dd = s3.PeakSnapshot.DrawdownFraction - restart.PeakSnapshot.DrawdownFraction;
            o.Keys.Add(Math.Abs(dd) <= 0.000001m ? "ddEqual" : dd > 0 ? "liveDdHigher" : "liveDdLower");
        }
        // IA4-M1: cBot OnBar admission path (forced long candidate) one minute after capture, live vs restart.
        var tb = sl.Tcap + Minute;
        var bq = Bars(tb);
        if (bq.Count > 0)
        {
            var l4 = ledger with { CapturedAtUtcMs = tb };
            live.UpdateSessionHistoricalCoverage(Coverage(tb));
            var le = live.EvaluateClosedBarTimestamp(tb, bq.Values.ToArray(), l4, candidateOverride: ForcedLong);
            var reOpen = false; var reAdm = 0;
            if (restartAd.State == CloudStatelessOperationalState.Operational)
            {
                restartAd.UpdateSessionHistoricalCoverage(Coverage(tb));
                var re = restartAd.EvaluateClosedBarTimestamp(tb, bq.Values.ToArray(), l4, candidateOverride: ForcedLong);
                reOpen = re.CanOpenNewRisk; reAdm = re.Decisions.Count(d => d.Admitted);
                if (!reOpen) o.Keys.Add("onBarRestartHolds:" + Category(re.HaltReason));
                if (reAdm == 0 && reOpen) o.Keys.Add("onBarRestartNoAdmission:" + string.Join("|", re.Decisions.Select(d => d.Reason).Distinct()));
            }
            var leAdm = le.Decisions.Count(d => d.Admitted);
            if (!le.CanOpenNewRisk) o.Keys.Add("onBarLiveHolds:" + Category(le.HaltReason));
            if (leAdm == 0 && le.CanOpenNewRisk) o.Keys.Add("onBarLiveNoAdmission:" + string.Join("|", le.Decisions.Select(d => d.Reason).Distinct()));
            o.Keys.Add(le.CanOpenNewRisk == reOpen && (leAdm > 0) == (reAdm > 0) ? "onBarLiveEqualsRestart"
                : (leAdm > 0 && reAdm == 0) || (le.CanOpenNewRisk && !reOpen) ? "onBarLiveLooserThanRestart" : "onBarLiveStricterThanRestart");
        }
        else o.Keys.Add("onBarSkipped_noQuote");
        return o;
    }

    private static readonly Func<CloudBarQuote, Mxm.Core.CleanSlate.MhTsrSignal?, CleanSlateCandidate?> ForcedLong = (b, _) => new CleanSlateCandidate(
        b.Symbol, b.Factor, b.Family, 1, b.Ask, 0.0050m, b.AdverseSlippagePrice, b.EurPerUnitPerPrice, b.GapFractionQ99, b.CanCrossClose,
        b.EntryCostPerUnitEur, b.CloseCostPerUnitEur, 0.0060m, b.EntryCostPerUnitEur + b.CloseCostPerUnitEur, 0.0040m, b.MarginPerUnitEur,
        b.MinVolumeUnits, b.VolumeStepUnits, b.MaxVolumeUnits, 0.25, b.ObservedMarketPrice);

    private static string Category(string? reason)
    {
        if (string.IsNullOrEmpty(reason)) return "NONE";
        var parts = reason.Split(':');
        var keep = new List<string>();
        foreach (var p in parts)
        {
            if (p.Length == 0 || long.TryParse(p, out _) || p.Contains('.') || Array.IndexOf(Roster, p) >= 0) continue;
            keep.Add(p);
            if (keep.Count == 3) break;
        }
        return string.Join(":", keep);
    }
}
