using System;
using System.Collections.Generic;

namespace Mxm.Core;

/// <summary>
/// CURRENT original-account ProtoOASymbol tariff fields with an as-observed
/// timestamp. Not a historical contract or actual-fill certificate. This
/// adapter supplies the EXISTING NativeFundedLedger LedgerQuote/FINANCING events;
/// it does not settle cash, select models or submit any order.
/// </summary>
public sealed record NativeObservedContractTerms(
    string Symbol, string QuoteAsset, long ObservedAtUtcMs,
    decimal MinimumUnits, decimal VolumeStepUnits, decimal MaximumUnits,
    decimal LotUnits, int CommissionType, long PreciseRateWire,
    int MinimumCommissionType, long PreciseMinimumWire,
    string? MinimumCommissionAsset, int PnlConversionFeeBps,
    int? SwapCalculationType, decimal? LongSwap, decimal? ShortSwap,
    int? PipPosition, int? SwapPeriodHours, int? SwapTimeUtcMinute,
    int? TripleSwapWeekday, bool? ChargeSwapAtWeekends,
    int? SkipSwapPeriods, bool OriginalBrokerAuthenticated = true,
    bool HistoricalTariffContinuityCertified = false)
{
    // Null on legacy/explicit terms. The original decoded wire adapter alone
    // can supply the declared Proto2 default. Never infer this from null.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SwapCalculationTypeAuthority { get; init; }
}

public sealed record NativeMarketCostContext(
    long AtUtcMs, decimal Bid, decimal Ask, decimal QuoteCreditToEur,
    decimal QuoteDebitToEur, decimal UsdToEur,
    decimal? MinimumFeeAssetToEur, decimal MarginRequirementEur,
    decimal Units, decimal SlippagePerSideQuote);

public sealed record NativeCostAttribution(
    LedgerQuote Quote, decimal OneSideCommissionEur,
    decimal? FinancingSignedEur, decimal SlippageRoundTripEur,
    decimal? SpreadRoundTripEur, bool HistoricalExecutionCertified,
    string EvidenceLevel);

// A route is evidence about genuine as-of original-market BID/ASK, NOT a
// replacement market feed, broker fill or synthetic rate. Its caller must
// bind every hop to the authenticated original account source.
public sealed record NativeOriginalFxHop(
    string Symbol,string BaseAsset,string QuoteAsset,long AtUtcMs,
    decimal Bid,decimal Ask,bool OriginalBrokerAuthenticated);
public sealed record NativeOriginalFxRate(
    decimal CreditToEur,decimal DebitToEur,string[] RouteSymbols);
public sealed record NativeObservedRolloverQuote(decimal? Bid,NativeOriginalFxRate? QuoteToEur);

public static partial class NativeBrokerContractCosts
{
    /// <summary>
    /// Compose genuinely observed as-of bid/ask conversion rates into the
    /// EXISTING QuoteCreditToEur / QuoteDebitToEur ledger fields.
    /// On each leg a sale of the source asset uses BID; a purchase uses ASK.
    /// For reverse pairs the corresponding reciprocal ASK/BID is used.
    /// This accepts observed market facts only: no guessed FX, no mid-rate,
    /// no future/old quotes, no missing path and no zero-cost fallback.
    /// </summary>
    public static NativeOriginalFxRate ComposeCausalQuoteToEur(
        string quoteAsset,long decisionClockUtcMs,
        IReadOnlyList<NativeOriginalFxHop> route)
        =>ComposeQuoteToEur(quoteAsset,decisionClockUtcMs,route,true);

    public static NativeOriginalFxRate ComposeCurrentAlgoQuoteToEur(
        string quoteAsset,long decisionClockUtcMs,IReadOnlyList<NativeOriginalFxHop> route)
        =>ComposeQuoteToEur(quoteAsset,decisionClockUtcMs,route,false);

