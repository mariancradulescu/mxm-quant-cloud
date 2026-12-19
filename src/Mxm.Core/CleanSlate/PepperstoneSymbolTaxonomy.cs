// MXM W5 Core-Replay-Cloud Parity (SEM-M2): Single Canonical Pepperstone Symbol Taxonomy.
//
// Maps ANY Pepperstone Europe Razor (EUR hedged) symbol deterministically to its real
// PepperstoneAssetClass, correlated Risk Factor (so FactorRiskCap enforces real correlation
// limits instead of being bypassed by Factor = symbolName), and QuoteCurrency / IsEurQuoted
// (for PnL conversion fee accounting).
//
// Pure C# .NET 10, stateless, zero LocalStorage, zero I/O, AccessRights.None compatible.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public sealed record PepperstoneSymbolClassification(
    string NormalizedSymbol,
    PepperstoneAssetClass AssetClass,
    string AssetClassName,
    string Factor,
    string QuoteCurrency,
    bool IsEurQuoted);

public static class PepperstoneSymbolTaxonomy
{
    private static readonly HashSet<string> MajorCurrencies = new(StringComparer.Ordinal)
    {
        "EUR", "USD", "GBP", "JPY", "CHF", "AUD", "NZD", "CAD"
    };

    private static readonly HashSet<string> KnownFiatCurrencies = new(StringComparer.Ordinal)
    {
        "EUR", "USD", "GBP", "JPY", "CHF", "AUD", "NZD", "CAD",
        "SEK", "NOK", "DKK", "PLN", "CZK", "HUF", "SGD", "HKD",
        "MXN", "ZAR", "TRY", "CNH", "CNY", "ILS", "THB"
    };

    private static readonly HashSet<string> MetalSymbols = new(StringComparer.Ordinal)
    {
        "XAUUSD", "XAUEUR", "XAUAUD", "XAUGBP", "XAUCHF", "XAUJPY",
        "XAGUSD", "XAGEUR", "XAGAUD", "XPTUSD", "XPDUSD", "XCUUSD",
        "GOLD", "SILVER", "COPPER", "PLATINUM", "PALLADIUM"
    };

    private static readonly HashSet<string> EnergySymbols = new(StringComparer.Ordinal)
    {
        "SPOTCRUDE", "WTI", "USOIL", "UKOIL", "BRENT", "SPOTBRENT",
        "NATGAS", "XTIUSD", "XBRUSD", "XNGUSD", "CRUDE", "GASOLINE"
    };

    private static readonly Dictionary<string, string> IndexQuoteCurrency = new(StringComparer.Ordinal)
    {
        ["US500"] = "USD", ["SPX500"] = "USD", ["US30"] = "USD", ["WS30"] = "USD",
        ["NAS100"] = "USD", ["USTEC"] = "USD", ["US2000"] = "USD", ["VIX"] = "USD",
        ["GER40"] = "EUR", ["DE40"] = "EUR", ["GER30"] = "EUR", ["DE30"] = "EUR",
        ["FRA40"] = "EUR", ["EU50"] = "EUR", ["EUSTX50"] = "EUR", ["ESP35"] = "EUR",
        ["IT40"] = "EUR", ["NETH25"] = "EUR",
        ["UK100"] = "GBP",
        ["SWI20"] = "CHF",
        ["JPN225"] = "JPY", ["JP225"] = "JPY",
        ["AUS200"] = "AUD",
        ["HK50"] = "HKD", ["CN50"] = "USD"
    };

    private static readonly HashSet<string> CryptoBases = new(StringComparer.Ordinal)
    {
        "BTC", "ETH", "LTC", "XRP", "SOL", "ADA", "DOT", "DOGE",
        "BNB", "AVAX", "LINK", "BCH", "UNI", "MATIC", "POL", "XLM", "ATOM", "TON"
    };

