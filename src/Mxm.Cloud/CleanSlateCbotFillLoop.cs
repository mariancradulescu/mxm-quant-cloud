// MXM Wave 1A follow-up M-N1 (cBot path; internal audit PR #1311 @ e716043c, team/internal-audit-pr1311-e716043c.md
// sha256 b004770126eccfcb6282d90f840fcd8a70f04d7fa219ecc5d3c98de9adb557c4, §4 / §7 mutants X1-X10; DIRECTOR ask-ybdutd).
// The COMPLETE body of the cBot fill loop that lived in MxmCloud.CleanSlate.cs (needs the cTrader runtime, not compiled by Mxm.Checks)
// moved here VERBATIM in semantics: pure, deterministic, no cTrader API, no I/O, no clock. The cTrader-only reads (symbol Bid/Ask and the
// broker GetEstimatedMargin) enter through a callback; the dry-run gateway is the deterministic Cloud gateway (OrderTransmitted == false).
#nullable enable
using System;
using System.Collections.Generic;
using Mxm.Core.CleanSlate;

namespace Mxm.Cloud;

/// <summary>Broker facts of one intent symbol read by the cBot from the cTrader runtime (the ONLY cTrader inputs of the fill loop).</summary>
public readonly record struct CleanSlateCbotFillBrokerSymbol(
    bool Exists,
    double Bid,
    double Ask,
    Func<decimal?> BrokerEstimatedMarginEur);

/// <summary>Outcome of the cBot fill loop: the running book and margins after the last intent (observable by Mxm.Checks).</summary>
public sealed record CleanSlateCbotFillLoopResult(
    bool BookOk,
    CleanSlateFillBookRisk FillBook,
    decimal RunningUsedMarginEur,
    decimal RunningFreeMarginEur,
    IReadOnlyList<CloudExecutionReceipt> Receipts);

/// <summary>
/// The cBot fill loop (M-N1): for every advisory entry intent of one close, builds the fill revalidation request from the running
/// CleanSlateFillBookRisk book (Held + Pending WCL, factor WCL, same-symbol notional), the single Core margin basis with the broker
/// estimate as conservative floor, submits it to the dry-run gateway and commits every accepted fill into the running book and margins.
/// MxmCloud.CleanSlate.cs calls this exactly once (pinned by lint D1-FILL-BOOK).
/// </summary>
public static class CleanSlateCbotFillLoop
{
    public static CleanSlateCbotFillLoopResult Execute(
        ICloudExecutionGateway gateway,
        IReadOnlyList<CloudAdvisoryOrderIntent> intents,
        CloudBrokerLedgerSnapshot ledger,
        IReadOnlyDictionary<string, CloudBarQuote> currentBars,
        CloudBarQuote fallbackQuote,
        ContinuousRiskConfig revalRiskConfig,
        decimal effectivePeakEquityEur,
        Func<string, CloudExecutionPreFlightContext> preFlightFor,
        Func<string, int, decimal, CleanSlateCbotFillBrokerSymbol> brokerSymbolFor)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(intents);
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(currentBars);
        ArgumentNullException.ThrowIfNull(fallbackQuote);
        ArgumentNullException.ThrowIfNull(preFlightFor);
        ArgumentNullException.ThrowIfNull(brokerSymbolFor);

        var receipts = new List<CloudExecutionReceipt>();
        // R1-M3: Compute REAL Held + Pending WCL & per-Factor WCL from the broker book (never 0m placeholders).
        var bookOk = CleanSlateBrokerLedgerBridge.TryBuildBookExposures(
            ledger.OpenPositions, ledger.PendingOrders, currentBars, out var liveBookExposures, out _);
        // Wave 1A B1 + follow-up M-N1: the ONLY book WCL / notional source consumed at fill is the Core CleanSlateFillBookRisk
        // (validated EFFECTIVE Core WCL with the asset-class / flash-gap floor, never the base WCL).
        var fillBook = CleanSlateFillBookRisk.FromBook(revalRiskConfig, bookOk ? liveBookExposures : null);
        decimal runningUsedMargin = ledger.MarginEur;
        decimal runningFreeMargin = ledger.FreeMarginEur;