    static NativeOriginalFxRate ComposeQuoteToEur(string quoteAsset,long decisionClockUtcMs,
        IReadOnlyList<NativeOriginalFxHop> route,bool originalCustody)
    {
        if(string.IsNullOrWhiteSpace(quoteAsset)||
           decisionClockUtcMs<=0||route is null)
            throw new ArgumentException("NATIVE_FX_ROUTE_INPUT_INVALID");
        if(quoteAsset=="EUR")
        {
            if(route.Count!=0)
                throw new ArgumentException("NATIVE_FX_EUR_ROUTE_MUST_BE_EMPTY");
            return new NativeOriginalFxRate(1m,1m,Array.Empty<string>());
        }
        if(route.Count is <1 or >4)
            throw new ArgumentException("NATIVE_FX_ROUTE_MISSING_OR_EXCESSIVE");
        decimal credit=1m,debit=1m;
        string current=quoteAsset;
        var visited=new HashSet<string>(StringComparer.Ordinal){current};
        var names=new List<string>();
        foreach(var hop in route)
        {
            if(hop.OriginalBrokerAuthenticated!=originalCustody ||
               string.IsNullOrWhiteSpace(hop.Symbol) ||
               string.IsNullOrWhiteSpace(hop.BaseAsset) ||
               string.IsNullOrWhiteSpace(hop.QuoteAsset) ||
               hop.BaseAsset==hop.QuoteAsset ||
               hop.AtUtcMs<=0 || hop.AtUtcMs>decisionClockUtcMs ||
               decisionClockUtcMs-hop.AtUtcMs>60000L ||
               hop.Bid<=0m || hop.Ask<hop.Bid)
                throw new ArgumentException("NATIVE_FX_ASOF_OR_ORIGINAL_BIDASK_INVALID");
            if(hop.BaseAsset==current)
            {
                credit*=hop.Bid;
                debit*=hop.Ask;
                current=hop.QuoteAsset;
            }
            else if(hop.QuoteAsset==current)
            {
                credit/=hop.Ask;
                debit/=hop.Bid;
                current=hop.BaseAsset;
            }
            else throw new ArgumentException("NATIVE_FX_CONVERSION_CHAIN_DISCONNECTED");
            if(!visited.Add(current))
                throw new ArgumentException("NATIVE_FX_CONVERSION_ROUTE_CYCLE");
            names.Add(hop.Symbol);
        }
        if(current!="EUR" || credit<=0m || debit<credit)
            throw new ArgumentException("NATIVE_FX_CONVERSION_EUR_END_MISSING");
        return new NativeOriginalFxRate(credit,debit,names.ToArray());
    }

    const decimal Million = 1000000m;
    const decimal Wire = 100000000m;
    internal static decimal Pip(int position)
    {
        if(position<0 || position>18)
            throw new ArgumentException("NATIVE_COST_PIP_POSITION_INVALID");
        decimal value=1m;
        for(int i=0;i<position;i++)value/=10m;
        return value;
    }

    public static void Validate(NativeObservedContractTerms c,decimal units,bool requireOriginalBroker=true)
    {
        ArgumentNullException.ThrowIfNull(c);
        if(c.SwapCalculationTypeAuthority is not null &&
            (c.SwapCalculationTypeAuthority!="PROTO2_DECLARED_DEFAULT_PIPS_FROM_ORIGINAL_WIRE" ||
             !c.OriginalBrokerAuthenticated || c.SwapCalculationType!=0))
            throw new ArgumentException("NATIVE_SWAP_DEFAULT_AUTHORITY_INVALID");
        if((requireOriginalBroker && !c.OriginalBrokerAuthenticated) || string.IsNullOrWhiteSpace(c.Symbol) ||
            string.IsNullOrWhiteSpace(c.QuoteAsset) || c.ObservedAtUtcMs<=0 ||
            c.MinimumUnits<=0 || c.VolumeStepUnits<=0 || c.LotUnits<=0 ||
            c.MaximumUnits<c.MinimumUnits || units<c.MinimumUnits ||
            units>c.MaximumUnits || (units-c.MinimumUnits)%c.VolumeStepUnits!=0 ||
            c.CommissionType is <1 or >4 || c.MinimumCommissionType is <1 or >2 ||
            c.PreciseRateWire<0 || c.PreciseMinimumWire<0 ||
            c.PnlConversionFeeBps<0 || c.PnlConversionFeeBps>=10000 ||
            (c.PreciseMinimumWire>0 && c.MinimumCommissionType==1 && string.IsNullOrWhiteSpace(c.MinimumCommissionAsset)))
            throw new ArgumentException("NATIVE_COST_CONTRACT_OR_VOLUME_UNVERIFIED");
    }
    static decimal CommissionPerUnit(NativeObservedContractTerms c, decimal price,
        decimal quoteToEur,decimal usdToEur)
    {
        decimal rate=c.PreciseRateWire/Wire;
        return c.CommissionType switch
        {
            1 => (rate/Million)*price*quoteToEur, // USD/million USD notional
            2 => (rate/c.LotUnits)*usdToEur,       // USD per lot
            3 => (c.PreciseRateWire/100000m/100m)*price*quoteToEur,
            4 => (rate/c.LotUnits)*quoteToEur,     // quote currency per lot
            _ => throw new ArgumentException("NATIVE_COST_UNKNOWN_COMMISSION_TYPE")
        };
    }
    // Exact original Open API contract path remains strictly authenticated.
    public static NativeCostAttribution Quote(
        NativeObservedContractTerms c,NativeMarketCostContext q,
        long? holdingOpenedAt=null,int? side=null,bool executionIsBuy=true)
        =>Price(c,q,holdingOpenedAt,side,executionIsBuy,true);

