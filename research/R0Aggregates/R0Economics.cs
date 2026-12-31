using Mxm.Core;
using Mxm.Core.CleanSlate;
using static Mxm.Research.R0.R0Stats;

namespace Mxm.Research.R0;

/// <summary>Quarterly / annual FX from Dev reference mids; non-USD quotes via the Core two-hop resolver.</summary>
internal sealed class FxRefs
{
    private readonly Dictionary<string, decimal?[]> _ref;
    public FxRefs(Dictionary<string, decimal?[]> refMids) { _ref = refMids; }
    public decimal? Mid(string sym, int p) => _ref.TryGetValue(sym, out var a) ? a[p] : null;
    public decimal? Rate(string? asset, int p)
    {
        if (string.IsNullOrWhiteSpace(asset)) return null;
        if (asset == "EUR") return 1m;
        if (asset == "USD") return Mid("EURUSD", p) is decimal e && e > 0m ? 1m / e : null;
        return CloudContractTermsValidator.TryResolveTwoHopUsdRate(asset, "EUR", n => Mid(n, p), out var r) ? r : null;
    }
}

internal sealed record CommQ(decimal Buy, decimal Sell, decimal PerUnit, decimal Floor);

internal sealed partial class R0Engine
{
    public static readonly UniversePartitionConfig Partition = new();
    public static decimal Cap => NativeContinuousRiskAllocator.InitialCapitalEur;
    public static decimal DefaultMaxMargin => Partition.MaxMinLotMarginFractionOfEquity * Cap;
    public static decimal DefaultMaxWcl => Partition.MaxMinLotWorstCaseLossFractionOfEquity * Cap;
    public static decimal ExpC1MaxWcl => NativeContinuousRiskAllocator.FactorCapFraction *
        (Cap - NativeContinuousRiskAllocator.AdmissionFloorEur(Cap));
    public static decimal ExpC1MaxMargin => NativeContinuousRiskAllocator.MarginCapFraction * Cap;

    public static string Code(string? msg)
    {
        var sb = new StringBuilder();
        foreach (var ch in (msg ?? "ERR").ToUpperInvariant()) { if (sb.Length >= 60) break; if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_') sb.Append(ch); }
        return sb.Length == 0 ? "ERR" : sb.ToString();
    }

    public static decimal Pow10Neg(int n) { var v = 1m; for (var i = 0; i < n; i++) v /= 10m; return v; }

    public static decimal? Snap(NativeObservedContractTerms c, decimal target)
    {
        if (target < c.MinimumUnits) return null;
        var u = c.MinimumUnits + decimal.Floor((target - c.MinimumUnits) / c.VolumeStepUnits) * c.VolumeStepUnits;
        if (u > c.MaximumUnits) u = c.MinimumUnits + decimal.Floor((c.MaximumUnits - c.MinimumUnits) / c.VolumeStepUnits) * c.VolumeStepUnits;
        return u;
    }

    public CommQ? Commission(TermsRow t, FxRefs fx, int p, decimal bid, decimal ask, decimal units, out string status)
    {
        status = "OK";
        var c = t.Contract;
        var q = fx.Rate(c.QuoteAsset, p);
        if (q is null) { status = "FX_ROUTE_MISSING"; return null; }
        var usd = fx.Rate("USD", p) ?? 0m;
        decimal? minAsset = null;
        if (c.PreciseMinimumWire > 0 && c.MinimumCommissionType == 1 && c.MinimumCommissionAsset is string ma && ma != c.QuoteAsset && ma != "USD")
        {
            minAsset = fx.Rate(ma, p);
            if (minAsset is null) { status = "MIN_FEE_FX_ROUTE_MISSING"; return null; }
        }
        try
        {
            var ctx = new NativeMarketCostContext(From, Math.Min(bid, ask), Math.Max(bid, ask), q.Value, q.Value, usd, minAsset,
                t.MarginPerUnitEur * units, units, 0m);
            NativeCostAttribution Qt(bool buy) => c.OriginalBrokerAuthenticated
                ? NativeBrokerContractCosts.Quote(c, ctx, executionIsBuy: buy)
                : NativeBrokerContractCosts.QuoteCurrentAlgo(c, ctx, executionIsBuy: buy);
            var b = Qt(true); var s = Qt(false);
            return new CommQ(b.OneSideCommissionEur, s.OneSideCommissionEur, b.Quote.ExitFeePerUnit, b.Quote.ExitFeeFloor);
        }
        catch (ArgumentException e) { status = Code(e.Message); return null; }
        catch (OverflowException) { status = "OVERFLOW"; return null; }
    }

    public static decimal? Wcl(TermsRow t, string sym, decimal mid, decimal rate, decimal units, double stopFrac, decimal gapFrac,
        decimal spreadPx, CommQ comm)
    {
        var d = (decimal)stopFrac * mid; var stop = mid - d;
        if (d <= 0m || stop <= 0m) return null;
        var tick = t.PriceDigits is int pd && pd is >= 0 and <= 10 ? Pow10Neg(pd) : 0m;
        // CORE formula (ContractTermsAuthority.cs:187-188): max(TickSize, spread, MinAdverseSlippageFractionOfPrice * mid)
        var slip = Math.Max(tick, Math.Max(spreadPx, ContinuousRiskConfig.Canonical.MinAdverseSlippageFractionOfPrice * mid));
        try
        {
            // Wave 1A single authority: validated EFFECTIVE WCL (base invariants + asset-class / flash-gap floor), as the allocator sizes it.
            return NativeContinuousRiskAllocator.ValidatedEffectiveWorstCaseLossEur(ContinuousRiskConfig.Canonical, new CleanSlateExposure("r0-" + sym, sym, t.Factor, "R0_FEASIBILITY",
                CleanSlateExposureKind.Pending, units, mid, stop, slip, rate, gapFrac, gapFrac > 0m, comm.Sell, comm.Buy, t.MarginPerUnitEur * units));
        }
        catch (ArgumentException) { return null; }
        catch (OverflowException) { return null; }
    }

    public static decimal? TieredMargin(TermsRow t, FxRefs fx, decimal units, decimal mid, decimal rate, out string tierStatus)
    {
        if (t.RawTiers is null) { tierStatus = "LEVERAGE_TIERS_NOT_COLLECTED"; return null; }
        if (t.AccountPreciseLeverage is not decimal lev || lev <= 0m) { tierStatus = "ACCT_LEVERAGE_NOT_COLLECTED"; return null; }
        var usd = fx.Rate("USD", 0);
        var tiers = new List<DynamicLeverageTierSpec>();
        foreach (var (th, lv, cur) in t.RawTiers)
        {
            if (cur == "USD")
            {
                if (usd is null) { tierStatus = "TIER_USD_FX_ROUTE_MISSING"; return null; }
                if (CloudTierConversion.VolumeThresholdEur(th, usd.Value) is not decimal thEur) { tierStatus = "TIER_THRESHOLD_INVALID"; return null; }
                tiers.Add(new DynamicLeverageTierSpec(thEur, lv));
            }
            else tiers.Add(new DynamicLeverageTierSpec(th, lv));
        }
        tierStatus = "TIERED_CORE";
        return CleanSlateSignalCandidateBuilder.ComputeTieredDynamicLeverageMarginEur(units, mid, rate, tiers, lev);
    }
}
