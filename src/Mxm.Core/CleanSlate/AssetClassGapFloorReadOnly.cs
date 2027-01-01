// R0 (MC-90): read-only public view of the Core asset-class gap floors. Changes NO behaviour and NO limit:
// every value is read from ContinuousRiskConfig (src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs).
#nullable enable

namespace Mxm.Core.CleanSlate;

public static class AssetClassGapFloorReadOnly
{
    public const string SourceFile = "src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs";
    /// <summary>Line ranges at origin/main efcc1a0c (verified by research/test_r0_feasibility_aggregates.py).</summary>
    public const string SourceLinesDefaults = "272-279";
    public const string SourceLinesClassifier = "348-366";
    public const string SourceLinesEffective = "371-376";

    public static decimal FxFloor => ContinuousRiskConfig.DefaultFxGapReserveFloor;
    public static decimal IndexFloor => ContinuousRiskConfig.DefaultIndexGapReserveFloor;
    public static decimal MetalFloor => ContinuousRiskConfig.DefaultMetalGapReserveFloor;
    public static decimal EnergyFloor => ContinuousRiskConfig.DefaultEnergyGapReserveFloor;
    public static decimal EquityFloor => ContinuousRiskConfig.DefaultEquityGapReserveFloor;
    public static decimal CryptoFloor => ContinuousRiskConfig.DefaultCryptoFlashGapReserveFloor;
    public static decimal UnknownFloor => ContinuousRiskConfig.DefaultUnknownGapReserveFloor;

    /// <summary>The canonical Core asset-class floor for (factor, symbol): same classifier as the allocator.</summary>
    public static decimal FloorFor(string? factor, string? symbol) =>
        ContinuousRiskConfig.Canonical.AssetClassGapFloor(factor, symbol);

    /// <summary>The canonical Core effective gap fraction max(declared, class floor).</summary>
    public static decimal EffectiveGapFraction(string factor, string symbol, decimal declaredGap) =>
        ContinuousRiskConfig.Canonical.EffectiveGapFraction(factor, symbol, declaredGap, true);
}