    public static NativeCostAttribution QuoteBothDirections(
        NativeObservedContractTerms c,NativeMarketCostContext q)
        =>Price(c,q,null,null,true,true,bothDirections:true);

    public static NativeCostAttribution QuoteCurrentAlgoBothDirections(
        NativeObservedContractTerms c,NativeMarketCostContext q)
    {
        if(c.OriginalBrokerAuthenticated)
            throw new ArgumentException("ALGO_CURRENT_CONTRACT_PROVENANCE_MISMATCH");
        return Price(c,q,null,null,true,false,bothDirections:true);
    }

    // Held observation has no new-entry capital authority. Zero margin here is
    // an explicit unavailable-capital sentinel, not a free margin estimate.
    // The identical directional costs and FX operands are still required.
    public static LedgerQuote QuoteCurrentAlgoHeldBothDirections(
        NativeObservedContractTerms c,NativeMarketCostContext q)
    {
        if(c.OriginalBrokerAuthenticated || q.MarginRequirementEur!=0m)
            throw new ArgumentException("ALGO_HELD_MONETARY_ONLY_DOMAIN");
        return Price(c,q,null,null,true,false,bothDirections:true,allowZeroMargin:true).Quote;
    }

    // cTrader Algo Symbol fields have NOT been cryptographically authenticated
    // against the original Pepperstone Open API account contract. Never set the
    // original-account flag to true just to obtain a conditional research price.
    public static NativeCostAttribution QuoteCurrentAlgo(
        NativeObservedContractTerms c,NativeMarketCostContext q,
        long? holdingOpenedAt=null,int? side=null,bool executionIsBuy=true)
    {
        if(c.OriginalBrokerAuthenticated)
            throw new ArgumentException("ALGO_CURRENT_CONTRACT_PROVENANCE_MISMATCH");
        return Price(c,q,holdingOpenedAt,side,executionIsBuy,false);
    }

    public static bool RequiresUsdCommissionRate(NativeObservedContractTerms c) =>
        (c.CommissionType==2 && c.PreciseRateWire>0) ||
        (c.PreciseMinimumWire>0 && c.MinimumCommissionType==1 &&
         c.MinimumCommissionAsset=="USD" && c.QuoteAsset!="USD");

