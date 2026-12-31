// MXM Wave 1A follow-up (re-audit PR #1300 @ 51247c3b, M-N1 / m-N2): the single Core source of the book quantities that fill
// revalidation consumes. Pure, deterministic, no I/O, no clock, no randomness.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

/// <summary>
/// Wave 1A follow-up (M-N1): the ONLY source of the Held + Pending book worst-case loss (total and per factor) and of the existing
/// same-symbol notional consumed at fill time by Replay (CleanSlateReplayRunner), by the Cloud adapter (CleanSlateCloudStatelessAdapter)
/// and by the cBot (MxmCloud.CleanSlate.cs, which needs the cTrader runtime and therefore cannot run in Mxm.Checks; lint D1-FILL-BOOK pins
/// that its fill request takes both values from this class and computes no WCL itself). Every exposure is priced with
/// NativeContinuousRiskAllocator.ValidatedEffectiveWorstCaseLossEur: the asset-class / flash-gap floor applies and the base invariants are
/// validated (an invalid exposure throws, fail-closed); the base WCL (declared gap, 0 when the exposure cannot cross a close) is never used.
/// Fills accepted inside the same evaluation are committed so the next intent of the same close sees them (running Held + Pending).
/// </summary>
public sealed class CleanSlateFillBookRisk
{
    private readonly IReadOnlyList<CleanSlateExposure> _book;
    private readonly Dictionary<string, decimal> _factorWcl = new(StringComparer.Ordinal);
    private readonly Dictionary<string, decimal> _committedNotional = new(StringComparer.Ordinal);

    private CleanSlateFillBookRisk(IReadOnlyList<CleanSlateExposure> book) => _book = book;

    /// <summary>Validated effective Core WCL of the whole Held + Pending book plus every fill committed since FromBook.</summary>
    public decimal HeldPendingWorstCaseEur { get; private set; }

    /// <summary>Prices the whole book once (null book = empty book).</summary>
    public static CleanSlateFillBookRisk FromBook(ContinuousRiskConfig? config, IReadOnlyList<CleanSlateExposure>? book)
    {
        var r = new CleanSlateFillBookRisk(book ?? Array.Empty<CleanSlateExposure>());
        for (var i = 0; i < r._book.Count; i++)
        {
            var e = r._book[i] ?? throw new ArgumentException("Null exposure in the Held + Pending book.");
            var w = NativeContinuousRiskAllocator.ValidatedEffectiveWorstCaseLossEur(config, e);
            r.HeldPendingWorstCaseEur = checked(r.HeldPendingWorstCaseEur + w);
            r._factorWcl[e.Factor] = r._factorWcl.TryGetValue(e.Factor, out var prev) ? checked(prev + w) : w;
        }
        return r;
    }

    /// <summary>Validated effective Core WCL of the book exposures of one factor (plus committed fills of that factor).</summary>
    public decimal ExistingFactorWorstCaseEur(string factor) => _factorWcl.TryGetValue(factor, out var w) ? w : 0m;

    /// <summary>Existing same-symbol notional on the single Core basis (CleanSlateSignalCandidateBuilder.ExistingSymbolNotionalEur over the
    /// book) plus the notional of fills of that symbol committed since FromBook.</summary>
    public decimal ExistingSymbolNotionalEur(string symbol) =>
        checked(CleanSlateSignalCandidateBuilder.ExistingSymbolNotionalEur(_book, symbol) +
                (_committedNotional.TryGetValue(symbol, out var n) ? n : 0m));

    /// <summary>Adds an accepted fill (its revalidated WCL and its notional) to the running book.</summary>
    public void CommitFill(string factor, string symbol, decimal updatedWorstCaseLossEur, decimal filledNotionalEur)
    {
        ArgumentNullException.ThrowIfNull(factor);
        ArgumentNullException.ThrowIfNull(symbol);
        if (updatedWorstCaseLossEur < 0m || filledNotionalEur < 0m)
            throw new ArgumentOutOfRangeException(nameof(updatedWorstCaseLossEur), "A committed fill cannot carry negative risk or notional.");
        HeldPendingWorstCaseEur = checked(HeldPendingWorstCaseEur + updatedWorstCaseLossEur);
        _factorWcl[factor] = checked(ExistingFactorWorstCaseEur(factor) + updatedWorstCaseLossEur);
        _committedNotional[symbol] = checked((_committedNotional.TryGetValue(symbol, out var n) ? n : 0m) + filledNotionalEur);
    }

    /// <summary>
    /// Validated effective Core WCL of the book exposures of one factor, evaluating ONLY that factor's exposures (the exact set the
    /// Replay / Cloud adapter fill revalidation consumed before this class existed: no new validation of other factors' exposures).
    /// </summary>
    public static decimal ExistingFactorWorstCaseEur(ContinuousRiskConfig? config, IReadOnlyList<CleanSlateExposure>? book, string factor)
    {
        decimal w = 0m;
        if (book is null) return w;
        for (var i = 0; i < book.Count; i++)
        {
            var e = book[i];
            if (e is not null && string.Equals(e.Factor, factor, StringComparison.Ordinal))
                w = checked(w + NativeContinuousRiskAllocator.ValidatedEffectiveWorstCaseLossEur(config, e));
        }
        return w;
    }
}
