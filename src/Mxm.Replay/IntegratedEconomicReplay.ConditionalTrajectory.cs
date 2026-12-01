using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed class TrajectoryScore
    {
        public int Count,CoveredTerminal,CoveredUp,CoveredDown;
        public decimal TerminalSquared,UpSquared,DownSquared,TerminalPinball,UpPinball,DownPinball,PositiveBrier;
        public decimal LongTouchBrier,ShortTouchBrier,LongPredictedAmbiguous,ShortPredictedAmbiguous;
        public int LongAmbiguous,ShortAmbiguous;
        public decimal LongProxyLower,LongProxyUpper,ShortProxyLower,ShortProxyUpper;
        public decimal LongObservedLower,LongObservedUpper,ShortObservedLower,ShortObservedUpper;
        public decimal IntervalWidth;
        static readonly decimal[] Quantiles={.1m,.5m,.9m};
        static readonly (decimal Target,decimal Stop)[] Boundaries={(.5m,.5m),(1m,.5m),(.5m,1m),(1m,1m)};
        static decimal Square(decimal x)=>x*x;
        static decimal Pinball(decimal forecast,decimal actual,decimal q)=>actual>=forecast?q*(actual-forecast):(1m-q)*(forecast-actual);
        decimal Score(NativeTrajectoryDistribution d,Func<NativeTrajectoryPath,decimal> f,decimal actual,ref int covered)
        {
            var q=Quantiles.Select(p=>d.Quantile(f,p)).ToArray();
            if(q[0]<=actual&&actual<=q[2])covered++;
            return Quantiles.Select((p,i)=>Pinball(q[i],actual,p)).Average();
        }
        public void Add(NativeTrajectoryDistribution d,NativeTrajectoryPath actual)
        {
            Count++;TerminalSquared+=Square(d.Mean(p=>p.Terminal)-actual.Terminal);
            UpSquared+=Square(d.Mean(p=>p.Up)-actual.Up);DownSquared+=Square(d.Mean(p=>p.Down)-actual.Down);
            TerminalPinball+=Score(d,p=>p.Terminal,actual.Terminal,ref CoveredTerminal);
            UpPinball+=Score(d,p=>p.Up,actual.Up,ref CoveredUp);DownPinball+=Score(d,p=>p.Down,actual.Down,ref CoveredDown);
            PositiveBrier+=Square(d.Probability(p=>p.Terminal>0m)-(actual.Terminal>0m?1m:0m));
            IntervalWidth+=d.Quantile(p=>p.Terminal,.9m)-d.Quantile(p=>p.Terminal,.1m);
            foreach(int side in new[]{1,-1})
            foreach(var b in Boundaries)
            {
                var touch=actual.Touch(side,b.Target,b.Stop);
                var probabilities=d.TouchProbabilities(side,b.Target,b.Stop);
                decimal brier=probabilities.Select((p,i)=>Square(p-((int)touch==i?1m:0m))).Sum()/4m;
                var proxy=d.BoundaryProxy(side,b.Target,b.Stop);
                decimal low=touch switch {NativeTrajectoryTouch.TargetFirst=>b.Target,NativeTrajectoryTouch.StopFirst or NativeTrajectoryTouch.Ambiguous=>-b.Stop,_=>side*actual.Terminal};
                decimal high=touch==NativeTrajectoryTouch.Ambiguous?b.Target:low;
                if(side>0){LongTouchBrier+=brier;LongPredictedAmbiguous+=probabilities[(int)NativeTrajectoryTouch.Ambiguous];LongAmbiguous+=touch==NativeTrajectoryTouch.Ambiguous?1:0;
                    LongProxyLower+=proxy.Lower;LongProxyUpper+=proxy.Upper;LongObservedLower+=low;LongObservedUpper+=high;}
                else{ShortTouchBrier+=brier;ShortPredictedAmbiguous+=probabilities[(int)NativeTrajectoryTouch.Ambiguous];ShortAmbiguous+=touch==NativeTrajectoryTouch.Ambiguous?1:0;
                    ShortProxyLower+=proxy.Lower;ShortProxyUpper+=proxy.Upper;ShortObservedLower+=low;ShortObservedUpper+=high;}
            }
        }
        public object Receipt()=>new{Count,TerminalMse=TerminalSquared/Count,UpMse=UpSquared/Count,DownMse=DownSquared/Count,
            TerminalPinball=TerminalPinball/Count,UpPinball=UpPinball/Count,DownPinball=DownPinball/Count,
            TerminalCoverage=(decimal)CoveredTerminal/Count,UpCoverage=(decimal)CoveredUp/Count,DownCoverage=(decimal)CoveredDown/Count,
            TerminalIntervalWidth=IntervalWidth/Count,PositiveBrier=PositiveBrier/Count,
            LongTouchBrier=LongTouchBrier/(Count*Boundaries.Length),ShortTouchBrier=ShortTouchBrier/(Count*Boundaries.Length),
            LongPredictedAmbiguous=LongPredictedAmbiguous/(Count*Boundaries.Length),ShortPredictedAmbiguous=ShortPredictedAmbiguous/(Count*Boundaries.Length),
            LongObservedAmbiguous=(decimal)LongAmbiguous/(Count*Boundaries.Length),ShortObservedAmbiguous=(decimal)ShortAmbiguous/(Count*Boundaries.Length),
            LongProxyLower=LongProxyLower/(Count*Boundaries.Length),LongProxyUpper=LongProxyUpper/(Count*Boundaries.Length),
            ShortProxyLower=ShortProxyLower/(Count*Boundaries.Length),ShortProxyUpper=ShortProxyUpper/(Count*Boundaries.Length),
            LongObservedLower=LongObservedLower/(Count*Boundaries.Length),LongObservedUpper=LongObservedUpper/(Count*Boundaries.Length),
            ShortObservedLower=ShortObservedLower/(Count*Boundaries.Length),ShortObservedUpper=ShortObservedUpper/(Count*Boundaries.Length)};
    }
    public static int RunConditionalTrajectory(string planPath,string sourcePath,string output)
    {
        var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(planPath),Json)!;
        EerInput source;using(var file=File.OpenRead(sourcePath))source=JsonSerializer.Deserialize<EerInput>(file,Json)!;
        if(plan.Study!="OWNER_CONDITIONAL_TRAJECTORY_1"||plan.SourceProtocolSha256!=source.ProtocolSha256||
            plan.EvidenceManifestSha256!=source.EvidenceManifestSha256||plan.Start!=source.Start||plan.End!=source.End||
            !(plan.Start<plan.SelectionFrom&&plan.SelectionFrom<plan.EvaluationFrom&&plan.EvaluationFrom<plan.End))
            throw new InvalidDataException("TRAJECTORY_SOURCE_BINDING");
        var series=source.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)).ToArray();
        var markets=series.Select(s=>new NativeConditionalTrajectory.Market(s,series)).ToArray();
        var daily=new Dictionary<(string Phase,int Horizon,string Support,int Mask,string Model,long Day,string Symbol),TrajectoryScore>();
        var missing=new Dictionary<string,int>();int states=0,labels=0,clocks=0;
        void Missing(string k)=>missing[k]=missing.GetValueOrDefault(k)+1;
        foreach(long at in Enumerable.Range(0,checked((int)((plan.End-plan.SelectionFrom)/NativeConditionalTrajectory.Hour)))
            .Select(i=>plan.SelectionFrom+i*NativeConditionalTrajectory.Hour+EurOffset))
        {
            long close=at-EurOffset;
            foreach(var market in markets)
            foreach(int h in new[]{1,2})
            {
                states++;
                if(market.State(close,at) is null){Missing("NO_FRESH_VALID_LOCAL_STATE");continue;}
                if(close+h*NativeConditionalTrajectory.Hour>=plan.End||
                    at<plan.EvaluationFrom&&close+h*NativeConditionalTrajectory.Hour>=plan.EvaluationFrom)
                {Missing("PURGED_PHASE_OR_RIGHT_BOUNDARY");continue;}
                if(market.Outcome(close,h) is not { } actual){Missing("NO_ADJACENT_VALID_PATH");continue;}
                labels++;
                string phase=at<plan.EvaluationFrom?"SELECTION":"LATER";
                void Add(string support,int mask,string model,NativeTrajectoryDistribution d)
                {
                    if(d.LatestAvailableAt>=at)throw new InvalidDataException("TRAJECTORY_FUTURE_LABEL");
                    var key=(phase,h,support,mask,model,at/NativeConditionalTrajectory.Day,market.Symbol);
                    if(!daily.TryGetValue(key,out var score))daily.Add(key,score=new());
                    score.Add(d,actual);
                }
                // Natural-support operational comparison, paired against its own
                // unconditional reference, never against a different sample.
                foreach(int mask in NativeConditionalTrajectory.Masks)
                {
                    var baseline=market.Forecast(close,at,h,mask,false);
                    var conditional=market.Forecast(close,at,h,mask,true);
                    if(baseline is null||conditional is null){Missing("NATURAL_NO_SUPPORT_"+mask);continue;}
                    Add("NATURAL",mask,"EMPIRICAL",baseline);Add("NATURAL",mask,"CONDITIONAL",conditional);
                }
                // The four masks and reference share exactly the full-mask
                // training and scoring population. Missing peers never erase
                // the separate natural-local result.
                var common=market.Forecast(close,at,h,7,false,7);
                if(common is null){Missing("COMMON_NO_SUPPORT");continue;}
                Add("COMMON",7,"EMPIRICAL",common);
                foreach(int mask in NativeConditionalTrajectory.Masks)
                {
                    var d=market.Forecast(close,at,h,mask,true,7)??throw new InvalidDataException("TRAJECTORY_COMMON_SUPPORT");
                    Add("COMMON",mask,"CONDITIONAL",d);
                }
            }
            if(++clocks%24==0)Console.WriteLine($"TRAJECTORY clocks={clocks} labels={labels}");
        }
        var rows=daily.OrderBy(x=>x.Key.Phase).ThenBy(x=>x.Key.Horizon).ThenBy(x=>x.Key.Support).ThenBy(x=>x.Key.Mask)
            .ThenBy(x=>x.Key.Model).ThenBy(x=>x.Key.Day).ThenBy(x=>x.Key.Symbol)
            .Select(x=>new{x.Key.Phase,x.Key.Horizon,x.Key.Support,x.Key.Mask,x.Key.Model,x.Key.Day,x.Key.Symbol,Metrics=x.Value.Receipt()}).ToArray();
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=plan.Study,SourceSha256=FactorialFileSha(sourcePath),
            ProtocolSha256=FactorialFileSha(planPath),MarketCount=markets.Length,States=states,ValidLabels=labels,Missing=missing,Daily=rows,
            Masks=NativeConditionalTrajectory.Masks,Horizons=new[]{1,2},PriceProxyOnly=true,SameBarOrderUnresolved=true,
            PortfolioEvaluated=false,IndependentConfirmation=false,Orders=0,CloudActivated=false},Json));
        return 0;
    }
}