    private static NativeCostAttribution Price(NativeObservedContractTerms c,
        NativeMarketCostContext q,long? holdingOpenedAt,int? side,
        bool executionIsBuy,bool requireOriginalBroker,bool bothDirections=false,bool allowZeroMargin=false)
    {
        Validate(c,q.Units,requireOriginalBroker);
        if(q.AtUtcMs<=0 || q.Bid<=0 || q.Ask<q.Bid ||
            q.QuoteCreditToEur<=0 || q.QuoteDebitToEur<q.QuoteCreditToEur ||
            q.UsdToEur<0 || q.MarginRequirementEur<0 || (!allowZeroMargin && q.MarginRequirementEur==0) ||
            q.SlippagePerSideQuote<0 ||
            (q.MinimumFeeAssetToEur is decimal x && x<=0))
            throw new ArgumentException("NATIVE_COST_QUOTE_OR_ROUTE_INVALID");
        if(RequiresUsdCommissionRate(c) && q.UsdToEur==0m)
            throw new ArgumentException("NATIVE_COST_USD_COMMISSION_ROUTE_UNKNOWN");
        // Preserve signed FX conversion and conversion fee explicitly within
        // existing LedgerQuote EurCredit/EurDebit; never add spread to bid/ask.
        // Open API ProtoOASymbol.pnlConversionFeeRate applies only if quote
        // asset differs from deposit asset. This adapter's deposit is EUR.
        // See https://help.ctrader.com/open-api/model-messages/
        decimal pnl=c.QuoteAsset=="EUR"?0m:q.PnlConversionRate(c.PnlConversionFeeBps);
        decimal credit=q.QuoteCreditToEur*(1-pnl);
        decimal debit=q.QuoteDebitToEur*(1+pnl);
        decimal feeAssetToEur=c.PreciseMinimumWire==0 ? 0m :
            c.MinimumCommissionType==2 ? q.QuoteDebitToEur :
            c.MinimumCommissionAsset==c.QuoteAsset ? q.QuoteDebitToEur :
            c.MinimumCommissionAsset=="USD" ? q.UsdToEur :
            q.MinimumFeeAssetToEur ?? throw new ArgumentException("NATIVE_COST_MINIMUM_FX_ROUTE_UNKNOWN");
        decimal floor=(c.PreciseMinimumWire/Wire)*feeAssetToEur;
        // Commission follows actual proposed execution SIDE: buy at ASK,
        // sell at BID. Critical for percentage-of-notional broker tariffs.
        // Distinct from spread, already in the executable price.
        decimal executablePrice=executionIsBuy?q.Ask:q.Bid;
        decimal perUnit=CommissionPerUnit(c,executablePrice,q.QuoteDebitToEur,q.UsdToEur);
        var ledgerQuote=new LedgerQuote(c.Symbol,q.AtUtcMs,q.Bid,q.Ask,
            credit,debit,perUnit,floor,q.MarginRequirementEur/q.Units);
        if(bothDirections && (c.CommissionType is 1 or 3) && c.PreciseRateWire>0)
            ledgerQuote=ledgerQuote with {SellFeePerUnit=CommissionPerUnit(c,q.Bid,q.QuoteDebitToEur,q.UsdToEur)};
        decimal fee=Math.Max(perUnit*q.Units,floor);
        decimal spread=(q.Ask-q.Bid)*q.Units*((credit+debit)/2m);
        decimal? funding=null;
        if(holdingOpenedAt is long start && side is int orientation)
            funding=FinancingCore(c,start,q.AtUtcMs,orientation,q.Units,q.QuoteCreditToEur,q.QuoteDebitToEur,requireOriginalBroker,q.Bid,null);
        return new(ledgerQuote,fee,funding,
            2m*q.SlippagePerSideQuote*q.Units*((credit+debit)/2m),
            spread,false,requireOriginalBroker?
            "ORIGINAL_ACCOUNT_CURRENT_CONTRACT_CONDITIONAL_COST":
            "CTRADER_ALGO_CURRENT_CONDITIONAL_UNATTESTED_NOT_ORIGINAL_ACCOUNT");
    }

    public static decimal? SignedFinancing(NativeObservedContractTerms c,
        long openedAt,long closedAt,int side,decimal units,
        decimal quoteCreditToEur,decimal quoteDebitToEur,
        decimal? referenceBid = null,int? priceDigits = null)
        =>FinancingCore(c,openedAt,closedAt,side,units,quoteCreditToEur,quoteDebitToEur,true,referenceBid,priceDigits);

    public static decimal? SignedFinancingCurrentAlgo(NativeObservedContractTerms c,
        long openedAt,long closedAt,int side,decimal units,
        decimal quoteCreditToEur,decimal quoteDebitToEur,
        decimal? referenceBid = null,int? priceDigits = null)
    {
        if(c.OriginalBrokerAuthenticated)
            throw new ArgumentException("ALGO_CURRENT_CONTRACT_PROVENANCE_MISMATCH");
        return FinancingCore(c,openedAt,closedAt,side,units,quoteCreditToEur,quoteDebitToEur,false,referenceBid,priceDigits);
    }

