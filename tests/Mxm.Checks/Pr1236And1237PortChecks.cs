using System;
using System.Linq;
using System.Text.Json;
using Mxm.Core;
using Mxm.PathResearch;

internal static class Pr1236And1237PortChecks
{
    internal static void Run(Action<bool, string> check)
    {
        RunMarginalInformationDiagnosticChecks(check);
        RunClosedPrefixAdverseDrawdownChecks(check);
    }

    static void RunMarginalInformationDiagnosticChecks(Action<bool, string> check)
    {
        const long day = 86_400_000L;
        var history = Enumerable.Range(1, 16).SelectMany(d => Enumerable.Range(1, 4).Select(i =>
            new NativeMatchedInformationObservation(
                d + "/" + i, "X/H1/4", "REGIME_A", d * day + i, d * day + i + 100,
                new[] { new NativeInformationPrediction("LOCAL", 1m), new NativeInformationPrediction("LEADER", -1m) },
                d <= 10 ? 1m : -2m))).ToArray();
        var q = new NativeInformationValueQuery("X/H1/4", "REGIME_A", 17 * day, new[] { "LOCAL", "LEADER" }, LookbackDays: 5);

        // Diagnostic contract flags: never claims significance or multiple-comparison control
        var diag = MarginalInformationDiagnostic.EvaluateLeaveOneDayOut(history, q);
        check(diag.DiagnosticOnly && !diag.IsSignificanceTest && !diag.ControlsMultipleComparisons && diag.NonBaselineCandidateCount == 1,
            "marginal diagnostic explicitly declares diagnostic-only, non-significance, non-multiple-comparison scope");
        check(diag.Choice.Selected == "LEADER" && diag.Diagnostics.Single(x => x.Id == "LEADER").AllLeaveOneDayOutFoldsAboveThreshold,
            "clear paired price advantage above threshold survives leave-one-origin-day-out diagnostic");

        // Single dominant day cannot pass leave-one-day-out diagnostic
        var oneDay = history.Select(r => r with { PriceReward = r.At / day == 16 ? -100m : 1m }).ToArray();
        check(NativeCausalInformationValue.Select(oneDay, q).Selected == "LEADER" &&
            MarginalInformationDiagnostic.EvaluateLeaveOneDayOut(oneDay, q).Choice.Selected == "LOCAL",
            "one dominant day cannot pass leave-one-day-out marginal diagnostic");

        // Order permutation invariance and future-label exclusion
        var future = history.Select(r => r with { Id = "future/" + r.Id, AvailableAt = q.At, PriceReward = 999999m });
        check(JsonSerializer.Serialize(diag) == JsonSerializer.Serialize(
                MarginalInformationDiagnostic.EvaluateLeaveOneDayOut(history.Concat(future).Reverse(), q)),
            "marginal diagnostic rebuilds deterministically under order permutation and ignores future outcomes");

        // Redundant candidate preserves baseline
        var redundant = history.Select(r => r with { Predictions = new[] { new NativeInformationPrediction("LOCAL", 1m), new NativeInformationPrediction("LEADER", 1m) } }).ToArray();
        check(MarginalInformationDiagnostic.EvaluateLeaveOneDayOut(redundant, q).Choice.Selected == "LOCAL",
            "redundant candidate preserves baseline in marginal diagnostic");

        // Audit PR #1237 W1 witness: duplicating favorable rows with synthetic Ids at same (Domain, At, AvailableAt) is rejected fail-closed
        var dupOrigin = history.Concat(history.Where(r => r.At / day == 15)
            .Select(r => r with { Id = "clone/" + r.Id })).ToArray();
        bool dupOriginRejected = false;
        try { MarginalInformationDiagnostic.EvaluateLeaveOneDayOut(dupOrigin, q); }
        catch (ArgumentException ex) when (ex.Message == "INFORMATION_DUPLICATE_ECONOMIC_ORIGIN") { dupOriginRejected = true; }
        check(dupOriginRejected, "duplicate economic origin (Domain, At, AvailableAt) under synthetic Ids is rejected fail-closed");

        // Audit PR #1237 W2 witness: minuscule 5e-11 effect cannot pass positive minimumEffectThreshold
        var tinyEffect = history.Select(r => r with { PriceReward = -0.00000000005m }).ToArray();
        var tinyDiag = MarginalInformationDiagnostic.EvaluateLeaveOneDayOut(tinyEffect, q);
        check(tinyDiag.Choice.Selected == "LOCAL" && !tinyDiag.Diagnostics.Single(x => x.Id == "LEADER").AllLeaveOneDayOutFoldsAboveThreshold,
            "tiny 5e-11 noise effect fails minimum effect threshold and stays on baseline");

        // Non-positive threshold is rejected fail-closed
        bool badThresholdRejected = false;
        try { MarginalInformationDiagnostic.EvaluateLeaveOneDayOut(history, q, 0m); }
        catch (ArgumentOutOfRangeException) { badThresholdRejected = true; }
        check(badThresholdRejected, "zero or negative diagnostic minimum effect threshold is rejected fail-closed");
    }

