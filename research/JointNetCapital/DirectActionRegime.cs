using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    const string DirectStudy="OWNER_DIRECT_EXECUTABLE_ACTION_GEOMETRY_REGIME_1";
    const long DirectDay=86400000L,DirectHour=3600000L;
    sealed record DirectOffer(NativeEconomicAction Action,NativeEconomicActionOutcome? Outcome);
    sealed record DirectPair(NativeEconomicActionForecast Prior,NativeEconomicActionForecast Context);
    static decimal DirectDistance(decimal a,decimal b)=>Math.Abs(a-b)/(Math.Abs(a)+Math.Abs(b));
    // Estimate actual gross, costs and net jointly from matured monetary outcomes,
    // not residuals of the preferred frozen predictor. Geometry coordinates are
    // dimensionless and defined at decision, not reconstructed from realized exits.
    static decimal DirectAffinity(NativeEconomicAction a,NativeEconomicAction b)
    {
        decimal Risk(NativeEconomicAction x)=>x.Side*(x.Anchor-x.Stop)/x.Scale;
        decimal Target(NativeEconomicAction x)=>x.Side*(x.Target-x.Anchor)/x.Scale;
        long diff=Math.Abs(a.DecisionAt%DirectDay/DirectHour-b.DecisionAt%DirectDay/DirectHour);
        decimal time=Math.Min(diff,24-diff)/12m;
        decimal distance=(DirectDistance(Risk(a),Risk(b))+DirectDistance(Target(a),Target(b))+
            DirectDistance(a.Scale/a.Anchor,b.Scale/b.Anchor)+time)/4m;
        return 1m/(1m+4m*distance);
    }
    static DirectPair? DirectFit(NativeEconomicAction current,IEnumerable<NativeEconomicActionOutcome> source)
    {
        // Filter for physical target identity and actual availability BEFORE
        // weighting. Complete prefix; no result-dependent trimming or refit.
        var rows=source.Where(x=>x.Action.DecisionAt<current.DecisionAt&&x.MatureAt(current.DecisionAt)&&
            x.TargetKey==current.ComparableTargetKey).OrderBy(x=>x.AvailableAt)
            .ThenBy(x=>x.Identity,StringComparer.Ordinal).ToArray();
        if(rows.Select(x=>x.Identity).Distinct().Count()!=rows.Length)
            throw new InvalidDataException("DIRECT_DUPLICATE_PHYSICAL_LABEL");
        var days=rows.GroupBy(x=>x.AvailableAt/DirectDay).ToDictionary(g=>g.Key,g=>g.Count());
        if(rows.Length<24||days.Count<5)return null;
        var prior=NativeEconomicActionLearning.Estimate(rows.Select(x=>new NativeWeightedActionOutcome(x,1m/days[x.AvailableAt/DirectDay])),
            current.ComparableTargetKey,current.DecisionAt);
        var context=NativeEconomicActionLearning.Estimate(rows.Select(x=>new NativeWeightedActionOutcome(x,
            DirectAffinity(current,x.Action)/days[x.AvailableAt/DirectDay])),
            current.ComparableTargetKey,current.DecisionAt);
        if(prior is null||context is null||prior.Rows!=context.Rows||prior.LatestAvailableAt!=context.LatestAvailableAt||
            context.LatestAvailableAt>=current.DecisionAt)throw new InvalidDataException("DIRECT_SAME_SUPPORT");
        return new(prior,context);
    }
    public static int DirectActionProof()
    {
        long at=10*DirectDay+15000;
        NativeEconomicAction A(long t,decimal scale)=>new("X",t-15000,t,1,1m,100m,scale,
            100m-scale,100m+scale,t+DirectHour,2,"TEST","TEST"){GeometryRecipe="Q"};
        NativeEconomicActionOutcome Y(NativeEconomicAction a,decimal net,long? available=null)
            =>new(a,a.DecisionAt+1,a.DecisionAt+2,a.DecisionAt+3,available??a.DecisionAt+3,
                100m,101m,net+1m,1m,0m,0m,0m,0m,net,1m,"TEST",true,true);
        var current=A(at,1m);
        var rows=Enumerable.Range(0,30).Select(i=>Y(A((1+i/5)*DirectDay+15000+i%5*DirectHour,i%5<3?1m:4m),
            i%5<3?3m:-3m)).ToArray();
        var fit=DirectFit(current,rows);
        if(fit is null||fit.Prior.Rows!=30||fit.Context.Net<=fit.Prior.Net||
            DirectFit(current,rows.Take(20)) is not null||
            DirectFit(current,rows.Append(Y(A(at-DirectHour,1m),1000m,at)))!=fit||
            DirectFit(current,rows.Reverse())!=fit)
            throw new InvalidDataException("DIRECT_CAUSAL_CONDITIONAL_MONEY_PROOF");
        Console.WriteLine("DIRECT_CAUSAL_CONDITIONAL_MONEY_PROOF_SUCCESS");return 0;
    }
    sealed class DirectScore
    {
        public int N,ContextPositive,PriorPositive,FrozenPositive;
        public decimal ContextNetSquared,PriorNetSquared,FrozenNetSquared,ZeroNetSquared,
            ContextGrossSquared,PriorGrossSquared,FrozenGrossSquared,ContextBrier,PriorBrier,FrozenBrier;
        public void Add(DirectPair p,XScored x,NativeEconomicActionOutcome y)
        {
            decimal n=y.Net!.Value,g=y.Gross,z=n>0m?1m:0m;
            N++;ContextPositive+=p.Context.Lower>0m?1:0;PriorPositive+=p.Prior.Lower>0m?1:0;FrozenPositive+=x.Forecast.Lower>0m?1:0;
            ContextNetSquared+=JSq(p.Context.Net-n);PriorNetSquared+=JSq(p.Prior.Net-n);FrozenNetSquared+=JSq(x.Forecast.Net-n);ZeroNetSquared+=JSq(n);
            ContextGrossSquared+=JSq(p.Context.Gross-g);PriorGrossSquared+=JSq(p.Prior.Gross-g);FrozenGrossSquared+=JSq(x.Forecast.Gross-g);
            ContextBrier+=JSq(p.Context.PositiveProbability-z);PriorBrier+=JSq(p.Prior.PositiveProbability-z);FrozenBrier+=JSq(x.Forecast.PositiveProbability-z);
        }
        public object Receipt()=>new{Rows=N,ContextNetMse=N>0?ContextNetSquared/N:(decimal?)null,
            PriorNetMse=N>0?PriorNetSquared/N:(decimal?)null,FrozenNetMse=N>0?FrozenNetSquared/N:(decimal?)null,
            ZeroNetMse=N>0?ZeroNetSquared/N:(decimal?)null,ContextGrossMse=N>0?ContextGrossSquared/N:(decimal?)null,
            PriorGrossMse=N>0?PriorGrossSquared/N:(decimal?)null,FrozenGrossMse=N>0?FrozenGrossSquared/N:(decimal?)null,
            ContextBrier=N>0?ContextBrier/N:(decimal?)null,PriorBrier=N>0?PriorBrier/N:(decimal?)null,
            FrozenBrier=N>0?FrozenBrier/N:(decimal?)null,ContextPositive,PriorPositive,FrozenPositive};
    }
    // A selection diagnostic only: choose one available geometry per
    // symbol/horizon/clock before looking up its own outcome, keep missing outcomes.
    // These are overlapping isolated labels, NOT a portfolio or executable P/L.
    sealed class DirectChoiceScore
    {
        int clocks,wait,known,unknown,positive;
        decimal gross,net,hours,marginHours;
        public void Add((DirectOffer Offer,NativeEconomicActionForecast Fit)? choice)
        {
            clocks++;
            if(choice is null){wait++;return;}
            var y=choice.Value.Offer.Outcome;
            if(y is null||!y.MatureAt(long.MaxValue)){unknown++;return;}
            known++;gross+=y.Gross;net+=y.Net!.Value;hours+=y.HeldHours;marginHours+=y.MarginEurHours;
            if(y.Net>0m)positive++;
        }
        public object Receipt()=>new{Clocks=clocks,Wait=wait,KnownSelected=known,UnknownSelected=unknown,PositiveSelected=positive,
            MeanIsolatedGross=known>0?gross/known:(decimal?)null,MeanIsolatedNet=known>0?net/known:(decimal?)null,
            MeanHeldHours=known>0?hours/known:(decimal?)null,MeanMarginEurHours=known>0?marginHours/known:(decimal?)null};
    }
    public static int RunDirectActionRegime(string root,string output)
    {
        using var summary=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"summary.json")));
        if(summary.RootElement.GetProperty("Study").GetString()!=CompatibleActionStudy)
            throw new InvalidDataException("DIRECT_ORIGINAL_STUDY");
        var reports=new List<object>();
        foreach(string source in new[]{"CURRENT_EXPOSED","EARLIER_13W_EXPOSED"})
        {
            string dir=Path.Combine(root,source);
            var original=XFrozenRows(dir,"forecasts").Select(x=>x.Deserialize<XScored>(Json)!).ToArray();
            var targets=XFrozenRows(dir,"targets").ToDictionary(XFrozenKey);
            if(original.Length!=targets.Count||original.Select(x=>(x.Model,x.Symbol,x.H,x.At)).Distinct().Count()!=original.Length)
                throw new InvalidDataException("DIRECT_COMPLETE_ORIGINAL_ROSTER");
            var physical=new Dictionary<string,DirectOffer>(StringComparer.Ordinal);
            var appearances=new Dictionary<string,List<XScored>>(StringComparer.Ordinal);
            foreach(var x in original)
            {
                var t=targets[(x.Model,x.Symbol,x.H,x.At)];
                var a=t.GetProperty("Action").Deserialize<NativeEconomicAction>(Json)!;
                var y=t.GetProperty("Outcome").Deserialize<NativeEconomicActionOutcome>(Json);
                if(x.Source!=source||x.Forecast.DecisionAt!=x.At||x.Forecast.LatestAvailableAt>=x.At||
                    a.DecisionAt!=x.At||a.Symbol!=x.Symbol||a.Side!=x.Side||a.GeometryRecipe!=x.Role||
                    a.CostScenario!=2||a.ComparableTargetKey!=x.Forecast.TargetKey||!NativeActionTargets.Valid(a)||
                    a.DiagnosticHorizonAt-a.DecisionAt!=x.H*DirectHour||
                    y is not null&&(y.Action!=a||y.AvailableAt<y.ClosedAt||y.ClosedAt<=a.DecisionAt)||
                    x.ActualNet.HasValue&&(y is null||!y.MatureAt(long.MaxValue)||y.Net!=x.ActualNet||
                        y.Gross!=x.ActualGross||y.AvailableAt!=x.ActualAvailableAt))
                    throw new InvalidDataException("DIRECT_TARGET_FORECAST_PARITY");
                if(y is not null&&y.MatureAt(long.MaxValue)&&x.ActualNet!=y.Net)
                    throw new InvalidDataException("DIRECT_KNOWN_OUTCOME_ROSTER");
                var offer=new DirectOffer(a,y);
                if(physical.TryGetValue(a.Identity,out var old)&&old!=offer)
                    throw new InvalidDataException("DIRECT_PHYSICAL_LABEL_CONFLICT");
                physical[a.Identity]=offer;
                if(!appearances.TryGetValue(a.Identity,out var list))appearances.Add(a.Identity,list=new());
                list.Add(x);
            }
            var fits=new Dictionary<string,DirectPair>(StringComparer.Ordinal);
            var score=new Dictionary<(string Model,string Phase,string Symbol,int H),DirectScore>();
            var coverage=new Dictionary<string,int>();
            void Count(string k)=>coverage[k]=coverage.GetValueOrDefault(k)+1;
            foreach(var group in physical.Values.GroupBy(x=>x.Action.ComparableTargetKey))
            {
                var labels=group.Select(x=>x.Outcome).OfType<NativeEconomicActionOutcome>().Where(y=>y.MatureAt(long.MaxValue)).ToArray();
                foreach(var o in group.OrderBy(x=>x.Action.DecisionAt))
                {
                    var p=DirectFit(o.Action,labels);
                    if(p is null){Count("INSUFFICIENT_MATURE_SUPPORT");continue;}
                    fits.Add(o.Action.Identity,p);
                    Count("SUPPORTED_FORECAST");
                    var y=o.Outcome;
                    if(y is null||!y.MatureAt(long.MaxValue)){Count("UNKNOWN_TARGET");continue;}
                    Count("KNOWN_SUPPORTED_TARGET");
                    foreach(var x in appearances[o.Action.Identity])
                    {
                        var key=(x.Model,x.Phase,x.Symbol,x.H);
                        if(!score.TryGetValue(key,out var s))score.Add(key,s=new());
                        s.Add(p,x,y);
                    }
                }
            }
            var choiceScores=new Dictionary<(string Phase,int H,string Method),DirectChoiceScore>();
            foreach(var origin in physical.Values.GroupBy(x=>(x.Action.Symbol,x.Action.DecisionAt,H:(x.Action.DiagnosticHorizonAt-x.Action.DecisionAt)/DirectHour)))
            {
                var first=appearances[origin.First().Action.Identity][0];
                var pool=origin.Where(o=>fits.ContainsKey(o.Action.Identity)).ToArray();
                foreach(string method in new[]{"PRIOR","CONTEXT"})
                {
                    var key=(first.Phase,first.H,method);
                    if(!choiceScores.TryGetValue(key,out var s))choiceScores.Add(key,s=new());
                    var selected=pool.Select(o=>(Offer:o,Fit:method=="PRIOR"?fits[o.Action.Identity].Prior:fits[o.Action.Identity].Context))
                        .Where(x=>x.Fit.Gross>0m&&x.Fit.Lower>0m).OrderByDescending(x=>x.Fit.Lower)
                        .ThenBy(x=>x.Fit.ObservedWorstLoss).ThenBy(x=>x.Offer.Action.Identity,StringComparer.Ordinal).ToArray();
                    s.Add(selected.Length==0?null:selected[0]);
                }
            }
            reports.Add(new{Source=source,OriginalForecasts=original.Length,UniquePhysicalOffers=physical.Count,
                DuplicateModelAppearances=original.Length-physical.Count,KnownPhysicalTargets=physical.Values.Count(o=>o.Outcome?.MatureAt(long.MaxValue)==true),
                Coverage=coverage,Scores=score.Select(k=>new{k.Key.Model,k.Key.Phase,k.Key.Symbol,k.Key.H,Metrics=k.Value.Receipt()}),
                Selection=choiceScores.Select(k=>new{k.Key.Phase,k.Key.H,k.Key.Method,Metrics=k.Value.Receipt()})});
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=DirectStudy,Reports=reports,
            SourceCosts="S2_CONDITIONAL_NATIVE_LABELS",SelectedGeometryUniverseOnly=true,FullMatureCompatiblePrefix=true,
            OriginalPredictorsRefitted=0,OriginalLabelsRegenerated=0,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,
            Orders=0,CloudActivated=false,PortfolioEvaluated=false,IndependentConfirmation=false},Json));
        return 0;
    }
}