    private static decimal? FinancingCore(NativeObservedContractTerms c,
        long openedAt,long closedAt,int side,decimal units,
        decimal quoteCreditToEur,decimal quoteDebitToEur,bool requireOriginalBroker,
        decimal? referenceBid = null,int? priceDigits = null)
    {
        Validate(c,units,requireOriginalBroker);
        if(side is not (-1 or 1) || openedAt<0 || closedAt<openedAt ||
            quoteCreditToEur<=0 || quoteDebitToEur<quoteCreditToEur)
            throw new ArgumentException("NATIVE_COST_FINANCING_INPUT");
        // Any non-zero crossing must use original contract charge time, never
        // a generic UTC midnight. Supports genuine 24h PIPS (0), PERCENTAGE (1), and POINTS (2) schedules.
        if(c.SwapPeriodHours!=24 || c.SwapTimeUtcMinute is not int minute ||
           minute<0 || minute>=1440 || c.ChargeSwapAtWeekends is not bool weekends)
            return null;
        long first=NextScheduledSwapCharge(c,openedAt)!.Value;
        if(first>closedAt)return 0m;
        if(c.SwapCalculationType is not (0 or 1 or 2) ||
           c.TripleSwapWeekday is not (>=1 and <=7) || c.SkipSwapPeriods is not (>=0) ||
           (side>0?c.LongSwap:c.ShortSwap) is not decimal swap)
            return null;
        if(c.SwapCalculationType==0 && c.PipPosition is not (>=0 and <=18))
            return null;
        if(c.SwapCalculationType==1 && referenceBid is not >0m)
            return null;
        if(c.SwapCalculationType==2 && priceDigits is not (>=0 and <=18))
            return null;
        // Legacy fixed-FX projection has no account precision or dated
        // charge-price route. Keep its narrow conditional scope and horizon;
        // share the charge clock and signed raw arithmetic, not settlement claims.
        const long day=86_400_000L;
        if(closedAt-first>=40L*day || first-openedAt>40L*day ||
            first+(closedAt-first)/day*day-openedAt>40L*day)return null;
        var clocks=ConditionalSwapChargeClocks(c,openedAt,closedAt,side,openedAt);
        if(clocks is null)return null;
        decimal signed=0m;
        foreach(long charge in clocks)
        {
            decimal? amount=ConditionalRawSwap(c,charge,side,units,referenceBid,priceDigits);
            if(amount is null)return null;
            signed+=amount.Value*(amount.Value>=0m?quoteCreditToEur:quoteDebitToEur);
        }
        return signed;
    }

    // Spotware public server model, ProtoSwapCalculationType. Inputs are dated
    // account and market observations. This calculates a conditional scenario,
    // without asserting the tariff or the conversion actually charged.
    // The same calendar drives monetary settlement and recovery planning.
    // Null is unsupported; an empty array proves only conditional no charge.
    public static long[]? ObservedDailySwapChargeClocks(NativeObservedContractTerms terms,long from,long through,
        int side,decimal units,bool? accountSwapFree,long? economicOpenedAt=null)
    {
        Validate(terms,units);
        if(from<=0||through<from||side is not (1 or -1))
            throw new ArgumentException("NATIVE_DAILY_SWAP_INPUT_INVALID");
        long opened=economicOpenedAt??from;
        if(opened<=0||opened>from)throw new ArgumentException("NATIVE_SWAP_ORIGINAL_OPEN");
        if(terms.ObservedAtUtcMs>opened||accountSwapFree is not false)return null;
        return ConditionalSwapChargeClocks(terms,from,through,side,opened);
    }