    static void RunClosedPrefixAdverseDrawdownChecks(Action<bool, string> check)
    {
        // Audit PR #1236 adversarial fixture: closed-session conditional holding valuation
        // must capture adverse floating losses and NEVER underestimate drawdown or fabricate flat equity.
        long openAt = new DateTimeOffset(2026, 11, 20, 21, 55, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        long closedAt = new DateTimeOffset(2026, 11, 21, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        LedgerQuote Q(long at, decimal bid, decimal ask, decimal slip = 0.01m, decimal exitFee = 0.05m) =>
            new("SYNTH", at, bid, ask, 1m, 1m, exitFee, 0m, 10m) { LiquidationSlippagePerSide = slip };

        // Ledger A (unrecovered closed-session holding) vs Ledger B (recovered adverse closed-session conditional mark)
        var ledgerMissing = new NativeFundedLedger();
        var ledgerRecovered = new NativeFundedLedger();

        var openQuote = Q(openAt, 100.00m, 100.05m);
        long fillAt = openAt + 100;
        var fillQuote = Q(fillAt, 100.00m, 100.05m);
        var reqEvent = new LedgerEvent("ev-req", openAt, "REQUEST_OPEN", "pos-1", "SYNTH", 1, 2m, 100.05m, 0.05m, 10m, 0.01m,
            openAt, openAt, 100, "TEST_REQ_OPEN", new string('9', 64), new[] { openQuote });
        decimal entryPx = NativeExecutableEconomics.EntryPrice(fillQuote, 1, 0.01m);
        var openEvent = new LedgerEvent("ev-open", fillAt, "OPEN_FILL", "pos-1", "SYNTH", 1, 2m, entryPx, 0.10m, 10m, 0.01m,
            fillAt, openAt, 100, "TEST_OPEN_FILL", new string('a', 64), new[] { fillQuote });
        ledgerMissing.Apply(reqEvent);
        ledgerMissing.Apply(openEvent);
        ledgerRecovered.Apply(reqEvent);
        ledgerRecovered.Apply(openEvent);

        var priorSummary = ledgerRecovered.Summary(fillAt);
        check(priorSummary.OpenPositions == 1 && priorSummary.LiquidationEquityEur is decimal priorEq && priorEq > 0m,
            "adversarial closed-prefix fixture opens a real held position before closed session");

        // At closed-session clock:
        // Ledger A marks source authority unavailable -> LiquidationEquityEur is null (fail-closed, never fabricated flat)
        ledgerMissing.Apply(new LedgerEvent("ev-miss", closedAt, "MARK", "", "", 0, 0m, 0m, 0m, 0m, 0m,
            closedAt, closedAt, 0, "CLOSED_SESSION_MISSING_MARK", new string('b', 64), Array.Empty<LedgerQuote>())
        {
            UnavailableQuoteSymbols = new[] { "SYNTH" }
        });
        var missingSummary = ledgerMissing.Summary(closedAt);
        check(missingSummary.OpenPositions == 1 && missingSummary.LiquidationEquityEur is null,
            "unrecovered closed-session holding leaves LiquidationEquityEur null fail-closed instead of fabricating flat equity");

        // Ledger B receives an adverse closed-session conditional mark (price drops from 100 to 90 + higher liquidation slippage/fee)
        var adverseQuote = Q(closedAt, 90.00m, 90.10m, slip: 0.10m, exitFee: 0.10m);
        ledgerRecovered.Apply(new LedgerEvent("ev-mark", closedAt, "MARK", "", "", 0, 0m, 0m, 0m, 0m, 0m,
            closedAt, closedAt, 0, "CLOSED_FUNDING_PREFIX_CONDITIONAL_VALUATION_NO_EXECUTION", new string('c', 64),
            new[] { adverseQuote }));
        var recoveredSummary = ledgerRecovered.Summary(closedAt);
        check(recoveredSummary.OpenPositions == 1 && recoveredSummary.CashEur == priorSummary.CashEur,
            "closed-session conditional mark does not close positions or alter settled cash");
        check(recoveredSummary.LiquidationEquityEur is decimal recEq && recEq < priorSummary.LiquidationEquityEur!.Value,
            "adverse closed-session conditional mark reduces liquidation equity strictly below prior mark");

        // Verify continuous cash-flow-adjusted drawdown engine captures the full adverse floating loss (no DD underestimation)
        var peakEngine = new Mxm.Core.CleanSlate.CashFlowAdjustedPeakEngine(
            Mxm.Core.CleanSlate.OperationalCapitalMode.HistoricalQualification, 300m, "TEST_CLOSED_PREFIX", openAt);
        peakEngine.ObserveEquity(priorSummary.LiquidationEquityEur!.Value);
        decimal ddPrior = peakEngine.DrawdownFraction;
        peakEngine.ObserveEquity(recoveredSummary.LiquidationEquityEur!.Value);
        decimal ddAdverse = peakEngine.DrawdownFraction;
        check(ddAdverse > ddPrior && ddAdverse > 0.05m,
            "adverse closed-session conditional mark increases continuous drawdown and never underestimates floating loss");

        // Verify NativeUnifiedPortfolioEngine rejects conditional valuations when UseMarketTimeFxValuation is disabled
        var strictEngine = new NativeUnifiedPortfolioEngine("JOINT", "SYNTH_BROKER_ID");
        bool bindingRejected = false;
        try
        {
            strictEngine.Advance(new Ucp1Frame(closedAt, Array.Empty<Ucp1MarketFrame>())
            {
                ConditionalHoldingValuations = new[] { adverseQuote }
            });
        }
        catch (ArgumentException ex) when (ex.Message == "CONDITIONAL_HOLDING_VALUATION_BINDING")
        {
            bindingRejected = true;
        }
        check(bindingRejected, "NativeUnifiedPortfolioEngine rejects conditional valuations when opt-in market-time FX profile is disabled");
    }
}
