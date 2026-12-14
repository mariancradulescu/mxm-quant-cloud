using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core;
public sealed record LedgerConditionalPositionValuation(string PositionId,string Symbol,int Side,decimal Units,
    decimal? FloatingAfterExitCostsEur,decimal? MarginEur,LedgerQuote? Mark,string Status);

public sealed record LedgerModeledMarginEvidence(long At,decimal? RecordedEntryMarginFloorEur,
    decimal? CurrentModeledMarginEur,int HeldPositions,int PendingIntents,
    bool CurrentBrokerMarginCertified=false,bool FreeMarginCertified=false);

// This type cannot enter the admission/settlement authority as a LedgerQuote
// or LedgerSummary. It prices only the held trade side against owned cash.
public sealed record NativeSingleSideValuationInput(string PositionId,string BookEventChainHash,long At,
    NativeResearchMonetaryScenario Scenario,NativeValuationPrefix[] TradeSideEvidence,
    NativeOriginalFxHop[] QuoteFx,NativeOriginalFxHop[]? UsdFx,NativeOriginalFxHop[]? MinimumFeeFx);
public sealed record NativeSeparatePositionMoney(string PositionId,string Symbol,int Side,decimal Units,
    decimal? FloatingAfterExitCostsEur,long? ObservedAt,string Status,string? EvidenceIdentity);
public sealed record NativeSeparateBookMoney(long At,string EventChainHash,decimal BookedCashEur,
    int Held,int Pending,NativeSeparatePositionMoney[] Positions,decimal? BookedCashPlusFloatingEur,
    bool FundingChargeAuthorityKnown)
{
    public bool AdmissionAuthorityCertified=>false;
    public bool FreeCapitalCertified=>false;
    public bool HistoricalContractCertified=>false;
    public bool ExecutionCertified=>false;
    public bool ContinuousDrawdownCertified=>false;
}

public sealed partial class NativeFundedLedger
{
    // Independent modeled margin calculation. It still requires a valid
    // current margin operand; missing liquidation evidence cannot bypass it.
    decimal ModeledUsedMargin(Dictionary<string,LedgerQuote> quotes,long at)
    {
        if(state.Positions.Values.Any(p=>p.MonetaryDomain!="MODEL_REPLAY"))
            throw new InvalidOperationException("MODEL_MARGIN_DOMAIN_UNSUPPORTED");
        return state.Positions.Values.Sum(p=>p.Units*Math.Max(p.MarginPerUnit,Quote(quotes,p.Symbol,at).MarginPerUnit));
    }

    // Exact lower bound for the existing max(entry,current) model formula,
    // NOT a current margin estimate, broker margin, or free-capital authority.
    // Includes held units until actual model settlement; pending remain
    // separate commitments in the existing capital gate.
    public LedgerModeledMarginEvidence InspectModeledHeldMargin(long at)
    {
        if(at<state.Clock)throw new ArgumentException("VALUATION_BEFORE_LEDGER_CLOCK");
        decimal? floor=null,current=null;
        if(state.MonetaryDomain=="MODEL_REPLAY"&&state.Positions.Values.All(p=>
            p.MonetaryDomain=="MODEL_REPLAY"&&p.Units>0m&&p.MarginPerUnit>0m))
        {
            floor=state.Positions.Values.Sum(p=>p.Units*p.MarginPerUnit);
            try {current=ModeledUsedMargin(state.Quotes,at);}
            catch(InvalidOperationException){}
        }
        return new(at,floor,current,state.Positions.Count,state.Pending.Count);
    }

    // Read-only restatement of a saved model book. Cash, fills, decisions,
    // event hashes and the original observed peak remain untouched.
    public LedgerSummary InspectConditionalValuation(long at,IEnumerable<LedgerQuote> marks)
    {
        var quotes=ConditionalValuationQuotes(at,marks);
        decimal? equity=null,margin=null;
        try {equity=Equity(quotes,at);}
        catch(InvalidOperationException){}
        try {margin=ModeledUsedMargin(quotes,at);}
        catch(InvalidOperationException){}
        // A recovered price cannot erase an outstanding contractual charge.
        if(!FundingChargeAuthorityKnown)equity=null;
        var before=Summary(at);
        return before with {LiquidationEquityEur=equity,UsedMarginEur=margin,FreeMarginEur=equity-margin};
    }

