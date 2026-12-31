// MXM Val 4 (Stream W4-B) — Unit & Adversarial Checks for DynamicUniverseEligibilityEngine.
// Synthetic tests only [S]; zero economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;

internal static class DynamicUniverseEligibilityChecks
{
    private const long BaseUtcMs = 1_760_000_000_000L; // 2025-10-09T09:46:40Z (Thursday)

    public static void Run(Action<bool, string> check)
    {
        TestMultiClassDynamicCapitalSelection(check);
        TestDynamicLeverageTiersAndMinimumCommission(check);
        TestFailClosedAdversarialInputs(check);
        TestPermutationInvarianceAndDeterminism(check);
        TestZeroLookaheadAndCrossMarketDiversification(check);
        TestAuditR1Regressions(check);
    }

    private static List<DynamicUniverseSymbolSpec> BuildRealisticPepperstoneCatalog(long asOfUtcMs)
    {
        // Multi-class Pepperstone Europe Razor EUR-hedged realistic catalog (>13 symbols, NOT limited to annual_2024_2025):
        // FX majors, FX minors/crosses, Index CFDs, Metals, Energy, Crypto CFD (4h swap), Equity CFD.
        var fxTiers = new[]
        {
            new DynamicLeverageTierSpec(50_000m, 30m),
            new DynamicLeverageTierSpec(200_000m, 20m)
        };
        var fxMinorTiers = new[]
        {
            new DynamicLeverageTierSpec(50_000m, 20m),
            new DynamicLeverageTierSpec(200_000m, 10m)
        };
        var indexTiers = new[]
        {
            new DynamicLeverageTierSpec(50_000m, 20m),
            new DynamicLeverageTierSpec(200_000m, 10m)
        };
        var commodityTiers = new[]
        {
            new DynamicLeverageTierSpec(50_000m, 10m),
            new DynamicLeverageTierSpec(200_000m, 5m)
        };
        var cryptoTiers = new[]
        {
            new DynamicLeverageTierSpec(50_000m, 2m)
        };

        return new List<DynamicUniverseSymbolSpec>
        {
            // FX Major: EURUSD (0.01 lot = 1000 units, ~1000 EUR notional, lev 30 -> ~33.33 EUR margin, low cost)
            new("EURUSD", PepperstoneAssetClass.FxMajor, "USD",
                Bid: 1.0800m, Ask: 1.0802m, EurPerUnitPerPrice: 0.9259m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 10_000_000m,
                CommissionPerSidePerUnitEur: 0.000026m, MinimumCommissionPerSideEur: 0.01m,
                PnlConversionFeeRate: 0.0001m, AccountPreciseLeverage: 30m, DynamicLeverageTiers: fxTiers,
                FinancingProfile: new CausalFinancingProfile(-0.6d, -0.3d),
                UsesCanonicalDailySwapSchedule: true, CanCrossClose: true, MarketIsOpened: true,
                ValidHistoryBars: 500, LastQuoteTimestampUtcMs: asOfUtcMs - 60_000L,
                StopDistanceFraction: 0.0040d, AdverseSlippageBps: 0.4d, GapFractionQ99: 0.0020m,
                ExpectedGrossEdgeBps: 14.0d, CandidateDirection: 1),

            // FX Major: USDCHF (not in annual_2024_2025! Demonstrates open universe beyond the 13 reference symbols)
            new("USDCHF", PepperstoneAssetClass.FxMajor, "CHF",
                Bid: 0.8600m, Ask: 0.8602m, EurPerUnitPerPrice: 1.0750m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 10_000_000m,
                CommissionPerSidePerUnitEur: 0.000026m, MinimumCommissionPerSideEur: 0.01m,
                PnlConversionFeeRate: 0.0001m, AccountPreciseLeverage: 30m, DynamicLeverageTiers: fxTiers,
                FinancingProfile: new CausalFinancingProfile(-0.4d, -0.5d),
                UsesCanonicalDailySwapSchedule: true, CanCrossClose: true, MarketIsOpened: true,
                ValidHistoryBars: 500, LastQuoteTimestampUtcMs: asOfUtcMs - 60_000L,
                StopDistanceFraction: 0.0042d, AdverseSlippageBps: 0.4d, GapFractionQ99: 0.0022m,
                ExpectedGrossEdgeBps: 16.0d, CandidateDirection: 1),

            // FX Major: AUDUSD (not in annual_2024_2025! ~600 EUR notional at 0.01 lot -> ultra-feasible at 150 & 300 EUR!)
            new("AUDUSD", PepperstoneAssetClass.FxMajor, "AUD",
                Bid: 0.6500m, Ask: 0.6502m, EurPerUnitPerPrice: 0.9259m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 10_000_000m,
                CommissionPerSidePerUnitEur: 0.000026m, MinimumCommissionPerSideEur: 0.01m,
                PnlConversionFeeRate: 0.0001m, AccountPreciseLeverage: 30m, DynamicLeverageTiers: fxTiers,
                FinancingProfile: new CausalFinancingProfile(-0.5d, -0.4d),
                UsesCanonicalDailySwapSchedule: true, CanCrossClose: true, MarketIsOpened: true,
                ValidHistoryBars: 500, LastQuoteTimestampUtcMs: asOfUtcMs - 60_000L,
                StopDistanceFraction: 0.0045d, AdverseSlippageBps: 0.5d, GapFractionQ99: 0.0025m,
                ExpectedGrossEdgeBps: 15.0d, CandidateDirection: 1),

            // FX Minor/Cross: EURGBP (not in annual_2024_2025! ~1000 EUR notional, lev 20 -> 50 EUR margin)
            new("EURGBP", PepperstoneAssetClass.FxMinorOrCross, "GBP",
                Bid: 0.8400m, Ask: 0.8403m, EurPerUnitPerPrice: 1.1905m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 10_000_000m,
                CommissionPerSidePerUnitEur: 0.000026m, MinimumCommissionPerSideEur: 0.01m,
                PnlConversionFeeRate: 0.0001m, AccountPreciseLeverage: 20m, DynamicLeverageTiers: fxMinorTiers,
                FinancingProfile: new CausalFinancingProfile(-0.7d, -0.3d),
                UsesCanonicalDailySwapSchedule: true, CanCrossClose: true, MarketIsOpened: true,
                ValidHistoryBars: 500, LastQuoteTimestampUtcMs: asOfUtcMs - 60_000L,
                StopDistanceFraction: 0.0038d, AdverseSlippageBps: 0.5d, GapFractionQ99: 0.0020m,
                ExpectedGrossEdgeBps: 13.0d, CandidateDirection: 1),

            // Index CFD: US500 (1 contract ~5500 EUR notional, lev 20 -> ~275 EUR margin: UNFEASIBLE at 300 EUR, FEASIBLE at 2000 EUR!)
            new("US500", PepperstoneAssetClass.IndexCfd, "RISK",
                Bid: 5900.0m, Ask: 5900.6m, EurPerUnitPerPrice: 0.9259m,
                MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 500m,
                CommissionPerSidePerUnitEur: 0.0m, MinimumCommissionPerSideEur: 0.0m,
                PnlConversionFeeRate: 0.0001m, AccountPreciseLeverage: 20m, DynamicLeverageTiers: indexTiers,
                FinancingProfile: new CausalFinancingProfile(-1.8d, -0.5d),
                UsesCanonicalDailySwapSchedule: true, CanCrossClose: true, MarketIsOpened: true,
                ValidHistoryBars: 500, LastQuoteTimestampUtcMs: asOfUtcMs - 60_000L,
                StopDistanceFraction: 0.0060d, AdverseSlippageBps: 0.6d, GapFractionQ99: 0.0040m,
                ExpectedGrossEdgeBps: 18.0d, CandidateDirection: 1),

            // Metal CFD: XAUUSD (1 oz ~2450 EUR notional, lev 20 -> ~122.5 EUR margin: UNFEASIBLE at 300 EUR (>40% margin cap & WCL>3.5%), FEASIBLE at 2000 EUR!)
            new("XAUUSD", PepperstoneAssetClass.MetalCfd, "METAL",
                Bid: 2650.0m, Ask: 2650.4m, EurPerUnitPerPrice: 0.9259m,
                MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 500m,
                CommissionPerSidePerUnitEur: 0.0m, MinimumCommissionPerSideEur: 0.0m,
                PnlConversionFeeRate: 0.0001m, AccountPreciseLeverage: 20m, DynamicLeverageTiers: indexTiers,
                FinancingProfile: new CausalFinancingProfile(-1.5d, -0.4d),
                UsesCanonicalDailySwapSchedule: true, CanCrossClose: true, MarketIsOpened: true,
                ValidHistoryBars: 500, LastQuoteTimestampUtcMs: asOfUtcMs - 60_000L,
                StopDistanceFraction: 0.0070d, AdverseSlippageBps: 0.7d, GapFractionQ99: 0.0040m,
                ExpectedGrossEdgeBps: 19.0d, CandidateDirection: 1),

            // Energy CFD: SpotCrude (10 bbl ~650 EUR notional, lev 10 -> 65 EUR margin, high stop/gap -> WCL feasible at 300 EUR? 650*(0.012+0.008)=13 EUR > 10.5 EUR cap -> rejected at 300 EUR, eligible at 2000 EUR!)
            new("SpotCrude", PepperstoneAssetClass.EnergyCfd, "ENERGY",
                Bid: 70.00m, Ask: 70.05m, EurPerUnitPerPrice: 0.9259m,
                MinVolumeUnits: 10m, VolumeStepUnits: 10m, MaxVolumeUnits: 5000m,
                CommissionPerSidePerUnitEur: 0.0m, MinimumCommissionPerSideEur: 0.0m,
                PnlConversionFeeRate: 0.0001m, AccountPreciseLeverage: 10m, DynamicLeverageTiers: commodityTiers,
                FinancingProfile: new CausalFinancingProfile(-1.4d, -0.8d),
                UsesCanonicalDailySwapSchedule: true, CanCrossClose: true, MarketIsOpened: true,
                ValidHistoryBars: 500, LastQuoteTimestampUtcMs: asOfUtcMs - 60_000L,
                StopDistanceFraction: 0.0120d, AdverseSlippageBps: 1.0d, GapFractionQ99: 0.0080m,
                ExpectedGrossEdgeBps: 22.0d, CandidateDirection: 1),

            // Crypto CFD: BTCUSD with a synthetic non-canonical swap schedule flag -> rejected fail-closed by the swap-schedule gate when required (no symbol-name hardcoding)
            new("BTCUSD", PepperstoneAssetClass.CryptoCfd, "CRYPTO",
                Bid: 90_000m, Ask: 90_050m, EurPerUnitPerPrice: 0.9259m,
                MinVolumeUnits: 0.01m, VolumeStepUnits: 0.01m, MaxVolumeUnits: 10m,
                CommissionPerSidePerUnitEur: 0.0m, MinimumCommissionPerSideEur: 0.0m,
                PnlConversionFeeRate: 0.0001m, AccountPreciseLeverage: 2m, DynamicLeverageTiers: cryptoTiers,
                FinancingProfile: new CausalFinancingProfile(-5.0d, -5.0d),
                UsesCanonicalDailySwapSchedule: false, CanCrossClose: true, MarketIsOpened: true,
                ValidHistoryBars: 500, LastQuoteTimestampUtcMs: asOfUtcMs - 60_000L,
                StopDistanceFraction: 0.0200d, AdverseSlippageBps: 2.0d, GapFractionQ99: 0.0150m,
                ExpectedGrossEdgeBps: 30.0d, CandidateDirection: 1)
        };
    }