    private static long[]? ConditionalSwapChargeClocks(NativeObservedContractTerms terms,
        long from,long through,int side,long opened)
    {
        // A zero explicitly reported for a documented calculation type is
        // invariant under a finite count of charges. Conditional tariff only;
        // absence of rate/type or swap-free account is not a zero witness.
        if(terms.SwapCalculationType is 0 or 1 or 2&&
            (side>0?terms.LongSwap:terms.ShortSwap)==0m)return Array.Empty<long>();
        if(NextScheduledSwapCharge(terms,from) is not long first)return null;
        if(first>through)return Array.Empty<long>();
        if(terms.ChargeSwapAtWeekends is not bool weekends||
            terms.SkipSwapPeriods is not int skip||skip<0)return null;
        long interval=terms.SwapPeriodHours!.Value*3_600_000L;
        long daySlots=86_400_000L/interval,weekSlots=7L*daySlots;
        // Count initial eligible rollovers already consumed in the economic
        // position, not in this accounting window. Weekends excluded by the
        // observed contract never consume an exemption.
        if(opened<from&&skip>0)
        {
            long originalFirst=NextScheduledSwapCharge(terms,opened)!.Value;
            if(originalFirst<=from)
            {
                long periods=(from-originalFirst)/interval+1L;
                long consumed=weekends?periods:(periods/weekSlots)*5L*daySlots;
                if(!weekends)
                    for(long j=0;j<periods%weekSlots;j++)
                    {
                        var d=DateTimeOffset.FromUnixTimeMilliseconds(originalFirst+j*interval).DayOfWeek;
                        if(d is not (DayOfWeek.Saturday or DayOfWeek.Sunday))consumed++;
                    }
                skip=(int)Math.Max(0L,skip-consumed);
            }
        }
        var clocks=new List<long>();
        for(long charge=first;charge<=through;charge+=interval)
        {
            var weekday=DateTimeOffset.FromUnixTimeMilliseconds(charge).DayOfWeek;
            if(!weekends&&weekday is (DayOfWeek.Saturday or DayOfWeek.Sunday))continue;
            if(skip>0){skip--;continue;}
            // Track A PR-A1 (A3): a zero rate is a no-charge witness only for a known calculation type.
            if(terms.TripleSwapWeekday is not (>=0 and <=7)||terms.SwapCalculationType is not (0 or 1 or 2)||
                (side>0?terms.LongSwap:terms.ShortSwap) is not decimal swap)return null;
            if(swap!=0m)clocks.Add(charge);
        }
        return clocks.ToArray();
    }

    // Track A PR-A1 (A3): explicit day-count basis of SwapCalculationType=1 (percentage p.a.).
    // Spotware/cTrader percentage swap: price * rate% / 365 per charge (ACT/365 fixed); one authority for Core and Cloud.
    public const decimal PercentageSwapDayCountBasis=365m;

    /// <summary>
    /// Track A PR-A1 (A3): single canonical per-unit, per-charge swap amount in QUOTE currency (before triple multiplier).
    /// 0 = pips (swap * pipSize), 1 = percentage (bid * swap / 100 / PercentageSwapDayCountBasis), 2 = points (swap * pointSize).
    /// Null when the type is unknown or a required input is missing/non-positive (fail-closed, never an invented zero).
    /// </summary>
    public static decimal? SwapAmountPerUnitQuote(int calculationType,decimal swap,decimal? bid,decimal? pipSize,decimal? pointSize)
        =>calculationType switch
        {
            0 when pipSize is >0m=>swap*pipSize.Value,
            1 when bid is >0m=>bid.Value*swap/100m/PercentageSwapDayCountBasis,
            2 when pointSize is >0m=>swap*pointSize.Value,
            _=>null
        };

    public static decimal? ObservedDailySwapEur(NativeObservedContractTerms terms,long from,long through,
        int side,decimal units,bool? accountSwapFree,int? accountType,int? moneyDigits,int? priceDigits,
        Func<long,NativeObservedRolloverQuote> quoteAt,long? economicOpenedAt=null)
        =>ObservedDailySwapEur(terms,from,through,side,units,accountSwapFree,accountType,moneyDigits,priceDigits,
            quoteAt,economicOpenedAt,SwapAccrualRounding.PerChargeMoneyDigits);

    /// <summary>
    /// Track A PR-A1 (A3): ExactFractional accumulates every rollover without per-charge decimal.Round(..., moneyDigits),
    /// so sub-cent min-lot rollovers (e.g. ETHUSD 4h schedule) are never truncated to 0.00 in economic research accrual.
    /// PerChargeMoneyDigits keeps the broker-ledger settlement reading (half-up per charge) used by ledger parity checks.
    /// </summary>
    public static decimal? ObservedDailySwapEur(NativeObservedContractTerms terms,long from,long through,
        int side,decimal units,bool? accountSwapFree,int? accountType,int? moneyDigits,int? priceDigits,
        Func<long,NativeObservedRolloverQuote> quoteAt,long? economicOpenedAt,SwapAccrualRounding rounding)
    {
        if(rounding is not (SwapAccrualRounding.PerChargeMoneyDigits or SwapAccrualRounding.ExactFractional))
            throw new ArgumentException("NATIVE_SWAP_ROUNDING_INVALID");
        var clocks=ObservedDailySwapChargeClocks(terms,from,through,side,units,accountSwapFree,economicOpenedAt);
        if(clocks is null)return null;
        decimal total=0m;
        foreach(long charge in clocks)
        {
            if(accountType is not (0 or 1)||moneyDigits is not (>=0 and <=18))return null;
            var quote=quoteAt(charge);
            if(quote.QuoteToEur is not {CreditToEur:>0m,DebitToEur:>0m} fx||
                fx.DebitToEur<fx.CreditToEur)return null;
            decimal? amount=ConditionalRawSwap(terms,charge,side,units,quote.Bid,priceDigits);
            if(amount is null)return null;
            var eur=amount.Value*(amount.Value>=0m?fx.CreditToEur:fx.DebitToEur);
            total+=rounding==SwapAccrualRounding.ExactFractional?eur
                :decimal.Round(eur,moneyDigits.Value,MidpointRounding.AwayFromZero);
        }
        return total;
    }

