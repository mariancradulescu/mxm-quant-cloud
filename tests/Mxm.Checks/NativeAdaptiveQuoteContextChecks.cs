using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;
public static class NativeAdaptiveQuoteContextChecks
{
    static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true,
        NumberHandling=JsonNumberHandling.AllowReadingFromString,WriteIndented=true};
    const long Day=86400000L;
    public static void Run(Action<bool,string> check)
    {
        NativeStopQuoteWitness W(long t,int cost,decimal bid,decimal ask)=>new("S","X",1,cost,t,t+1,95m,
            99m,100m,bid,ask,cost/2m,(ask-bid)*cost/2m,true,true);
        var a=W(Day,0,94m,95m);var b=W(2*Day,2,93m,94m);
        var duplicate=a with {OriginalCost=2,PlannedSlip=1m,ActualSlip=1m};
        var future=W(3*Day,2,1m,2m);
        var fit=NativeStopQuoteScenarioRisk.Fit(new[]{a,b,duplicate,future},"S","X",1,2,3*Day,true,2,2);
        check(fit is {Triggers:2,Days:2}&&fit.LatestAvailableAt<3*Day,"quote scenario union counts market triggers once and excludes future");
        check(NativeStopQuoteScenarioRisk.Fit(new[]{a,b},"S","X",1,2,3*Day,false,2,2) is null,
            "quote union can add support without altering cost strata");
        check(!NativeStopQuoteScenarioRisk.ModelWitness(b with {ActualSlip=0m}),"scenario quote transfer needs witnessed exact slippage formula");
        check(NativeStopQuoteScenarioRisk.Fit(new[]{a,b,duplicate with {ExitBid=93m,ActualSlip=2m}},"S","X",1,2,3*Day,true,2,2) is null,
            "contradictory same-clock quotes cannot create support");
        var mark=new LedgerQuote("X",3*Day,99m,100m,1m,1m,0m,0m,1m){LiquidationSlippagePerSide=1m};
        var held=new LedgerPosition("P","X",1,2m,100m,Day,0m,1m,0m,mark,0m);
        var state=new NativeRemainingMoneyState(held,mark,3*Day,3*Day,"S",1m,1m);
        if(fit is not null)
        {
            var p=NativeStopQuoteScenarioRisk.Project(state,95m,fit,null,0m);
            check(p is {BaselineDownside:8m,PriceCostDownside:12m,ConditionalAllInReserve:null}&&!p.CertifiedLossBound,
                "same witness reprices S2 spread at current stop and preserves unknown funding");
            check(NativeStopQuoteScenarioRisk.Project(state with {EvidenceIdentity="OTHER"},95m,fit,0m,0m) is null,
                "quote projection cannot transfer across unidentified sources");
        }
        NativeContextForecast F(string id,long at,decimal c)=>new("S","K","Local",id,at,-1m,-1m,c);
        var rows=new[]{new NativeContextFeedback(F("A",Day,1m),Day+1,2m),
            new NativeContextFeedback(F("B",2*Day,1m),2*Day+1,3m),
            new NativeContextFeedback(F("F",3*Day-2,-10m),3*Day,-100m)};
        var current=F("C",3*Day,1m);
        var c=NativeRemainingContextAdaptation.Fit(rows,current,2,2,2);
        check(c is {Clocks:2,Days:2,UtilityPrediction:>0m,UtilityDisagreementDays:2}&&c.LatestAvailableAt<current.At,
            "context utility uses only mature matched sign disagreement days");
        check(NativeRemainingContextAdaptation.Fit(rows.Select(r=>r with {ObservedAdvantage=-2m}),current,2,2,2)
            is {UtilityChoice:"PRIOR",UtilityPrediction:-1m},"destabilizing contextual decisions fall back to prior");
        check(NativeRemainingContextAdaptation.Fit(rows,current with {RecipeKey="OTHER"},2,2,2)
            is {Clocks:0,UtilityChoice:"PRIOR"},"context cannot transfer across unmatched contract/action recipe");
    }
    sealed record Fill(string Id,string Kind,long At,decimal Price,int Side,decimal Units,decimal Stop,
        decimal ReservedRisk,long RequestedAt,LedgerQuote Quote,bool NativeStop=false,long NativeTriggerAt=0);
    sealed record Trigger(string Id,string Kind,long At,bool CoverageComplete,bool AmbiguousTimestamp);
    sealed record Book(string Policy,int Cost,Fill[] Fills,LedgerClosedFragment[] Closed,Trigger[] NativeProtectionReceipts);
    sealed record Episode(string Source,string Policy,int Cost,Fill Entry,Fill Exit,LedgerClosedFragment Closed,Trigger Trigger);
    sealed record OldRisk(string Source,string Policy,int Cost,string Identity,string Symbol,long At,
        decimal BaselineAdditionalDownside,decimal? EmpiricalAdditionalDownside,decimal RealizedPriceCostAdditionalDownside,
        bool? ExceededEmpiricalPriceCostReserve);
    sealed record RiskResult(string Source,string Policy,int Cost,string Identity,string Symbol,int Side,long At,long TriggerAt,
        long FillAt,bool ExactCostWitness,decimal Baseline,decimal Actual,decimal? OldProjection,
        NativeStopQuoteProjection? SameCost,NativeStopQuoteProjection? Pooled,
        decimal? OldResidual,decimal? QuoteBeyondOldProjection,decimal? SlippageIncrement,decimal? FxIncrement,decimal? FeeIncrement);
    sealed record Score(string Source,int Cost,string Symbol,int Side,int Horizon,string Identity,long At,string Info,
        NativePooledRemainingEstimate? Estimate,decimal? ObservedAdvantage,long? AvailableAt);
    sealed record ContextResult(string Source,int Cost,string Symbol,int Side,int Horizon,string Identity,long At,string Info,
        decimal Prior,decimal Geometry,decimal Context,decimal? Observed,NativeContextAdaptation Exploratory,
        NativeContextAdaptation InheritedSupport);
    static T Read<T>(string file)=>JsonSerializer.Deserialize<T>(File.ReadAllBytes(file),Json)!;
    static void Write(string file,object o)=>File.WriteAllText(file,JsonSerializer.Serialize(o,Json));
    public static void ReadFrozen(string books,string oldRisk,string oldLearning,string output)
    {
        Directory.CreateDirectory(output);
        var old=Read<OldRisk[]>(oldRisk).ToDictionary(x=>(x.Source,x.Policy,x.Cost,x.Identity));
        var eps=new List<Episode>();int closed=0;
        foreach(string source in new[]{"CURRENT_EXPOSED","EARLIER_13W_EXPOSED"})
        foreach(string model in new[]{"ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"})
        foreach(string variant in new[]{"RISK","UTILITY_RISK"})
        foreach(int cost in new[]{0,2})
        {
            string policy=model+"_"+variant;
            var book=Read<Book>(Path.Combine(books,source,"book-"+policy+"-S"+cost+".json"));
            if(book.Policy!=policy||book.Cost!=cost)throw new InvalidDataException("ADAPTIVE_BOOK_IDENTITY");
            var opens=book.Fills.Where(f=>f.Kind=="OPEN_FILL").ToDictionary(f=>f.Id);
            var closes=book.Fills.Where(f=>f.Kind=="CLOSE_FILL").ToDictionary(f=>f.Id);
            var triggers=book.NativeProtectionReceipts.Where(f=>f.Kind=="NATIVE_STOP_TRIGGER").ToDictionary(f=>f.Id);
            closed+=book.Closed.Length;
            foreach(var c in book.Closed)
            {
                var e=opens[c.PositionId];var z=closes[c.PositionId];
                if(e.At!=c.OpenedAt||z.At!=c.ClosedAt||e.Side!=z.Side||e.Units!=c.Units||z.Units!=c.Units||
                    e.Quote.Symbol!=c.Symbol||z.Quote.Symbol!=c.Symbol||e.At>=z.At||!c.CompletesRoundTrip)
                    throw new InvalidDataException("ADAPTIVE_FILL_IDENTITY");
                if(!z.NativeStop||!triggers.TryGetValue(c.PositionId,out var t)||!t.CoverageComplete||t.AmbiguousTimestamp||
                    t.At!=z.NativeTriggerAt||z.RequestedAt!=t.At||e.At>=t.At||t.At>=z.At)continue;
                eps.Add(new(source,policy,cost,e,z,c,t));
            }
        }
        if(eps.Count!=old.Count||closed!=3711)throw new InvalidDataException("ADAPTIVE_FROZEN_POPULATION");
        decimal Side(Fill x)=>x.Side>0?x.Quote.Bid:x.Quote.Ask;
        decimal EntrySlip(Fill x)=>x.Side*(x.Price-(x.Side>0?x.Quote.Ask:x.Quote.Bid));
        decimal Planned(Fill x)=>x.Quote.LiquidationSlippagePerSide??EntrySlip(x);
        decimal Actual(Fill x)=>x.Side*(Side(x)-x.Price);
        NativeStopQuoteWitness Witness(Episode x)=>new(x.Source,x.Closed.Symbol,x.Entry.Side,x.Cost,x.Trigger.At,x.Exit.At,x.Entry.Stop,
            x.Entry.Quote.Bid,x.Entry.Quote.Ask,x.Exit.Quote.Bid,x.Exit.Quote.Ask,Planned(x.Entry),Actual(x.Exit),true,true);
        var bank=eps.Select(Witness).ToArray();
        var results=new List<RiskResult>();
        foreach(var x in eps)
        {
            var e=x.Entry;var z=x.Exit;var c=x.Closed;
            var prior=old[(x.Source,x.Policy,x.Cost,c.PositionId)];
            if(prior.At!=e.At||prior.Symbol!=c.Symbol)throw new InvalidDataException("ADAPTIVE_OLD_RISK_IDENTITY");
            var mark=e.Quote with {LiquidationSlippagePerSide=Planned(e)};
            var p=new LedgerPosition(e.Id,c.Symbol,e.Side,e.Units,e.Price,e.At,0m,e.Quote.MarginPerUnit,EntrySlip(e),e.Quote,0m);
            var state=new NativeRemainingMoneyState(p,mark,e.At,e.At,x.Source,e.Units,e.Units);
            var same=NativeStopQuoteScenarioRisk.Fit(bank,x.Source,c.Symbol,e.Side,x.Cost,e.At,false);
            var pool=NativeStopQuoteScenarioRisk.Fit(bank,x.Source,c.Symbol,e.Side,x.Cost,e.At,true);
            var ps=same is null?null:NativeStopQuoteScenarioRisk.Project(state,e.Stop,same,null,null);
            var pp=pool is null?null:NativeStopQuoteScenarioRisk.Project(state,e.Stop,pool,null,null);
            decimal now=NativeExecutableEconomics.LiquidationIncremental(mark,e.Side,e.Units,e.Price);
            decimal Down(LedgerQuote q)=>Math.Max(0m,now-NativeExecutableEconomics.LiquidationIncremental(q,e.Side,e.Units,e.Price));
            var quoted=mark with {Bid=z.Quote.Bid,Ask=z.Quote.Ask};
            decimal quote=Down(quoted),slip=Down(quoted with {LiquidationSlippagePerSide=Actual(z)});
            decimal fx=Down(quoted with {LiquidationSlippagePerSide=Actual(z),EurCredit=z.Quote.EurCredit,EurDebit=z.Quote.EurDebit});
            decimal realized=Down(z.Quote with {LiquidationSlippagePerSide=Actual(z)});
            if(Math.Abs(realized-prior.RealizedPriceCostAdditionalDownside)>.000000001m||
                ps is not null&&Math.Abs(ps.BaselineDownside-prior.BaselineAdditionalDownside)>.000000001m||
                pp is not null&&Math.Abs(pp.BaselineDownside-prior.BaselineAdditionalDownside)>.000000001m)
                throw new InvalidDataException("ADAPTIVE_FROZEN_PRICE_COST_IDENTITY");
            decimal? residual=prior.EmpiricalAdditionalDownside is decimal oldProjection?realized-oldProjection:null;
            decimal? quoteBeyond=prior.EmpiricalAdditionalDownside is decimal oldP?quote-oldP:null;
            if(residual.HasValue&&Math.Abs(residual.Value-(quoteBeyond!.Value+slip-quote+fx-slip+realized-fx))>.000000001m)
                throw new InvalidDataException("ADAPTIVE_RESIDUAL_ATTRIBUTION_IDENTITY");
            results.Add(new(x.Source,x.Policy,x.Cost,c.PositionId,c.Symbol,e.Side,e.At,x.Trigger.At,z.At,
                NativeStopQuoteScenarioRisk.ModelWitness(Witness(x)),prior.BaselineAdditionalDownside,realized,
                prior.EmpiricalAdditionalDownside,ps,pp,residual,quoteBeyond,slip-quote,fx-slip,realized-fx));
        }
        object Metrics(IEnumerable<RiskResult> seq)
        {
            var g=seq.ToArray();var matched=g.Where(x=>x.OldProjection.HasValue&&x.Pooled is not null).ToArray();
            var newly=g.Where(x=>!x.OldProjection.HasValue&&x.Pooled is not null).ToArray();
            object Loss(IEnumerable<RiskResult> items,Func<RiskResult,decimal?> project)
            {
                var a=items.Select(x=>(x.Actual,P:project(x))).Where(x=>x.P.HasValue).ToArray();
                return new{Supported=a.Length,Exceeded=a.Count(x=>x.Actual>x.P!.Value),
                    Excess=a.Sum(x=>Math.Max(0m,x.Actual-x.P!.Value)),
                    UnusedProjectedAllowance=a.Sum(x=>Math.Max(0m,x.P!.Value-x.Actual))};
            }
            return new{Rows=g.Length,ExactCostWitnesses=g.Count(x=>x.ExactCostWitness),
                Old=Loss(g,x=>x.OldProjection),SameCost=Loss(g,x=>x.SameCost?.PriceCostDownside),Pooled=Loss(g,x=>x.Pooled?.PriceCostDownside),
                NewlyCovered=newly.Length,PreviouslySupportedNowUnknown=g.Count(x=>x.OldProjection.HasValue&&x.Pooled is null),
                MatchedOld=Loss(matched,x=>x.OldProjection),MatchedPooled=Loss(matched,x=>x.Pooled?.PriceCostDownside),
                NewlyCoveredBaseline=Loss(newly,x=>x.Baseline),NewlyCoveredPooled=Loss(newly,x=>x.Pooled?.PriceCostDownside)};
        }
        var residuals=results.Where(x=>old[(x.Source,x.Policy,x.Cost,x.Identity)].ExceededEmpiricalPriceCostReserve==true).ToArray();
        Write(Path.Combine(output,"risk-rows.json"),results);
        Write(Path.Combine(output,"risk-residual-events.json"),residuals);
        var riskSummary=new{Study="OWNER_NATIVE_ADAPTIVE_QUOTE_CONTEXT_1",Closed=closed,StopAppearances=results.Count,
            DistinctResidualTriggerEvents=residuals.Select(x=>(x.Source,x.Symbol,x.Side,x.TriggerAt)).Distinct().Count(),
            DistinctResidualDecisionEvents=residuals.Select(x=>(x.Source,x.Symbol,x.At)).Distinct().Count(),
            ResidualAppeared=residuals.Length,TotalResidual=residuals.Sum(x=>x.OldResidual!.Value),
            QuoteBeyondOldProjection=residuals.Sum(x=>x.QuoteBeyondOldProjection!.Value),SlippageIncrement=residuals.Sum(x=>x.SlippageIncrement!.Value),
            FxIncrement=residuals.Sum(x=>x.FxIncrement!.Value),FeeIncrement=residuals.Sum(x=>x.FeeIncrement!.Value),
            Total=Metrics(results),BySymbol=results.GroupBy(x=>x.Symbol).Select(g=>new{Symbol=g.Key,Metrics=Metrics(g)}).ToArray(),
            BySourceCost=results.GroupBy(x=>(x.Source,x.Cost)).Select(g=>new{g.Key.Source,g.Key.Cost,Metrics=Metrics(g)}).ToArray(),
            UnusedAllowanceIsNotOpportunityCost=true,CertifiedLossBound=false,AllInRiskCertified=false};
        Write(Path.Combine(output,"risk-summary.json"),riskSummary);
        Console.WriteLine("ADAPTIVE_RISK "+JsonSerializer.Serialize(riskSummary));
        var scores=Read<Score[]>(oldLearning).Where(x=>x.Estimate is not null).ToArray();
        if(scores.Length!=267)throw new InvalidDataException("ADAPTIVE_CONTEXT_POPULATION");
        NativeContextForecast Forecast(Score x)
        {
            var e=x.Estimate!;
            if(e.SourceIdentity!=x.Source||e.DecisionAt!=x.At||e.Information!=x.Info||e.LatestAvailableAt>=x.At)
                throw new InvalidDataException("ADAPTIVE_CONTEXT_FORECAST_IDENTITY");
            return new(x.Source,e.Key,x.Info,x.Identity,x.At,e.Prior.Advantage,e.Geometry.Advantage,e.Context.Advantage);
        }
        var feedback=scores.Where(x=>x.ObservedAdvantage.HasValue&&x.AvailableAt.HasValue)
            .Select(x=>new NativeContextFeedback(Forecast(x),x.AvailableAt!.Value,x.ObservedAdvantage!.Value)).ToArray();
        var contexts=scores.Select(x=>
        {
            var f=Forecast(x);
            return new ContextResult(x.Source,x.Cost,x.Symbol,x.Side,x.Horizon,x.Identity,x.At,x.Info,f.Prior,f.Geometry,f.Context,x.ObservedAdvantage,
                NativeRemainingContextAdaptation.Fit(feedback,f)!,
                NativeRemainingContextAdaptation.Fit(feedback,f,24,5,3)!);
        }).ToArray();
        object ContextMetrics(IEnumerable<ContextResult> seq)
        {
            var g=seq.ToArray();var c=g.Where(x=>x.Observed.HasValue).ToArray();
            object Performance(Func<ContextResult,decimal> f)
            {
                return new{Mse=c.Length==0?(decimal?)null:c.Average(x=>(f(x)-x.Observed!.Value)*(f(x)-x.Observed!.Value)),
                    IsolatedAdvantage=c.Sum(x=>f(x)>0m?x.Observed!.Value:0m),
                    DecisionChanges=c.Count(x=>(f(x)>0m)!=(x.Prior>0m)),
                    IncrementalIsolatedAdvantage=c.Sum(x=>x.Observed!.Value*((f(x)>0m?1m:0m)-(x.Prior>0m?1m:0m)))};
            }
            return new{Rows=g.Length,Comparable=c.Length,ExploratorySupport=g.Count(x=>x.Exploratory.Status=="MATCHED_MATURE_PREQUENTIAL_CALIBRATION"),
                InheritedSupport=g.Count(x=>x.InheritedSupport.Status=="MATCHED_MATURE_PREQUENTIAL_CALIBRATION"),
                Prior=Performance(x=>x.Prior),Geometry=Performance(x=>x.Geometry),Context=Performance(x=>x.Context),
                AdaptiveMse=Performance(x=>x.Exploratory.MsePrediction),AdaptiveUtility=Performance(x=>x.Exploratory.UtilityPrediction),
                StrictMse=Performance(x=>x.InheritedSupport.MsePrediction),StrictUtility=Performance(x=>x.InheritedSupport.UtilityPrediction)};
        }
        Write(Path.Combine(output,"context-rows.json"),contexts);
        var ctxSummary=new{Study="OWNER_NATIVE_ADAPTIVE_QUOTE_CONTEXT_1",Forecasts=scores.Length,Comparable=contexts.Count(x=>x.Observed.HasValue),
            BySourceCostHorizonInfo=contexts.GroupBy(x=>(x.Source,x.Cost,x.Horizon,x.Info))
                .Select(g=>new{g.Key.Source,g.Key.Cost,g.Key.Horizon,g.Key.Info,Metrics=ContextMetrics(g)}).ToArray(),
            OriginalPoliciesReplayed=0,OriginalLabelsRegenerated=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            IndependentConfirmation=false,ContinuousDrawdownCertified=false,CapitalOpportunityPriced=false,PortfolioProfitCertified=false};
        Write(Path.Combine(output,"context-summary.json"),ctxSummary);
        Console.WriteLine("ADAPTIVE_CONTEXT "+JsonSerializer.Serialize(ctxSummary));
    }
}