    private static void TestMultiClassDynamicCapitalSelection(Action<bool, string> check)
    {
        var catalog = BuildRealisticPepperstoneCatalog(BaseUtcMs);
        var cfg = new DynamicUniverseEligibilityConfig();

        // 1) Benchmark 300 EUR account:
        var res300 = DynamicUniverseEligibilityEngine.Evaluate(
            new DynamicUniverseAccountState(300m, 300m, 0m, 300m, BaseUtcMs), catalog, cfg);
        check(res300.AccountStateValid, "W4B-1a: 300 EUR account state valid");
        var sel300 = res300.SelectedSymbols.Select(s => s.Symbol).ToHashSet(StringComparer.Ordinal);
        check(sel300.Contains("EURUSD") && sel300.Contains("USDCHF") && sel300.Contains("AUDUSD") && sel300.Contains("EURGBP"),
            "W4B-1b: 300 EUR dynamically admits feasible FX majors/minors beyond annual_2024_2025 (USDCHF, AUDUSD, EURGBP)");
        // Val 1C (R3 v3 §6B): the fixed per-position WCL fraction (0.035/0.06 of capital) is retired; the eligibility bound is the
        // hard room E - 0.72 x peak (300 -> 84 EUR). US500/XAUUSD stay out on MARGIN; SpotCrude (min-lot WCL 13.36 <= 84) is eligible.
        check(!sel300.Contains("US500") && !sel300.Contains("XAUUSD") && sel300.Contains("SpotCrude"),
            "W4B-1c (Val 1C): 300 EUR rejects high-notional min-lot CFDs on margin (US500, XAUUSD); SpotCrude eligible under the hard room (fixed 3.5%/6% per-position cap retired)");
        var us500_300 = res300.AllAssessments.Single(a => a.Symbol == "US500");
        check(us500_300.RejectionReason == "REJECT_UNFEASIBLE_MIN_LOT_MARGIN",
            $"W4B-1d: US500 at 300 EUR rejected by margin cap (got {us500_300.RejectionReason})");
        var crude_300 = res300.AllAssessments.Single(a => a.Symbol == "SpotCrude");
        check(crude_300.Eligible && crude_300.RejectionReason is null && crude_300.MinLotWclEur > 0m && crude_300.MinLotWclEur <= 300m - 0.72m * 300m,
            $"W4B-1e (Val 1C): SpotCrude at 300 EUR eligible, min-lot WCL {crude_300.MinLotWclEur:0.####} <= hard room 84 (got {crude_300.RejectionReason ?? "<eligible>"})");
        var btc_300 = res300.AllAssessments.Single(a => a.Symbol == "BTCUSD");
        check(btc_300.RejectionReason == "REJECT_UNSUPPORTED_SWAP_SCHEDULE",
            $"W4B-1f: BTCUSD rejected by non-canonical swap schedule without symbol hardcoding (got {btc_300.RejectionReason})");

        // 2) Smaller 150 EUR account (tighter WCL & margin):
        var res150 = DynamicUniverseEligibilityEngine.Evaluate(
            new DynamicUniverseAccountState(150m, 150m, 0m, 150m, BaseUtcMs), catalog, cfg);
        var sel150 = res150.SelectedSymbols.Select(s => s.Symbol).ToHashSet(StringComparer.Ordinal);
        check(sel150.Contains("AUDUSD"),
            "W4B-1g: 150 EUR still admits ultra-low-notional AUDUSD");
        var eur150 = res150.AllAssessments.Single(a => a.Symbol == "EURUSD");
        check(sel150.Contains("EURUSD") && eur150.MinLotWclEur <= 150m - 0.72m * 150m,
            $"W4B-1h (Val 1C): 150 EUR admits EURUSD - min-lot WCL {eur150.MinLotWclEur:0.####} <= hard room 42 (the retired 3.5% per-position budget no longer locks it out)");

        // 3) Larger 2000 EUR account (dynamic expansion across asset classes!):
        var res2000 = DynamicUniverseEligibilityEngine.Evaluate(
            new DynamicUniverseAccountState(2000m, 2000m, 0m, 2000m, BaseUtcMs), catalog, cfg);
        var sel2000 = res2000.SelectedSymbols.Select(s => s.Symbol).ToHashSet(StringComparer.Ordinal);
        check(sel2000.Contains("US500") && sel2000.Contains("XAUUSD") && sel2000.Contains("SpotCrude"),
            "W4B-1i: 2000 EUR dynamically unlocks US500, XAUUSD, and SpotCrude without code changes");
        check(sel2000.Count > sel300.Count && sel300.Count > sel150.Count,
            $"W4B-1j: eligible universe expands monotonically with capital ({sel150.Count} < {sel300.Count} < {sel2000.Count})");
    }