    private static decimal? ConditionalRawSwap(NativeObservedContractTerms terms,long charge,
        int side,decimal units,decimal? bid,int? priceDigits)
    {
        var weekday=DateTimeOffset.FromUnixTimeMilliseconds(charge).DayOfWeek;
        int iso=weekday==DayOfWeek.Sunday?7:(int)weekday;
        if(terms.SwapPeriodHours!=24&&(terms.SwapCalculationType==1||terms.TripleSwapWeekday==iso))
            return null;
        if((side>0?terms.LongSwap:terms.ShortSwap) is not decimal swap)return null;
        if(terms.SwapCalculationType is not int calcType)return null;
        decimal? perUnit=SwapAmountPerUnitQuote(calcType,swap,bid,
            terms.PipPosition is >=0 and <=18?Pip(terms.PipPosition.Value):null,
            priceDigits is >=0 and <=18?Pip(priceDigits.Value):null);
        return perUnit is null?null:perUnit.Value*units*(iso==terms.TripleSwapWeekday?3m:1m);
    }

    public static long? NextScheduledSwapCharge(NativeObservedContractTerms terms,long fromExclusive)
    {
        if(fromExclusive<0||terms.SwapPeriodHours is not int hours||hours<=0||24%hours!=0||
            terms.SwapTimeUtcMinute is not (>=0 and <1440))return null;
        // Track A PR-A1 (A3): with 24 % hours == 0 the schedule is a continuous
        // grid of period 'hours' anchored at SwapTime, so daily-reset and
        // continuous-phase readings coincide on phase = SwapTime mod period
        // (actual 4h/22:00 case -> 02,06,10,14,18,22 UTC). No refusal needed.
        long interval=hours*3_600_000L;
        long phaseMinute=terms.SwapTimeUtcMinute.Value%(hours*60);
        long dayStart=fromExclusive/86_400_000L*86_400_000L;
        long first=dayStart+phaseMinute*60_000L;
        if(first>fromExclusive)return first;
        long next=first+((fromExclusive-first)/interval+1)*interval;
        return next<dayStart+86_400_000L?next:first+86_400_000L;
    }

    // Reuse the EXISTING native money ledger's FINANCING event; research facts
    // remain model-only and do not simulate broker cash transactions.
    public static LedgerEvent FinancingFact(string eventId,string positionId,
        NativeObservedContractTerms contract,long clock,int side,decimal units,
        long openedAt,decimal quoteCreditToEur,decimal quoteDebitToEur,
        string evidenceHash,LedgerQuote[] freshQuotes)
    {
        decimal? signed=SignedFinancing(contract,openedAt,clock,side,units,
            quoteCreditToEur,quoteDebitToEur);
        if(signed is not decimal cash)
            throw new InvalidOperationException("NATIVE_COST_FINANCING_NOT_CERTIFIED");
        return new(eventId,clock,"FINANCING",positionId,contract.Symbol,side,
            units,0,0,0,0,0,0,0,"CONTRACT_TERMS_CONDITIONAL_MODEL",
            evidenceHash,freshQuotes,cash);
    }
    static decimal PnlConversionRate(this NativeMarketCostContext q,int bps)=>
        bps/10000m;
}

/// <summary>Track A PR-A1 (A3): how per-rollover swap amounts are accumulated.</summary>
public enum SwapAccrualRounding
{
    /// <summary>Broker-ledger settlement reading: each charge rounded half-up to account money digits.</summary>
    PerChargeMoneyDigits=0,
    /// <summary>Economic accrual: exact fractional decimal sum, no per-charge rounding.</summary>
    ExactFractional=1,
}
