using System.Collections.ObjectModel;
namespace Mxm.Core;

// Generated from the verified immutable replay-source receipt, not symbol-name inference.
// Exact names are scoped to the captured Pepperstone LIVE EUR broker family.
// The actual current server/account-wide taxonomy and cross-capture conflicts
// have not been independently established. Unknown symbols stay unknown.
public static class NativeOfficialAssetClasses
{
    public const string SourceSha256="8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4";
    public const string OriginalReceiptSha256="e5d8708b7eaed2abd8ee3cbc68607f14cf18e6a8d0ffbaef9511f4255e554e3b";
    public const long SourceAcquiredAt=1795850634148L;
    public const long PreparedSourceArtifact=15271737592L;
    public const long ReceiptArtifact=15936277909L;
    public static IReadOnlyDictionary<string,string> Captured {get;}=
        new ReadOnlyDictionary<string,string>(new Dictionary<string,string>(StringComparer.Ordinal)
        {
            ["AAPL.US"]="US Equities",
            ["AAPL.US-24"]="US Equities",
            ["AAXJ.US"]="ETFs",
            ["ACWI.US"]="ETFs",
            ["ADM.GB"]="GB Equities",
            ["AIXAd.DE"]="DE Equities",
            ["AMD.US"]="US Equities",
            ["AML.GB"]="GB Equities",
            ["AT1d.DE"]="DE Equities",
            ["AUDJPY"]="Forex (Spot)",
            ["AUDUSD"]="Forex (Spot)",
            ["AUS200"]="Indices (Spot)",
            ["BRF.US"]="ETFs",
            ["BTCUSD"]="Crypto Currency (Spot)",
            ["CADJPY"]="Forex (Spot)",
            ["CN50"]="Indices (Spot)",
            ["Coffee"]="Commodities (Cash)",
            ["Copper"]="Commodities (Cash)",
            ["Corn"]="Commodities (Cash)",
            ["Cotton"]="Commodities (Cash)",
            ["DOTUSD"]="Crypto Currency (Spot)",
            ["EIDO.US"]="ETFs",
            ["ETHUSD"]="Crypto Currency (Spot)",
            ["EURJPY"]="Forex (Spot)",
            ["EURUSD"]="Forex (Spot)",
            ["EURX"]="Currency Index (Spot)",
            ["FXPO.GB"]="GB Equities",
            ["GBPJPY"]="Forex (Spot)",
            ["GBPUSD"]="Forex (Spot)",
            ["GER40"]="Indices (Spot)",
            ["GER40-F"]="Forwards - Indices",
            ["GOOG.US-24"]="US Equities",
            ["Gasoline"]="Energies (Spot)",
            ["HK50"]="Indices (Spot)",
            ["HK50-F"]="Forwards - Indices",
            ["III.GB"]="GB Equities",
            ["JPN225"]="Indices (Spot)",
            ["JPN225-F"]="Forwards - Indices",
            ["KR200-PERP"]="Perpetual Index",
            ["LTCUSD"]="Crypto Currency (Spot)",
            ["NAS100"]="Indices (Spot)",
            ["NZDUSD"]="Forex (Spot)",
            ["NatGas"]="Energies (Spot)",
            ["SNAP.US-24"]="US Equities",
            ["SpotBrent"]="Energies (Spot)",
            ["SpotCrude"]="Energies (Spot)",
            ["Sugar"]="Commodities (Cash)",
            ["TRUMPUSD"]="Crypto Currency (Spot)",
            ["UK100"]="Indices (Spot)",
            ["US500"]="Indices (Spot)",
            ["USDCAD"]="Forex (Spot)",
            ["USDCHF"]="Forex (Spot)",
            ["USDJPY"]="Forex (Spot)",
            ["USDX"]="Currency Index (Spot)",
            ["USDX-F"]="Forwards - Indices",
            ["USTN2YR-F"]="Forwards - Treasuries",
            ["WTOIL-PERP"]="Perpetual Commodity",
            ["XAGUSD"]="Metals (Spot)",
            ["XAUUSD"]="Metals (Spot)",
            ["XAUUSD-F"]="Forwards - Commodities",
            ["XPDUSD"]="Metals (Spot)",
        });
    public static string? ResolveCaptured(string symbol)=>Captured.TryGetValue(symbol,out var c)?c:null;
    public static string? ResolveLiveDiagnostic(string symbol,string broker,bool isLive,string currency,long at)
        =>isLive&&currency=="EUR"&&at>=SourceAcquiredAt&&broker.Contains("Pepperstone",StringComparison.OrdinalIgnoreCase)
            ?ResolveCaptured(symbol):null;
}