    private static void TestDynamicLeverageTiersAndMinimumCommission(Action<bool, string> check)
    {
        // Tiered DynamicLeverage test: existing notional pushes new 0.01 lot into lower-leverage bracket (30x -> 10x),
        // making margin 3x higher than flat leverage would assume!
        var tiers = new[]
        {
            new DynamicLeverageTierSpec(1_200m, 30m),
            new DynamicLeverageTierSpec(5_000m, 10m)
        };
        var baseSpec = new DynamicUniverseSymbolSpec(
            "EURUSD", PepperstoneAssetClass.FxMajor, "USD",
            Bid: 1.0800m, Ask: 1.0802m, EurPerUnitPerPrice: 0.9259m,
            MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 10_000_000m,
            CommissionPerSidePerUnitEur: 0.000026m, MinimumCommissionPerSideEur: 0.01m,
            PnlConversionFeeRate: 0.0001m, AccountPreciseLeverage: 30m, DynamicLeverageTiers: tiers,
            FinancingProfile: new CausalFinancingProfile(-0.5d, -0.5d),
            UsesCanonicalDailySwapSchedule: true, CanCrossClose: true, MarketIsOpened: true,
            ValidHistoryBars: 300, LastQuoteTimestampUtcMs: BaseUtcMs - 10_000L,
            StopDistanceFraction: 0.0035d, AdverseSlippageBps: 0.3d, GapFractionQ99: 0.0015m,
            ExpectedGrossEdgeBps: 15.0d, CandidateDirection: 1, ExistingSymbolNotionalEur: 0m);

        var acct = new DynamicUniverseAccountState(300m, 300m, 0m, 300m, BaseUtcMs);
        var resTier1 = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { baseSpec });
        var a1 = resTier1.AllAssessments[0];
        check(a1.Eligible && a1.EffectiveLeverage == 30m,
            $"W4B-2a: tier-1 notional uses 30x leverage (got {a1.EffectiveLeverage})");

