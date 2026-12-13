using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core;
public sealed record LedgerConditionalPositionValuation(string PositionId,string Symbol,int Side,decimal Units,
    decimal? FloatingAfterExitCostsEur,decimal? MarginEur,LedgerQuote? Mark,string Status);

public sealed record LedgerModeledMarginEvidence(long At,decimal? RecordedEntryMarginFloorEur,
    decimal? CurrentModeledMarginEur,int HeldPositions,int PendingIntents,
    bool CurrentBrokerMarginCertified=false,bool FreeMarginCertified=false);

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
        var before=Summary(at);
        return before with {LiquidationEquityEur=equity,UsedMarginEur=margin,FreeMarginEur=equity-margin};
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
