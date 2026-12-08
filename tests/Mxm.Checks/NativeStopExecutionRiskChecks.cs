using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

public static class NativeStopExecutionRiskChecks
{
    static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true,
        NumberHandling=JsonNumberHandling.AllowReadingFromString,WriteIndented=true};
    sealed record Fill(string Id,string Kind,long At,decimal Price,int Side,decimal Units,decimal Stop,
        decimal ReservedRisk,long RequestedAt,LedgerQuote Quote,bool NativeStop=false,long NativeTriggerAt=0);
    sealed record Trigger(string Id,string Kind,long At,bool CoverageComplete,bool AmbiguousTimestamp);
    sealed record Book(string Policy,int Cost,Fill[] Fills,LedgerClosedFragment[] Closed,Trigger[] NativeProtectionReceipts);
    sealed record Episode(string Source,string Policy,int Cost,Fill Entry,Fill Exit,LedgerClosedFragment Closed,Trigger? Trigger);
    sealed record Attribution(string Source,string Policy,int Cost,string Identity,string Symbol,bool NativeStop,
        decimal ReserveOverrun,decimal QuoteMovement,decimal ExtraSlippage,decimal Fx,decimal Commission,decimal Funding,
        decimal StopToActual,decimal ReserveMinusStop,decimal IdentityError);
    sealed record Validation(string Source,string Policy,int Cost,string Identity,string Symbol,long At,
        int? DistinctTriggers,int? Days,decimal BaselineAdditionalDownside,decimal? EmpiricalAdditionalDownside,
        decimal RealizedPriceCostAdditionalDownside,bool? ExceededEmpiricalPriceCostReserve,
        decimal? GapAllowance,bool FullAllInReserveCertified=false);

    public static void Run(Action<bool,string> check)
    {
        const long day=86400000L,at=4*day;
        NativeStopExecutionObservation Obs(long trigger,decimal exit)=>new("S","X",1,2,trigger,trigger+100L,95m,exit,0m,0m,true,true);
        var a=Obs(day,94m);var b=Obs(2*day,93m);var duplicate=Obs(day,94.5m);var future=Obs(at,1m);
        var estimate=NativeStopExecutionRisk.Estimate(new[]{a,b,duplicate,future},"S","X",1,2,at,2,2);
        check(estimate is {DistinctTriggers:2,MaturityDays:2}&&estimate.MatchedEvents.Contains(a)&&
            estimate.WorstObservedExecutionGapFraction==2m/95m,"stop execution risk deduplicates common market triggers and excludes future fills");
        check(NativeStopExecutionRisk.Estimate(new[]{a,duplicate},"S","X",1,2,at,2,2) is null,
            "alternative portfolio duplication cannot create empirical execution support");
        var mark=new LedgerQuote("X",at,99m,100m,1m,1m,0m,0m,1m){LiquidationSlippagePerSide=0m};
        var held=new LedgerPosition("P","X",1,2m,100m,day,0m,1m,0m,mark,0m);
        var state=new NativeRemainingMoneyState(held,mark,at,at,"S",1m,1m);
        if(estimate is null)return;
        var projection=NativeStopExecutionRisk.Project(state,95m,estimate,1m,0m);
        check(projection is not null&&Math.Abs(projection.BaselineAdditionalDownside-8m)<.000000001m&&
            Math.Abs(projection.WorstProjectedAdditionalDownside-12m)<.000000001m&&
            Math.Abs(projection.ConditionalResidualReserve!.Value-13m)<.000000001m&&!projection.CertifiedLossBound,
            "causal gap reserve starts from current liquidation and includes only future funding");
        check(NativeStopExecutionRisk.Project(state,95m,estimate,null,0m) is {ConditionalResidualReserve:null},
            "unknown future financing prevents all-in stop reserve");
    }

    public static void ReadFrozen(string root,string output)
    {
        Directory.CreateDirectory(output);var episodes=new List<Episode>();
        foreach(string source in new[]{"CURRENT_EXPOSED","EARLIER_13W_EXPOSED"})
        foreach(string model in new[]{"ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"})
        foreach(string variant in new[]{"RISK","UTILITY_RISK"})
        foreach(int cost in new[]{0,2})
        {
            string policy=model+"_"+variant;
            var book=JsonSerializer.Deserialize<Book>(File.ReadAllBytes(Path.Combine(root,source,"book-"+policy+"-S"+cost+".json")),Json)!;
            if(book.Policy!=policy||book.Cost!=cost)throw new InvalidDataException("STOP_FROZEN_BOOK_IDENTITY");
            var opens=book.Fills.Where(x=>x.Kind=="OPEN_FILL").ToDictionary(x=>x.Id);
            var closes=book.Fills.Where(x=>x.Kind=="CLOSE_FILL").ToDictionary(x=>x.Id);
            var triggers=book.NativeProtectionReceipts.Where(x=>x.Kind=="NATIVE_STOP_TRIGGER").ToDictionary(x=>x.Id);
            foreach(var c in book.Closed)
            {
                var e=opens[c.PositionId];var z=closes[c.PositionId];
                if(e.At!=c.OpenedAt||z.At!=c.ClosedAt||e.Side!=z.Side||e.Units!=c.Units||z.Units!=c.Units||
                    e.Quote.Symbol!=c.Symbol||z.Quote.Symbol!=c.Symbol||e.At>=z.At||!c.CompletesRoundTrip)
                    throw new InvalidDataException("STOP_FROZEN_FILL_IDENTITY");
                episodes.Add(new(source,policy,cost,e,z,c,triggers.GetValueOrDefault(c.PositionId)));
            }
        }
        decimal SidePrice(Fill x)=>x.Side>0?x.Quote.Bid:x.Quote.Ask;
        decimal EntrySlip(Fill x)=>x.Side*(x.Price-(x.Side>0?x.Quote.Ask:x.Quote.Bid));
        decimal Planned(Fill x)=>x.Quote.LiquidationSlippagePerSide??EntrySlip(x);
        decimal Actual(Fill x)=>x.Side*(SidePrice(x)-x.Price);
        var attr=new List<Attribution>();var bank=new List<NativeStopExecutionObservation>();var valid=new List<Episode>();
        foreach(var x in episodes)
        {
            var e=x.Entry;var z=x.Exit;var c=x.Closed;
            if(e.Stop<=0m||Actual(z)<0m||Planned(e)<0m)throw new InvalidDataException("STOP_FROZEN_PRICE_DOMAIN");
            if(-c.NetEur>e.ReservedRisk)
            {
                decimal Net(decimal sidePrice,decimal slip,LedgerQuote fx,LedgerQuote fees)
                {
                    var q=fees with {EurCredit=fx.EurCredit,EurDebit=fx.EurDebit};
                    return NativeExecutableEconomics.EstimateNet(e.Quote,q,e.Side,e.Units,e.Price,sidePrice,slip);
                }
                decimal a=Net(e.Stop,Planned(e),e.Quote,e.Quote),
                    b=Net(SidePrice(z),Planned(e),e.Quote,e.Quote),
                    d=Net(SidePrice(z),Actual(z),e.Quote,e.Quote),
                    f=Net(SidePrice(z),Actual(z),z.Quote,e.Quote),
                    g=Net(SidePrice(z),Actual(z),z.Quote,z.Quote),h=g-c.FinancingEur;
                if(Math.Abs(h-c.NetEur)>.000000001m)throw new InvalidDataException("STOP_OVERRUN_MONETARY_IDENTITY");
                attr.Add(new(x.Source,x.Policy,x.Cost,c.PositionId,c.Symbol,z.NativeStop,-c.NetEur-e.ReservedRisk,
                    a-b,b-d,d-f,f-g,g-h,a-h,e.ReservedRisk+a,h-c.NetEur));
            }
            if(!z.NativeStop||x.Trigger is not {CoverageComplete:true,AmbiguousTimestamp:false} t||
                t.At!=z.NativeTriggerAt||z.RequestedAt!=t.At||e.At>=t.At||t.At>=z.At)continue;
            bank.Add(new(x.Source,c.Symbol,e.Side,x.Cost,t.At,z.At,e.Stop,SidePrice(z),Planned(e),Actual(z),true,true));
            valid.Add(x);
        }
        var groups=bank.GroupBy(x=>(x.SourceIdentity,x.Symbol,x.Side,x.CostScenario)).ToDictionary(g=>g.Key,g=>g.ToArray());
        var validations=new List<Validation>();
        foreach(var x in valid)
        {
            var e=x.Entry;var z=x.Exit;var c=x.Closed;
            var mark=e.Quote with {LiquidationSlippagePerSide=Planned(e)};
            var p=new LedgerPosition(e.Id,c.Symbol,e.Side,e.Units,e.Price,e.At,0m,e.Quote.MarginPerUnit,EntrySlip(e),e.Quote,0m);
            var state=new NativeRemainingMoneyState(p,mark,e.At,e.At,x.Source,e.Units,e.Units);
            var fit=NativeStopExecutionRisk.Estimate(groups[(x.Source,c.Symbol,e.Side,x.Cost)],x.Source,c.Symbol,e.Side,x.Cost,e.At);
            var projection=fit is null?null:NativeStopExecutionRisk.Project(state,e.Stop,fit,null,null);
            decimal current=NativeExecutableEconomics.LiquidationIncremental(mark,e.Side,e.Units,e.Price),
                baseline=NativeExecutableEconomics.EstimateNet(e.Quote,e.Quote,e.Side,e.Units,e.Price,e.Stop,Planned(e)),
                entryFee=NativeExecutableEconomics.LiquidationIncremental(mark,e.Side,e.Units,e.Price)-
                    NativeExecutableEconomics.EstimateNet(e.Quote,e.Quote,e.Side,e.Units,e.Price,SidePrice(e),Planned(e)),
                baseLoss=Math.Max(0m,current-(baseline+entryFee)),
                actual=Math.Max(0m,current-(c.NetEur+c.FinancingEur+entryFee));
            if(fit is not null&&fit.LatestAvailableAt>=e.At)throw new InvalidDataException("STOP_FUTURE_OBSERVATION");
            if(projection is not null&&Math.Abs(projection.BaselineAdditionalDownside-baseLoss)>.000000001m)
                throw new InvalidDataException("STOP_BASELINE_REFERENCE");
            validations.Add(new(x.Source,x.Policy,x.Cost,c.PositionId,c.Symbol,e.At,fit?.DistinctTriggers,fit?.MaturityDays,
                baseLoss,projection?.WorstProjectedAdditionalDownside,actual,
                projection is null?null:actual>projection.WorstProjectedAdditionalDownside,projection?.IncrementalGapAllowance));
        }
        File.WriteAllText(Path.Combine(output,"attribution.json"),JsonSerializer.Serialize(attr,Json));
        File.WriteAllText(Path.Combine(output,"prequential.json"),JsonSerializer.Serialize(validations,Json));
        var summary=new{Study="OWNER_NATIVE_STOP_EXECUTION_RESIDUAL_RISK_1",FrozenCommit="c567ee491a321b7c730650254f45aecb0aa03f82",
            Books=24,Closed=episodes.Count,NativeStopAppearances=episodes.Count(x=>x.Exit.NativeStop),
            SupportedStopAppearances=valid.Count,DistinctTriggerStrata=bank.Select(x=>(x.SourceIdentity,x.Symbol,x.Side,x.CostScenario,x.TriggerAt)).Distinct().Count(),
            Attribution=attr.GroupBy(x=>x.Cost).Select(g=>new{Cost=g.Key,Overruns=g.Count(),NativeStops=g.Count(x=>x.NativeStop),
                QuoteMovement=g.Sum(x=>x.QuoteMovement),ExtraSlippage=g.Sum(x=>x.ExtraSlippage),Fx=g.Sum(x=>x.Fx),Commission=g.Sum(x=>x.Commission),
                Funding=g.Sum(x=>x.Funding),StopToActual=g.Sum(x=>x.StopToActual),ReserveOverrun=g.Sum(x=>x.ReserveOverrun),
                ReserveMinusStop=g.Sum(x=>x.ReserveMinusStop),MaxIdentityError=g.Max(x=>Math.Abs(x.IdentityError))}).ToArray(),
            Validation=validations.GroupBy(x=>(x.Source,x.Cost)).Select(g=>new{g.Key.Source,g.Key.Cost,Rows=g.Count(),
                Forecasts=g.Count(x=>x.EmpiricalAdditionalDownside.HasValue),Unknown=g.Count(x=>!x.EmpiricalAdditionalDownside.HasValue),
                BaselineExceededOnMatched=g.Count(x=>x.EmpiricalAdditionalDownside.HasValue&&x.RealizedPriceCostAdditionalDownside>x.BaselineAdditionalDownside),
                EmpiricalExceeded=g.Count(x=>x.ExceededEmpiricalPriceCostReserve==true),
                MeanGapAllowance=g.Where(x=>x.GapAllowance.HasValue).Select(x=>x.GapAllowance).DefaultIfEmpty().Average()}).ToArray(),
            OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            ContinuousDrawdownCertified=false,IndependentConfirmation=false,FutureFundingAndFxCertified=false,AllInRiskCertified=false};
        File.WriteAllText(Path.Combine(output,"summary.json"),JsonSerializer.Serialize(summary,Json));
        Console.WriteLine(JsonSerializer.Serialize(summary));
    }
}