    // Native monetary-only consumption of witnessed one-sided observations.
    // The full quote, order, margin, peak, risk and funding authorities are
    // deliberately not overwritten. Booked cash includes only booked charges;
    // a known sum is not complete equity when any unposted funding is unknown.
    public NativeSeparateBookMoney InspectSeparateMonetaryValuation(long at,
        IEnumerable<NativeSingleSideValuationInput> evidence)
    {
        if(at<state.Clock)throw new ArgumentException("VALUATION_BEFORE_LEDGER_CLOCK");
        var inputs=evidence.ToArray();
        if(inputs.Select(x=>x.PositionId).Distinct(StringComparer.Ordinal).Count()!=inputs.Length||
            inputs.Any(x=>x.At!=at||x.BookEventChainHash!=state.EventChainHash||
                !state.Positions.ContainsKey(x.PositionId)))
            throw new ArgumentException("SINGLE_SIDE_BOOK_IDENTITY");
        var by=inputs.ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
        var rows=new List<NativeSeparatePositionMoney>();
        foreach(var p in state.Positions.Values.OrderBy(x=>x.Id,StringComparer.Ordinal))
        {
            decimal? value=null;long? observed=null;string? identity=null;
            string status="TRADE_SIDE_OR_MONETARY_OPERAND_UNKNOWN";
            if(p.MonetaryDomain=="MODEL_REPLAY"&&state.MonetaryDomain=="MODEL_REPLAY")
            {
                try
                {
                    var q=Quote(state.Quotes,p.Symbol,at);
                    value=Floating(p,q);observed=q.At;status="ORIGINAL_LEDGER_FULL_QUOTE";
                }
                catch(InvalidOperationException){}
                if(value is null&&by.TryGetValue(p.Id,out var x)&&p.EntryPrice is decimal entry&&
                    x.Scenario.CapturedContract.Symbol==p.Symbol&&
                    x.TradeSideEvidence.Length>0&&x.TradeSideEvidence.All(w=>w.Symbol==p.Symbol&&
                        w.Side==(p.Side==1?"BID":"ASK")))
                {
                    try
                    {
                        var registry=new NativeReusableValuationRegistry(x.TradeSideEvidence);
                        var prefix=registry.At(p.Symbol,p.Side==1,at);
                        if(prefix?.PriceAtCharge(at,30000L) is decimal price)
                        {
                            NativeOriginalFxRate Rate(string asset,NativeOriginalFxHop[]? hops)
                            {
                                if(hops is null||hops.Any(h=>h.AtUtcMs>at||at-h.AtUtcMs>30000L))
                                    throw new ArgumentException("SINGLE_SIDE_FX_MISSING_OR_STALE");
                                return NativeBrokerContractCosts.ComposeCausalQuoteToEur(asset,at,hops);
                            }
                            var c=x.Scenario.CapturedContract;
                            var fx=Rate(c.QuoteAsset,x.QuoteFx);
                            decimal usd=c.QuoteAsset=="USD"?fx.DebitToEur:
                                NativeBrokerContractCosts.RequiresUsdCommissionRate(c)?Rate("USD",x.UsdFx).DebitToEur:0m;
                            decimal? minimum=c.PreciseMinimumWire>0&&c.MinimumCommissionType==1&&
                                c.MinimumCommissionAsset is string asset&&asset!=c.QuoteAsset&&asset!="USD"
                                ?Rate(asset,x.MinimumFeeFx).DebitToEur:null;
                            var monetary=NativeBrokerContractCosts.DeclaredResearchSingleSideLiquidation(x.Scenario,
                                at,prefix.At,p.Side,p.Units,entry,price,p.SlippagePerSide,fx,usd,minimum);
                            value=monetary.FloatingAfterExitCostsEur;observed=prefix.At;
                            identity=NativeActionTargets.Hash(new{Book=state.EventChainHash,Position=p,Input=x,Prefix=prefix});
                            status="DECLARED_RESEARCH_TRADE_SIDE_MONEY_ONLY";
                        }
                    }
                    catch(ArgumentException){}
                    catch(OverflowException){}
                }
            }
            rows.Add(new(p.Id,p.Symbol,p.Side,p.Units,value,observed,status,identity));
        }
        decimal? total=state.MonetaryDomain=="MODEL_REPLAY"&&rows.All(x=>x.FloatingAfterExitCostsEur.HasValue)
            ?state.CashEur+rows.Sum(x=>x.FloatingAfterExitCostsEur!.Value):null;
        return new(at,state.EventChainHash,state.CashEur,state.Positions.Count,state.Pending.Count,
            rows.ToArray(),total,FundingChargeAuthorityKnown);
    }

    Dictionary<string,LedgerQuote> ConditionalValuationQuotes(long at,IEnumerable<LedgerQuote> marks)
    {
        if(at<state.Clock)throw new ArgumentException("VALUATION_BEFORE_LEDGER_CLOCK");
        var input=marks.ToArray();
        if(input.Select(q=>q.Symbol).Distinct().Count()!=input.Length||
            input.Any(q=>q.At!=at||q.Bid<=0m||q.Ask<q.Bid||q.EurCredit<=0m||
                q.EurDebit<q.EurCredit||q.MarginPerUnit<=0m||
                !state.Positions.Values.Any(p=>p.Symbol==q.Symbol)))
            throw new ArgumentException("VALUATION_MARK_CONTRACT");
        var quotes=new Dictionary<string,LedgerQuote>(state.Quotes,StringComparer.Ordinal);
        foreach(var q in input)quotes[q.Symbol]=q;
        return quotes;
    }

    // Individual floating value is incremental to already-booked cash; entry
    // fees and posted financing must not be counted a second time.
    public LedgerConditionalPositionValuation[] InspectConditionalPositions(long at,IEnumerable<LedgerQuote> marks)
    {
        var quotes=ConditionalValuationQuotes(at,marks);
        return state.Positions.Values.Select(p=>
        {
            LedgerQuote? q=null;decimal? floating=null,margin=null;
            try {q=Quote(quotes,p.Symbol,at);}
            catch(InvalidOperationException){}
            if(q is not null)
            {
                try {floating=Floating(p,q);}
                catch(InvalidOperationException){}
                if(p.MonetaryDomain=="MODEL_REPLAY")margin=p.Units*Math.Max(p.MarginPerUnit,q.MarginPerUnit);
            }
            return new LedgerConditionalPositionValuation(p.Id,p.Symbol,p.Side,p.Units,floating,margin,
                floating.HasValue?q:null,floating.HasValue&&margin.HasValue?"CONDITIONAL_MONETARY_VALUE":
                    "CONDITIONAL_MONETARY_VALUE_UNKNOWN");
        }).ToArray();
    }
}