    public static PepperstoneSymbolClassification Classify(string? symbol, string? explicitQuoteAsset = null)
    {
        if (string.IsNullOrWhiteSpace(symbol))
        {
            return new PepperstoneSymbolClassification(
                NormalizedSymbol: string.Empty,
                AssetClass: PepperstoneAssetClass.Unknown,
                AssetClassName: "UNKNOWN",
                Factor: "UNKNOWN",
                QuoteCurrency: string.Empty,
                IsEurQuoted: false);
        }

        var normalized = NormalizeSymbolCore(symbol);
        var explicitQuote = string.IsNullOrWhiteSpace(explicitQuoteAsset)
            ? null
            : explicitQuoteAsset.Trim().ToUpperInvariant();

        // 1. Metals
        if (MetalSymbols.Contains(normalized) ||
            (normalized.Length == 6 && (normalized.StartsWith("XAU", StringComparison.Ordinal) ||
                                        normalized.StartsWith("XAG", StringComparison.Ordinal) ||
                                        normalized.StartsWith("XPT", StringComparison.Ordinal) ||
                                        normalized.StartsWith("XPD", StringComparison.Ordinal))))
        {
            var quote = explicitQuote ?? (normalized.Length == 6 ? normalized.Substring(3, 3) : "USD");
            return Build(normalized, PepperstoneAssetClass.MetalCfd, "METAL_CFD", "METALS", quote);
        }

        // 2. Energy
        if (EnergySymbols.Contains(normalized))
        {
            var quote = explicitQuote ?? "USD";
            return Build(normalized, PepperstoneAssetClass.EnergyCfd, "ENERGY_CFD", "ENERGY", quote);
        }

        // 3. Equity Indices
        if (IndexQuoteCurrency.TryGetValue(normalized, out var idxQuote))
        {
            return Build(normalized, PepperstoneAssetClass.IndexCfd, "INDEX_CFD", "EQUITY_INDEX", explicitQuote ?? idxQuote);
        }

        // 4. Crypto CFDs (e.g., BTCUSD, ETHUSD, BTCEUR, SOLUSD)
        if (normalized.Length >= 6)
        {
            var suffix3 = normalized.Substring(normalized.Length - 3, 3);
            var prefix = normalized.Substring(0, normalized.Length - 3);
            if ((suffix3 == "USD" || suffix3 == "EUR" || suffix3 == "GBP" || suffix3 == "AUD") &&
                CryptoBases.Contains(prefix))
            {
                return Build(normalized, PepperstoneAssetClass.CryptoCfd, "CRYPTO_CFD", "CRYPTO", explicitQuote ?? suffix3);
            }
        }

        // 5. FX Majors & FX Minors/Crosses (6-char ISO currency pair)
        if (normalized.Length == 6)
        {
            var baseCcy = normalized.Substring(0, 3);
            var quoteCcy = normalized.Substring(3, 3);
            if (KnownFiatCurrencies.Contains(baseCcy) && KnownFiatCurrencies.Contains(quoteCcy))
            {
                var quote = explicitQuote ?? quoteCcy;
                var isMajor = MajorCurrencies.Contains(baseCcy) && MajorCurrencies.Contains(quoteCcy) &&
                              (baseCcy == "USD" || quoteCcy == "USD");
                if (isMajor)
                {
                    return Build(normalized, PepperstoneAssetClass.FxMajor, "FX_MAJOR", "FX_USD", quote);
                }

                var crossFactor = (baseCcy == "JPY" || quoteCcy == "JPY")
                    ? "FX_JPY_CROSS"
                    : (baseCcy == "EUR" || quoteCcy == "EUR")
                        ? "FX_EUR_CROSS"
                        : (baseCcy == "GBP" || quoteCcy == "GBP")
                            ? "FX_GBP_CROSS"
                            : "FX_CROSS";
                return Build(normalized, PepperstoneAssetClass.FxMinorOrCross, "FX_CROSS", crossFactor, quote);
            }
        }

        // 6. Single-stock / Equity CFD fallback (never "LIVE_BROKER" and never raw symbol as Factor)
        var fallbackQuote = explicitQuote ?? InferEquityQuoteFromSuffix(symbol);
        return Build(normalized, PepperstoneAssetClass.EquityCfd, "EQUITY_CFD", "EQUITY_SINGLE", fallbackQuote);
    }

    private static PepperstoneSymbolClassification Build(
        string normalizedSymbol,
        PepperstoneAssetClass assetClass,
        string assetClassName,
        string factor,
        string quoteCurrency)
    {
        var q = string.IsNullOrWhiteSpace(quoteCurrency) ? "USD" : quoteCurrency.Trim().ToUpperInvariant();
        return new PepperstoneSymbolClassification(
            NormalizedSymbol: normalizedSymbol,
            AssetClass: assetClass,
            AssetClassName: assetClassName,
            Factor: factor,
            QuoteCurrency: q,
            IsEurQuoted: string.Equals(q, "EUR", StringComparison.Ordinal));
    }

    private static string NormalizeSymbolCore(string raw)
    {
        var s = raw.Trim().ToUpperInvariant();
        // R1-m2: Strip common broker feed suffixes (., -, _, +) e.g. EURUSD.r, EURUSD_RAW, EURUSD_i, XAUUSD+, US500_m.
        var sep = s.IndexOfAny(new[] { '.', '-', '_', '+' });
        if (sep > 0)
            s = s.Substring(0, sep);
        var slash = s.Replace("/", string.Empty, StringComparison.Ordinal);
        return slash;
    }

    private static string InferEquityQuoteFromSuffix(string raw)
    {
        var upper = raw.Trim().ToUpperInvariant();
        if (upper.EndsWith(".DE", StringComparison.Ordinal) ||
            upper.EndsWith(".FR", StringComparison.Ordinal) ||
            upper.EndsWith(".NL", StringComparison.Ordinal) ||
            upper.EndsWith(".ES", StringComparison.Ordinal) ||
            upper.EndsWith(".IT", StringComparison.Ordinal) ||
            upper.EndsWith(".EU", StringComparison.Ordinal))
            return "EUR";
        if (upper.EndsWith(".UK", StringComparison.Ordinal) || upper.EndsWith(".LN", StringComparison.Ordinal))
            return "GBP";
        return "USD";
    }
}