        var pushedSpec = baseSpec with { ExistingSymbolNotionalEur = 1_500m }; // wholly inside tier 2 (10x)!
        var resTier2 = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { pushedSpec });
        var a2 = resTier2.AllAssessments[0];
        check(a2.EffectiveLeverage == 10m && a2.MinLotMarginEur > a1.MinLotMarginEur * 2.9m,
            $"W4B-2b: existing notional in tier 2 drops effective leverage to 10x and triples margin (lev={a2.EffectiveLeverage}, m1={a1.MinLotMarginEur:F2}, m2={a2.MinLotMarginEur:F2})");

        var straddleSpec = baseSpec with { ExistingSymbolNotionalEur = 700m }; // straddles 1200 EUR bracket (500 EUR @ 30x + ~500 EUR @ 10x -> ~15x)
        var resStraddle = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { straddleSpec });
        var aStraddle = resStraddle.AllAssessments[0];
        check(aStraddle.EffectiveLeverage > 10m && aStraddle.EffectiveLeverage < 30m,
            $"W4B-2b2: straddling notional produces exact blended tiered leverage between 10x and 30x (lev={aStraddle.EffectiveLeverage:F2})");

        // MinimumCommissionPerSide test at small volume:
        // At 1000 EUR notional, MinimumCommissionPerSideEur = 1.50 EUR -> 3.00 EUR round-trip = 30 bps!
        // With spread ~1.85 bps + swap 0.5 bps + slippage 0.3 bps -> TotalCostBps ~32.65 bps > ExpectedGrossEdgeBps (15 bps) -> REJECTED!
        var highMinCommSpec = baseSpec with { MinimumCommissionPerSideEur = 1.50m };
        var resMinComm = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { highMinCommSpec });
        var aComm = resMinComm.AllAssessments[0];
        check(!aComm.Eligible && aComm.RejectionReason == "REJECT_NON_POSITIVE_NET_EDGE" && aComm.RoundTripCommissionBps > 29.0d,
            $"W4B-2c: MinimumCommissionPerSide dominates small-lot CostBps and rejects negative NET edge (commBps={aComm.RoundTripCommissionBps:F2}, reason={aComm.RejectionReason})");
    }

    private static void TestFailClosedAdversarialInputs(Action<bool, string> check)
    {
        var acct = new DynamicUniverseAccountState(300m, 300m, 0m, 300m, BaseUtcMs);
        var valid = BuildRealisticPepperstoneCatalog(BaseUtcMs)[0];

        // NaN gross edge
        var rNanEdge = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { ExpectedGrossEdgeBps = double.NaN } });
        check(!rNanEdge.AllAssessments[0].Eligible && rNanEdge.AllAssessments[0].RejectionReason == "REJECT_NON_FINITE_SPEC",
            "W4B-3a: NaN ExpectedGrossEdgeBps fails closed");

        // Infinity swap
        var rInfSwap = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { FinancingProfile = new CausalFinancingProfile(double.NegativeInfinity, 0d) } });
        check(!rInfSwap.AllAssessments[0].Eligible && rInfSwap.AllAssessments[0].RejectionReason == "REJECT_NON_FINITE_SPEC",
            "W4B-3b: Infinity SwapLongBpsPerDay fails closed");

        // Crossed spread (Ask < Bid) and zero spread (Ask == Bid)
        var rCrossed = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { Bid = 1.0805m, Ask = 1.0800m } });
        check(!rCrossed.AllAssessments[0].Eligible && rCrossed.AllAssessments[0].RejectionReason == "REJECT_ZERO_OR_CROSSED_SPREAD",
            "W4B-3c: Crossed quote (Ask < Bid) fails closed");
        var rZeroSpread = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { Bid = 1.0800m, Ask = 1.0800m } });
        check(rZeroSpread.AllAssessments[0].Eligible && rZeroSpread.AllAssessments[0].RejectionReason != "REJECT_ZERO_OR_CROSSED_SPREAD" &&
              rZeroSpread.AllAssessments[0].RejectionReason != "REJECT_ILLIQUID_SPREAD",
            "W4B-3d (Track A PR-A1 R2): valid zero-spread Razor quote (Ask == Bid > 0) is Eligible");
        var rZeroBid = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { Bid = 0m, Ask = 1.0800m } });
        var rZeroBoth = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { Bid = 0m, Ask = 0m } });
        var rNegBid = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { Bid = -1.08m, Ask = 1.0800m } });
        check(!rZeroBid.AllAssessments[0].Eligible && rZeroBid.AllAssessments[0].RejectionReason == "REJECT_ZERO_OR_CROSSED_SPREAD" &&
              !rZeroBoth.AllAssessments[0].Eligible && rZeroBoth.AllAssessments[0].RejectionReason == "REJECT_ZERO_OR_CROSSED_SPREAD" &&
              !rNegBid.AllAssessments[0].Eligible && rNegBid.AllAssessments[0].RejectionReason == "REJECT_ZERO_OR_CROSSED_SPREAD",
            "W4B-3d2 (Track A PR-A1 R2): non-positive Bid/Ask quotes fail closed (decimal quotes cannot be NaN; NaN specs covered by W4B-3a/3b)");

        // Duplicate leverage tiers -> fail closed
        var dupTiers = new[] { new DynamicLeverageTierSpec(10_000m, 30m), new DynamicLeverageTierSpec(10_000m, 20m) };
        var rDupTiers = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { DynamicLeverageTiers = dupTiers } });
        check(!rDupTiers.AllAssessments[0].Eligible && rDupTiers.AllAssessments[0].RejectionReason == "REJECT_INVALID_DYNAMIC_LEVERAGE_TIERS",
            "W4B-3e: Duplicate DynamicLeverage tier thresholds fail closed");

        // Duplicate symbol names -> fail closed on both
        var rDupSym = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid, valid });
        check(rDupSym.SelectedSymbols.Count == 0 && rDupSym.AllAssessments.All(a => a.RejectionReason == "REJECT_DUPLICATE_SYMBOL"),
            "W4B-3f: Duplicate symbols in catalog fail closed");

        // Equity below DD floor (e.g. peak 300, equity 215 <= 216 floor)
        var rBelowFloor = DynamicUniverseEligibilityEngine.Evaluate(
            new DynamicUniverseAccountState(215m, 300m, 0m, 215m, BaseUtcMs), new[] { valid });
        check(rBelowFloor.SelectedSymbols.Count == 0 && rBelowFloor.AllAssessments[0].RejectionReason == "REJECT_EQUITY_AT_OR_BELOW_DD_FLOOR",
            "W4B-3g: Equity at or below continuous DD floor (0.72 * Peak) fails closed");

        // Invalid account state (Peak < Equity)
        var rBadAcct = DynamicUniverseEligibilityEngine.Evaluate(
            new DynamicUniverseAccountState(350m, 300m, 0m, 350m, BaseUtcMs), new[] { valid });
        check(!rBadAcct.AccountStateValid && rBadAcct.SelectedSymbols.Count == 0,
            "W4B-3h: Invalid account state (Peak < Equity) fails closed");

        // Unknown asset class
        var rUnknownClass = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { AssetClass = PepperstoneAssetClass.Unknown } });
        check(!rUnknownClass.AllAssessments[0].Eligible && rUnknownClass.AllAssessments[0].RejectionReason == "REJECT_INELIGIBLE_ASSET_CLASS",
            "W4B-3i: Unknown asset class fails closed");
    }

    private static void TestPermutationInvarianceAndDeterminism(Action<bool, string> check)
    {
        var acct = new DynamicUniverseAccountState(2000m, 2000m, 0m, 2000m, BaseUtcMs);
        var catalog = BuildRealisticPepperstoneCatalog(BaseUtcMs);
        var reversed = catalog.AsEnumerable().Reverse().ToList();
        var rotated = catalog.Skip(3).Concat(catalog.Take(3)).ToList();

        var r1 = DynamicUniverseEligibilityEngine.Evaluate(acct, catalog);
        var r2 = DynamicUniverseEligibilityEngine.Evaluate(acct, reversed);
        var r3 = DynamicUniverseEligibilityEngine.Evaluate(acct, rotated);

        var seq1 = string.Join(",", r1.SelectedSymbols.Select(s => $"{s.Symbol}:{s.RiskAdjustedNetScore:R}"));
        var seq2 = string.Join(",", r2.SelectedSymbols.Select(s => $"{s.Symbol}:{s.RiskAdjustedNetScore:R}"));
        var seq3 = string.Join(",", r3.SelectedSymbols.Select(s => $"{s.Symbol}:{s.RiskAdjustedNetScore:R}"));

        check(seq1 == seq2 && seq2 == seq3 && r1.SelectedSymbols.Count >= 6,
            "W4B-4a: Selection order and scores are bit-for-bit invariant to input permutation");
    }

    private static void TestZeroLookaheadAndCrossMarketDiversification(Action<bool, string> check)
    {
        var acct = new DynamicUniverseAccountState(300m, 300m, 0m, 300m, BaseUtcMs);
        var valid = BuildRealisticPepperstoneCatalog(BaseUtcMs)[0];

        // Future quote timestamp (> asOfUtcMs) must be rejected fail-closed!
        var rFuture = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { LastQuoteTimestampUtcMs = BaseUtcMs + 1L } });
        check(!rFuture.AllAssessments[0].Eligible && rFuture.AllAssessments[0].RejectionReason == "REJECT_FUTURE_QUOTE_LOOKAHEAD",
            "W4B-5a: Future quote timestamp (> asOfUtcMs) rejected fail-closed (zero look-ahead)");

        // Stale quote (> MaxQuoteAgeMs) rejected
        var rStale = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { LastQuoteTimestampUtcMs = BaseUtcMs - 7_200_000L } });
        check(!rStale.AllAssessments[0].Eligible && rStale.AllAssessments[0].RejectionReason == "REJECT_STALE_QUOTE",
            "W4B-5b: Stale quote rejected fail-closed");

        // Cross-market EWMA correlation diversification penalty:
        // Build 3 identical-edge symbols where SYM_A & SYM_B are strongly correlated (+1) and SYM_C is orthogonal.
        var cm = new CrossMarketIntelligenceEngine(new CrossMarketConfig { MinCorrelationObservations = 10 });
        double pA = 100d, pB = 100d, pC = 100d;
        for (var t = 0; t < 40; t++)
        {
            var rAB = (t % 2 == 0 ? 0.01d : -0.008d) + (t % 3 == 0 ? 0.004d : -0.002d);
            var rC = (t % 4 < 2 ? 0.009d : -0.009d); // orthogonal wave
            pA *= (1d + rAB);
            pB *= (1d + rAB);
            pC *= (1d + rC);
            var ts = BaseUtcMs - (40 - t) * 3_600_000L;
            cm.OnTimestampClosed(ts, new[]
            {
                new CrossMarketBar("SYM_A", "fx", ts, (decimal)pA),
                new CrossMarketBar("SYM_B", "fx", ts, (decimal)pB),
                new CrossMarketBar("SYM_C", "fx", ts, (decimal)pC)
            });
        }

        var symA = valid with { Symbol = "SYM_A", ExpectedGrossEdgeBps = 15.0d };
        var symB = valid with { Symbol = "SYM_B", ExpectedGrossEdgeBps = 15.0d };
        var symC = valid with { Symbol = "SYM_C", ExpectedGrossEdgeBps = 15.0d };

        var resDiv = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { symA, symB, symC }, crossMarket: cm);
        check(resDiv.SelectedSymbols.Count == 3 && resDiv.SelectedSymbols[0].Symbol == "SYM_C",
            $"W4B-5c: Cross-market EWMA correlation penalizes correlated pair (SYM_A/SYM_B) and ranks orthogonal SYM_C first (top={resDiv.SelectedSymbols[0].Symbol}, corrC={resDiv.SelectedSymbols[0].AverageAbsoluteCorrelation:F3})");
    }

    private static void TestAuditR1Regressions(Action<bool, string> check)
    {
        var acct = new DynamicUniverseAccountState(300m, 300m, 0m, 300m, BaseUtcMs);
        var valid = BuildRealisticPepperstoneCatalog(BaseUtcMs)[0];

        // R1-M1 (W6): Future lookahead via CrossMarketIntelligenceEngine must fail closed
        var futureCm = new CrossMarketIntelligenceEngine(new CrossMarketConfig { MinCorrelationObservations = 2 });
        futureCm.OnTimestampClosed(BaseUtcMs + 3_600_000L, new[]
        {
            new CrossMarketBar("EURUSD", "fx", BaseUtcMs + 3_600_000L, 1.0900m)
        });
        var rFutureCm = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid }, crossMarket: futureCm);
        check(!rFutureCm.AccountStateValid && rFutureCm.AccountFailureReason == "REJECT_FUTURE_CROSSMARKET_LOOKAHEAD" && rFutureCm.SelectedSymbols.Count == 0,
            $"W4B-R1-M1: CrossMarket with future timestamp fails closed (reason={rFutureCm.AccountFailureReason})");

        // R1-M2 (W7): Invalid MaxSpreadBpsByClass (NaN / negative / Unknown) must fail closed, no silent fallback
        var badClassCapCfg1 = new DynamicUniverseEligibilityConfig
        {
            MaxSpreadBpsByClass = new Dictionary<PepperstoneAssetClass, double> { [PepperstoneAssetClass.FxMajor] = double.NaN }
        };
        var rBadCap1 = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid }, badClassCapCfg1);
        check(!rBadCap1.AccountStateValid && rBadCap1.AccountFailureReason == "REJECT_INVALID_CONFIG_CLASS_SPREAD_CAP",
            $"W4B-R1-M2a: NaN MaxSpreadBpsByClass fails closed (reason={rBadCap1.AccountFailureReason})");

        var badClassCapCfg2 = new DynamicUniverseEligibilityConfig
        {
            MaxSpreadBpsByClass = new Dictionary<PepperstoneAssetClass, double> { [PepperstoneAssetClass.IndexCfd] = -5.0d }
        };
        var rBadCap2 = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid }, badClassCapCfg2);
        check(!rBadCap2.AccountStateValid && rBadCap2.AccountFailureReason == "REJECT_INVALID_CONFIG_CLASS_SPREAD_CAP",
            $"W4B-R1-M2b: Negative MaxSpreadBpsByClass fails closed (reason={rBadCap2.AccountFailureReason})");

        // R1-M3 (W8): MinExpectedNetBps < 0 rejected in config; and if RequirePositiveExpectedNetEdge=false with negative edge, correlation penalizes rather than rewards
        var negMinCfg = new DynamicUniverseEligibilityConfig { MinExpectedNetBps = -5.0d };
        var rNegMin = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid }, negMinCfg);
        check(!rNegMin.AccountStateValid && rNegMin.AccountFailureReason == "REJECT_INVALID_CONFIG_THRESHOLDS",
            $"W4B-R1-M3a: Negative MinExpectedNetBps fails closed (reason={rNegMin.AccountFailureReason})");

        var cm = new CrossMarketIntelligenceEngine(new CrossMarketConfig { MinCorrelationObservations = 10 });
        double pA = 100d, pB = 100d, pC = 100d;
        for (var t = 0; t < 40; t++)
        {
            var rAB = (t % 2 == 0 ? 0.01d : -0.008d) + (t % 3 == 0 ? 0.004d : -0.002d);
            var rC = (t % 4 < 2 ? 0.009d : -0.009d);
            pA *= (1d + rAB);
            pB *= (1d + rAB);
            pC *= (1d + rC);
            var ts = BaseUtcMs - (40 - t) * 3_600_000L;
            cm.OnTimestampClosed(ts, new[]
            {
                new CrossMarketBar("SYM_A", "fx", ts, (decimal)pA),
                new CrossMarketBar("SYM_B", "fx", ts, (decimal)pB),
                new CrossMarketBar("SYM_C", "fx", ts, (decimal)pC)
            });
        }
        var negEdgeCfg = new DynamicUniverseEligibilityConfig { RequirePositiveExpectedNetEdge = false };
        var rNegScore = DynamicUniverseEligibilityEngine.Evaluate(
            acct,
            new[]
            {
                valid with { Symbol = "SYM_A", ExpectedGrossEdgeBps = 1.0d },
                valid with { Symbol = "SYM_B", ExpectedGrossEdgeBps = 1.0d },
                valid with { Symbol = "SYM_C", ExpectedGrossEdgeBps = 1.0d }
            },
            negEdgeCfg,
            cm);
        check(rNegScore.SelectedSymbols.Count == 3 &&
              rNegScore.SelectedSymbols[0].Symbol == "SYM_C" &&
              rNegScore.SelectedSymbols[0].RiskAdjustedNetScore > rNegScore.SelectedSymbols[1].RiskAdjustedNetScore,
            $"W4B-R1-M3b: Negative-edge correlation penalty ranks orthogonal SYM_C above correlated SYM_A/SYM_B (top={rNegScore.SelectedSymbols[0].Symbol})");

        // R1-M4 (W9b / W9c): Extreme AsOfUtcMs and huge HorizonHours fail closed without throwing ArgumentOutOfRangeException
        var rHugeTs = DynamicUniverseEligibilityEngine.Evaluate(
            new DynamicUniverseAccountState(300m, 300m, 0m, 300m, 300_000_000_000_000L), new[] { valid });
        check(!rHugeTs.AccountStateValid && rHugeTs.AccountFailureReason == "REJECT_INVALID_ACCOUNT_STATE",
            $"W4B-R1-M4a: Extreme AsOfUtcMs fails closed without exception (reason={rHugeTs.AccountFailureReason})");

        var rHugeHorizonSpec = DynamicUniverseEligibilityEngine.Evaluate(
            acct, new[] { valid with { HorizonHours = int.MaxValue } });
        check(!rHugeHorizonSpec.AllAssessments[0].Eligible && rHugeHorizonSpec.AllAssessments[0].RejectionReason == "REJECT_INVALID_SPEC",
            $"W4B-R1-M4b: Huge spec HorizonHours fails closed without exception (reason={rHugeHorizonSpec.AllAssessments[0].RejectionReason})");

        var rHugeHorizonCfg = DynamicUniverseEligibilityEngine.Evaluate(
            acct, new[] { valid }, new DynamicUniverseEligibilityConfig { DefaultHorizonHours = 100_000 });
        check(!rHugeHorizonCfg.AccountStateValid && rHugeHorizonCfg.AccountFailureReason == "REJECT_INVALID_CONFIG_BOUNDS",
            $"W4B-R1-M4c: Huge config DefaultHorizonHours fails closed (reason={rHugeHorizonCfg.AccountFailureReason})");

        // R1-m1 (W2): Whitespace-padded symbol/factor rejected and deduplicated against trimmed twin
        var rPadded = DynamicUniverseEligibilityEngine.Evaluate(
            acct, new[] { valid with { Symbol = " EURUSD " }, valid with { Symbol = "EURUSD" } });
        check(rPadded.SelectedSymbols.Count == 0 &&
              rPadded.AllAssessments.Any(a => a.RejectionReason == "REJECT_UNNORMALIZED_METADATA") &&
              rPadded.AllAssessments.Any(a => a.RejectionReason == "REJECT_DUPLICATE_SYMBOL"),
            "W4B-R1-m1: Whitespace-padded symbol rejected as unnormalized and blocks trimmed duplicate");

        // R1-m2 (W10 / W11): CanCrossClose=false, PnlConversionFeeRate >= 1m, and FreeMarginEur > EquityEur fail closed
        var rNoCross = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { CanCrossClose = false } });
        check(!rNoCross.AllAssessments[0].Eligible && rNoCross.AllAssessments[0].RejectionReason == "REJECT_CANNOT_CROSS_CLOSE",
            $"W4B-R1-m2a: CanCrossClose=false fails closed by default (reason={rNoCross.AllAssessments[0].RejectionReason})");

        var rHugeFee = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { valid with { PnlConversionFeeRate = 1.0m } });
        check(!rHugeFee.AllAssessments[0].Eligible && rHugeFee.AllAssessments[0].RejectionReason == "REJECT_INVALID_SPEC",
            $"W4B-R1-m2b: PnlConversionFeeRate >= 1.0 fails closed (reason={rHugeFee.AllAssessments[0].RejectionReason})");

        var rBadMarginAcct = DynamicUniverseEligibilityEngine.Evaluate(
            new DynamicUniverseAccountState(300m, 300m, 100m, 5000m, BaseUtcMs), new[] { valid });
        check(!rBadMarginAcct.AccountStateValid && rBadMarginAcct.AccountFailureReason == "REJECT_INVALID_ACCOUNT_STATE",
            $"W4B-R1-m2c: FreeMarginEur > EquityEur fails closed (reason={rBadMarginAcct.AccountFailureReason})");
    }
}