        for (var i = 0; i < intents.Count; i++)
        {
            var intent = intents[i];
            var label = intent.IdempotentLabel
                ?? CleanSlateOrderLabel.Format(intent.HorizonBars, intent.Symbol, intent.Direction, intent.TimestampUtcMs);
            var preFlight = preFlightFor(intent.Symbol);
            var intentSym = brokerSymbolFor(intent.Symbol, intent.Direction, intent.VolumeUnits);
            var intentQuote = currentBars.TryGetValue(intent.Symbol, out var iq) ? iq : fallbackQuote;
            CleanSlateFillRevalidationRequest? revalReq = null;
            decimal fillNotionalPerUnitEur = 0m;
            if (bookOk &&
                intentSym.Exists &&
                double.IsFinite(intentSym.Bid) && intentSym.Bid > 0d &&
                double.IsFinite(intentSym.Ask) && intentSym.Ask >= intentSym.Bid)
            {
                var intentClass = PepperstoneSymbolTaxonomy.Classify(intent.Symbol, intentQuote.QuoteAsset);
                var estSwap = CausalFinancingCostEstimator.EstimateCausalAdverseSwapPerUnitEur(
                    intentQuote.SwapPerDayPerUnitEur,
                    intent.TimestampUtcMs,
                    Math.Max(1, intent.HorizonBars),
                    intentQuote.RolloverUtcMinute,
                    intentQuote.TripleSwapWeekday,
                    intentQuote.ChargeSwapAtWeekends);
                // Wave 1A follow-up m-N2 (E488 in Cloud): the ONE Core order-margin basis (tiered marginal margin over the existing
                // same-symbol notional of the running book); GetEstimatedMargin is only a conservative floor. Unavailable -> fail-closed.
                var fillRefPrice = intent.Direction > 0 ? (decimal)intentSym.Ask : (decimal)intentSym.Bid;
                var reqMarginOrNull = CleanSlateSignalCandidateBuilder.UnifiedOrderMarginEur(
                    intent.VolumeUnits, fillRefPrice, intentQuote.EurPerUnitPerPrice,
                    intentQuote.DynamicLeverageTiers, intentQuote.AccountPreciseLeverage,
                    fillBook.ExistingSymbolNotionalEur(intent.Symbol),
                    intentSym.BrokerEstimatedMarginEur(),
                    brokerEstimateSupplied: true);
                if (reqMarginOrNull is decimal reqMargin)
                {
                    fillNotionalPerUnitEur = fillRefPrice * intentQuote.EurPerUnitPerPrice;
                    revalReq = new CleanSlateFillRevalidationRequest(
                        Symbol: intent.Symbol,
                        Factor: intentClass.Factor,
                        Direction: intent.Direction,
                        VolumeUnits: intent.VolumeUnits,
                        DecisionEntryPrice: intent.EntryPrice,
                        StopPrice: intent.StopPrice,
                        DecisionSpreadPrice: Math.Max(0m, intentQuote.Ask - intentQuote.Bid),
                        CurrentBid: (decimal)intentSym.Bid,
                        CurrentAsk: (decimal)intentSym.Ask,
                        EurPerUnitPerPrice: intentQuote.EurPerUnitPerPrice,
                        AdverseSlippagePrice: intentQuote.AdverseSlippagePrice,
                        GapFractionQ99: intentQuote.GapFractionQ99,
                        CanCrossClose: intentQuote.CanCrossClose,
                        EntryCostPerUnitEur: intentQuote.EntryCostPerUnitEur,
                        CloseCostPerUnitEur: intentQuote.CloseCostPerUnitEur,
                        MinimumCommissionEur: intentQuote.MinimumCommissionEur,
                        EstimatedSwapPerUnitEur: estSwap,
                        PnlConversionFeeRate: intentQuote.PnlConversionFeeRate,
                        IsEurQuoted: intentClass.IsEurQuoted,
                        ExpectedGrossPerUnitEur: intent.ExpectedGrossPerUnitEur,
                        CurrentEquityEur: ledger.EquityEur,
                        EffectivePeakEquityEur: effectivePeakEquityEur,
                        CurrentUsedMarginEur: runningUsedMargin,
                        CurrentFreeMarginEur: runningFreeMargin,
                        RequiredMarginForOrderEur: reqMargin,
                        HeldPendingWorstCaseEur: fillBook.HeldPendingWorstCaseEur,
                        ExistingFactorWorstCaseEur: fillBook.ExistingFactorWorstCaseEur(intentClass.Factor),
                        RiskConfig: revalRiskConfig,
                        EnforcePositiveNetEdge: true);
                }
            }

            if (revalReq is not null)
            {
                preFlight = preFlight with { FillRevalidation = revalReq };
                var receipt = gateway.SubmitEntry(
                    new CloudEntryExecutionRequest(
                        TimestampUtcMs: intent.TimestampUtcMs,
                        Symbol: intent.Symbol,
                        Direction: intent.Direction,
                        RequestedVolumeUnits: intent.VolumeUnits,
                        EntryPrice: intent.EntryPrice,
                        StopPrice: intent.StopPrice,
                        HorizonBars: intent.HorizonBars,
                        Label: label,
                        Reason: intent.Reason),
                    preFlight);
                receipts.Add(receipt);
                if (receipt.PreFlightPassed)
                {
                    var revalCheck = CleanSlateFillRevalidator.Validate(revalReq with { VolumeUnits = receipt.NormalizedVolumeUnits });
                    fillBook.CommitFill(revalReq.Factor, intent.Symbol, revalCheck.UpdatedWorstCaseLossEur,
                        receipt.NormalizedVolumeUnits * fillNotionalPerUnitEur);
                    runningUsedMargin += revalReq.RequiredMarginForOrderEur;
                    runningFreeMargin = Math.Max(0m, runningFreeMargin - revalReq.RequiredMarginForOrderEur);
                }
            }
            else
            {
                // Fail-closed: FillRevalidation remains null -> DryRunExecutionGateway rejects PREFLIGHT_MISSING_FILL_REVALIDATION.
                receipts.Add(gateway.SubmitEntry(
                    new CloudEntryExecutionRequest(
                        TimestampUtcMs: intent.TimestampUtcMs,
                        Symbol: intent.Symbol,
                        Direction: intent.Direction,
                        RequestedVolumeUnits: intent.VolumeUnits,
                        EntryPrice: intent.EntryPrice,
                        StopPrice: intent.StopPrice,
                        HorizonBars: intent.HorizonBars,
                        Label: label,
                        Reason: intent.Reason),
                    preFlight));
            }
        }

        return new CleanSlateCbotFillLoopResult(bookOk, fillBook, runningUsedMargin, runningFreeMargin, receipts);
    }
}
