using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string PgdStudy="OWNER_POOLED_GEOMETRY_DISTRIBUTION_1";
    const long PgdDay=86400000L,PgdHour=3600000L;
    static readonly double[] PgdThresholds={-20,-10,-5,-2,-1,0,1,2,5,10,20};
    const int PgdFeatures=7, PgdComponents=5;
    sealed record PgdOffer(NativeEconomicAction Action,NativeEconomicActionOutcome? Outcome,List<XScored> Appearances);
    // Geometry is a covariate, not a claim of identical action identity.
    // Same instrument, side, actual units, horizon, cost, execution and
    // original source only. All target identities remain separately witnessed.
    static object PgdKey(NativeEconomicAction a)=>new {a.Symbol,a.Side,a.Units,Horizon=a.DiagnosticHorizonAt-a.DecisionAt,
        a.ExecutionRecipe,a.CostScenario,a.SourceIdentity};
    static double[] PgdX(NativeEconomicAction a)
    {
        double risk=(double)(a.Side*(a.Anchor-a.Stop)/a.Scale),target=(double)(a.Side*(a.Target-a.Anchor)/a.Scale);
        double scale=10000d*(double)(a.Scale/a.Anchor),time=2d*Math.PI*(a.DecisionAt%PgdDay)/(double)PgdDay;
        double r=risk/(1+risk),t=target/(1+target);
        return new[]{1d,r,t,scale/(1+scale),Math.Sin(time),Math.Cos(time),r*t};
    }
    static double[] PgdY(NativeEconomicActionOutcome y)
    {
        double n=(double)y.Net!.Value,g=(double)y.Gross;
        return new[]{g,g-n,Math.Max(0,-n),(double)y.MarginEurHours,(double)y.HeldHours}
            .Concat(PgdThresholds.Select(t=>n<=t?1d:0d)).ToArray();
    }
    // Least-squares projection onto the ordered CDF cone, including clipping.
    static double[] PgdIsotonic(double[] x)
    {
        var blocks=new List<(double Sum,int N)>();
        foreach(double v in x)
        {
            blocks.Add((v,1));
            while(blocks.Count>=2&&blocks[^2].Sum/blocks[^2].N>blocks[^1].Sum/blocks[^1].N)
            {var b=blocks[^1];var a=blocks[^2];blocks.RemoveRange(blocks.Count-2,2);blocks.Add((a.Sum+b.Sum,a.N+b.N));}
        }
        return blocks.SelectMany(b=>Enumerable.Repeat(Math.Clamp(b.Sum/b.N,0d,1d),b.N)).ToArray();
    }
    sealed record PgdForecast(double Gross,double Debit,double Loss,double MarginHours,double Hours,double[] Cdf)
    {
        public double Net=>Gross-Debit;
        public double Probability=>1-Cdf[5];
    }
    sealed class PgdNormal
    {
        readonly double[,] xx=new double[PgdFeatures,PgdFeatures];
        readonly double[,] xy=new double[PgdFeatures,PgdComponents+PgdThresholds.Length];
        readonly Dictionary<string,(int Rows,HashSet<long> Days)> exact=new(StringComparer.Ordinal);
        public int Rows,Days;public long Latest;
        public bool Exact(string key)=>exact.TryGetValue(key,out var s)&&s.Rows>=24&&s.Days.Count>=5;
        public void AddDay(NativeEconomicActionOutcome[] rows,long cutoff)
        {
            if(rows.Length==0||rows.Any(y=>!y.MatureAt(cutoff))||
                rows.Select(y=>y.AvailableAt/PgdDay).Distinct().Count()!=1||
                rows.Select(y=>y.Identity).Distinct().Count()!=rows.Length)
                throw new InvalidDataException("PGD_MATURE_DAY");
            var origins=rows.GroupBy(y=>y.Action.Origin).ToArray();
            foreach(var origin in origins)
            foreach(var y in origin)
            {
                double w=1d/origins.Length/origin.Count();
                double[] x=PgdX(y.Action),t=PgdY(y);
                for(int i=0;i<PgdFeatures;i++)
                {
                    for(int j=0;j<PgdFeatures;j++)xx[i,j]+=w*x[i]*x[j];
                    for(int j=0;j<t.Length;j++)xy[i,j]+=w*x[i]*t[j];
                }
                if(!exact.TryGetValue(y.TargetKey,out var e))e=(0,new HashSet<long>());
                e.Days.Add(y.AvailableAt/PgdDay);exact[y.TargetKey]=(e.Rows+1,e.Days);
                Latest=Math.Max(Latest,y.AvailableAt);Rows++;
            }
            Days++;
        }
        public PgdFitted? Fit()
        {
            if(Rows<24||Days<5)return null;
            int k=PgdFeatures,m=xy.GetLength(1);
            var z=new double[k,k+m];var prior=new double[m];
            for(int i=0;i<k;i++)
            {
                for(int j=0;j<k;j++)z[i,j]=xx[i,j]+(i==j&&i>0?1d:0d);
                for(int j=0;j<m;j++)z[i,k+j]=xy[i,j];
            }
            for(int j=0;j<m;j++)prior[j]=xy[0,j]/xx[0,0];
            for(int i=0;i<k;i++)
            {
                int pivot=i;for(int j=i+1;j<k;j++)if(Math.Abs(z[j,i])>Math.Abs(z[pivot,i]))pivot=j;
                if(Math.Abs(z[pivot,i])<1e-12)throw new InvalidDataException("PGD_SINGULAR");
                for(int j=0;j<k+m;j++)(z[i,j],z[pivot,j])=(z[pivot,j],z[i,j]);
                double d=z[i,i];for(int j=0;j<k+m;j++)z[i,j]/=d;
                for(int l=0;l<k;l++)if(l!=i)
                {double f=z[l,i];for(int j=0;j<k+m;j++)z[l,j]-=f*z[i,j];}
            }
            var coefficients=new double[k,m];
            for(int i=0;i<k;i++)for(int j=0;j<m;j++)coefficients[i,j]=z[i,k+j];
            return new(prior,coefficients,Rows,Days,Latest);
        }
    }
    sealed record PgdFitted(double[] Prior,double[,] Coefficients,int Rows,int Days,long Latest)
    {
        static PgdForecast Forecast(double[] y)
        {
            if(y.Any(v=>!double.IsFinite(v)))throw new InvalidDataException("PGD_NONFINITE_FORECAST");
            return new(y[0],y[1],Math.Max(0,y[2]),Math.Max(0,y[3]),Math.Max(0,y[4]),PgdIsotonic(y.Skip(PgdComponents).ToArray()));
        }
        public (PgdForecast Prior,PgdForecast Ridge) Predict(NativeEconomicAction a)
        {
            if(Latest>=a.DecisionAt/PgdDay*PgdDay)throw new InvalidDataException("PGD_FUTURE_FIT");
            var x=PgdX(a);var values=new double[Prior.Length];
            for(int j=0;j<values.Length;j++)for(int i=0;i<x.Length;i++)values[j]+=x[i]*Coefficients[i,j];
            return(Forecast(Prior),Forecast(values));
        }
    }
    sealed class PgdScore
    {
        public int N;
        public double PriorMse,RidgeMse,FrozenMse,ZeroMse,PriorGrossMse,RidgeGrossMse,
            PriorBrier,RidgeBrier,FrozenBrier,NeutralBrier,PriorCdfBrier,RidgeCdfBrier,PriorLossMae,RidgeLossMae,
            PriorMarginMae,RidgeMarginMae,PriorHoursMae,RidgeHoursMae;
        static double Sq(double x)=>x*x;
        public void Add(PgdForecast p,PgdForecast r,XScored x,NativeEconomicActionOutcome y)
        {
            double n=(double)y.Net!.Value,g=(double)y.Gross,positive=n>0?1:0,loss=Math.Max(0,-n);
            N++;PriorMse+=Sq(p.Net-n);RidgeMse+=Sq(r.Net-n);FrozenMse+=Sq((double)x.Forecast.Net-n);ZeroMse+=Sq(n);
            PriorGrossMse+=Sq(p.Gross-g);RidgeGrossMse+=Sq(r.Gross-g);
            PriorBrier+=Sq(p.Probability-positive);RidgeBrier+=Sq(r.Probability-positive);
            FrozenBrier+=Sq((double)x.Forecast.PositiveProbability-positive);NeutralBrier+=Sq(.5-positive);
            PriorCdfBrier+=PgdThresholds.Select((t,i)=>Sq(p.Cdf[i]-(n<=t?1d:0d))).Average();
            RidgeCdfBrier+=PgdThresholds.Select((t,i)=>Sq(r.Cdf[i]-(n<=t?1d:0d))).Average();
            PriorLossMae+=Math.Abs(p.Loss-loss);RidgeLossMae+=Math.Abs(r.Loss-loss);
            PriorMarginMae+=Math.Abs(p.MarginHours-(double)y.MarginEurHours);RidgeMarginMae+=Math.Abs(r.MarginHours-(double)y.MarginEurHours);
            PriorHoursMae+=Math.Abs(p.Hours-(double)y.HeldHours);RidgeHoursMae+=Math.Abs(r.Hours-(double)y.HeldHours);
        }
        public object Receipt()=>new{Rows=N,PriorNetMse=PriorMse/N,RidgeNetMse=RidgeMse/N,FrozenNetMse=FrozenMse/N,ZeroNetMse=ZeroMse/N,
            PriorGrossMse=PriorGrossMse/N,RidgeGrossMse=RidgeGrossMse/N,PriorBrier=PriorBrier/N,RidgeBrier=RidgeBrier/N,
            FrozenBrier=FrozenBrier/N,NeutralBrier=NeutralBrier/N,PriorCdfBrier=PriorCdfBrier/N,RidgeCdfBrier=RidgeCdfBrier/N,
            PriorLossMae=PriorLossMae/N,RidgeLossMae=RidgeLossMae/N,PriorMarginHoursMae=PriorMarginMae/N,RidgeMarginHoursMae=RidgeMarginMae/N,
            PriorHeldHoursMae=PriorHoursMae/N,RidgeHeldHoursMae=RidgeHoursMae/N};
    }
    sealed class PgdChoice
    {
        int clocks,wait,known,unknown,positive;
        decimal net,gross,loss,hours,marginHours;
        public void Add(PgdOffer? offer)
        {
            clocks++;
            if(offer is null){wait++;return;}
            if(offer.Outcome is not { } y||!y.MatureAt(long.MaxValue)){unknown++;return;}
            known++;net+=y.Net!.Value;gross+=y.Gross;loss+=Math.Max(0m,-y.Net.Value);
            hours+=y.HeldHours;marginHours+=y.MarginEurHours;if(y.Net>0m)positive++;
        }
        public object Receipt()=>new{Clocks=clocks,Wait=wait,KnownSelected=known,UnknownSelected=unknown,PositiveSelected=positive,
            IsolatedKnownNetSubtotal=net,MeanKnownNet=known>0?net/known:(decimal?)null,
            MeanKnownGross=known>0?gross/known:(decimal?)null,MeanKnownLoss=known>0?loss/known:(decimal?)null,
            MeanHeldHours=known>0?hours/known:(decimal?)null,MeanMarginEurHours=known>0?marginHours/known:(decimal?)null,
            IsolatedKnownNetPerMarginHour=marginHours>0m?net/marginHours:(decimal?)null,NotPortfolioProfit=true};
    }
    public static int PgdProof()
    {
        var iso=PgdIsotonic(new[]{.8,.2,.3,1.3});
        if(iso.Length!=4||Math.Abs(iso[0]-13d/30)>1e-12||iso[3]!=1d||iso.Zip(iso.Skip(1)).Any(x=>x.First>x.Second))
            throw new InvalidDataException("PGD_ISOTONIC_ORACLE");
        var model=new PgdNormal();
        for(int d=1;d<=8;d++)
        {
            long day=d*PgdDay;var rows=Enumerable.Range(0,6).Select(i=>{
                long at=day+15000+i*PgdHour;decimal stop=i%2==0?99m:95m;
                var a=new NativeEconomicAction("X",at-15000,at,1,1m,100m,1m,stop,103m,at+PgdHour,2,"TEST","TEST"){GeometryRecipe="G"+i%2};
                decimal net=i%2==0?4m:-4m;
                return new NativeEconomicActionOutcome(a,at+1,at+2,at+3,at+3,100m,101m,net+1m,1m,0m,0m,0m,0m,net,1m,"TEST",true,true);
            }).ToArray();
            model.AddDay(rows,day+PgdDay);
            if(d==4&&model.Fit() is not null)throw new InvalidDataException("PGD_MATURITY_SUPPORT");
        }
        long next=9*PgdDay+15000;
        NativeEconomicAction A(decimal stop)=>new("X",next-15000,next,1,1m,100m,1m,stop,103m,next+PgdHour,2,"TEST","TEST");
        var f=model.Fit()??throw new InvalidDataException("PGD_FIT_MISSING");
        var a=f.Predict(A(99m));var b=f.Predict(A(95m));
        if(Math.Abs(a.Prior.Net)>1e-12||a.Ridge.Net<=b.Ridge.Net||a.Ridge.Cdf.Zip(a.Ridge.Cdf.Skip(1)).Any(x=>x.First>x.Second)||
            f.Rows!=48||f.Days!=8||f.Latest>=next/PgdDay*PgdDay)
            throw new InvalidDataException("PGD_CONTINUOUS_GEOMETRY_ORACLE");
        Console.WriteLine("PGD_DISTRIBUTION_PROOF_SUCCESS");return 0;
    }
    public static int RunPooledGeometryDistribution(string root,string output)
    {
        using var summary=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"summary.json")));
        if(summary.RootElement.GetProperty("Study").GetString()!=CompatibleActionStudy)throw new InvalidDataException("PGD_ORIGINAL_STUDY");
        var reports=new List<object>();int total=0,totalPhysical=0;
        foreach(string source in new[]{"CURRENT_EXPOSED","EARLIER_13W_EXPOSED"})
        {
            string dir=Path.Combine(root,source);
            var original=XFrozenRows(dir,"forecasts").Select(x=>x.Deserialize<XScored>(Json)!).ToArray();
            var targets=XFrozenRows(dir,"targets").ToDictionary(XFrozenKey);
            if(original.Length!=targets.Count||original.Select(x=>(x.Model,x.Symbol,x.H,x.At)).Distinct().Count()!=original.Length)
                throw new InvalidDataException("PGD_ORIGINAL_ROSTER");
            var physical=new Dictionary<string,PgdOffer>(StringComparer.Ordinal);
            foreach(var x in original)
            {
                var t=targets[(x.Model,x.Symbol,x.H,x.At)];
                var a=t.GetProperty("Action").Deserialize<NativeEconomicAction>(Json)!;
                var y=t.GetProperty("Outcome").Deserialize<NativeEconomicActionOutcome>(Json);
                if(x.Source!=source||x.Forecast.DecisionAt!=x.At||x.Forecast.LatestAvailableAt>=x.At||a.DecisionAt!=x.At||
                    a.Symbol!=x.Symbol||a.Side!=x.Side||a.GeometryRecipe!=x.Role||a.CostScenario!=2||
                    a.ComparableTargetKey!=x.Forecast.TargetKey||!NativeActionTargets.Valid(a)||a.DiagnosticHorizonAt-a.DecisionAt!=x.H*PgdHour||
                    y is not null&&(y.Action!=a||y.AvailableAt<y.ClosedAt||y.ClosedAt<=a.DecisionAt)||
                    x.ActualNet.HasValue&&(y is null||!y.MatureAt(long.MaxValue)||y.Net!=x.ActualNet||y.Gross!=x.ActualGross||y.AvailableAt!=x.ActualAvailableAt)||
                    y is not null&&y.MatureAt(long.MaxValue)&&x.ActualNet!=y.Net)
                    throw new InvalidDataException("PGD_TARGET_FORECAST_PARITY");
                if(!physical.TryGetValue(a.Identity,out var o))physical.Add(a.Identity,o=new(a,y,new()));
                if(o.Action!=a||o.Outcome!=y||o.Appearances.Any(z=>z.Phase!=x.Phase))throw new InvalidDataException("PGD_PHYSICAL_CONFLICT");
                o.Appearances.Add(x);
            }
            total+=original.Length;totalPhysical+=physical.Count;
            var fits=new Dictionary<string,(PgdForecast Prior,PgdForecast Ridge)>(StringComparer.Ordinal);
            var scores=new Dictionary<(string Model,string Phase,string Symbol,int H,string Support),PgdScore>();
            var daily=new Dictionary<(string Phase,int H,long Day,string Support),PgdScore>();
            var coverage=new Dictionary<string,int>();
            void Count(string s)=>coverage[s]=coverage.GetValueOrDefault(s)+1;
            foreach(var group in physical.Values.GroupBy(o=>PgdKey(o.Action)))
            {
                var labels=group.Select(o=>o.Outcome).OfType<NativeEconomicActionOutcome>().Where(y=>y.MatureAt(long.MaxValue))
                    .GroupBy(y=>y.AvailableAt/PgdDay).OrderBy(g=>g.Key).Select(g=>(Day:g.Key,Rows:g.OrderBy(y=>y.Identity,StringComparer.Ordinal).ToArray())).ToArray();
                var bank=new PgdNormal();int k=0;
                foreach(var day in group.GroupBy(o=>o.Action.DecisionAt/PgdDay).OrderBy(g=>g.Key))
                {
                    long cutoff=day.Key*PgdDay;
                    while(k<labels.Length&&labels[k].Day<day.Key){bank.AddDay(labels[k].Rows,cutoff);k++;}
                    var fit=bank.Fit();
                    foreach(var o in day.OrderBy(o=>o.Action.DecisionAt).ThenBy(o=>o.Action.Identity,StringComparer.Ordinal))
                    {
                        if(fit is null){Count("INSUFFICIENT_POOLED_SUPPORT");continue;}
                        var pair=fit.Predict(o.Action);fits.Add(o.Action.Identity,pair);
                        string support=bank.Exact(o.Action.ComparableTargetKey)?"EXACT_KEY_SUPPORTED":"POOLED_ONLY_SUPPORTED";
                        Count(support);var y=o.Outcome;
                        if(y is null||!y.MatureAt(long.MaxValue)){Count("UNKNOWN_TARGET");continue;}
                        Count("KNOWN_SUPPORTED_TARGET");Count("KNOWN_"+support);
                        foreach(var x in o.Appearances)
                        {
                            var key=(x.Model,x.Phase,x.Symbol,x.H,support);
                            if(!scores.TryGetValue(key,out var sc))scores.Add(key,sc=new());
                            sc.Add(pair.Prior,pair.Ridge,x,y);
                        }
                        // One physical target per day aggregate, not a vote by
                        // the number of frozen predictor appearances.
                        var first=o.Appearances.OrderBy(x=>x.Model,StringComparer.Ordinal).First();
                        var dk=(first.Phase,first.H,day.Key,support);
                        if(!daily.TryGetValue(dk,out var ds))daily.Add(dk,ds=new());
                        ds.Add(pair.Prior,pair.Ridge,first,y);
                    }
                }
            }
            var choices=new Dictionary<(string Phase,int H,string Method),PgdChoice>();
            foreach(var origin in physical.Values.GroupBy(o=>(o.Action.Symbol,o.Action.DecisionAt,H:(o.Action.DiagnosticHorizonAt-o.Action.DecisionAt)/PgdHour)))
            {
                var first=origin.First().Appearances[0];var pool=origin.Where(o=>fits.ContainsKey(o.Action.Identity)).ToArray();
                foreach(string method in new[]{"PRIOR","RIDGE"})
                {
                    var key=(first.Phase,first.H,method);
                    if(!choices.TryGetValue(key,out var sc))choices.Add(key,sc=new());
                    // The diagnostic ranks expected NET per predicted margin-hour.
                    // No portfolio feasibility, risk budget or fill is inferred.
                    var choice=pool.Select(o=>(Offer:o,Fit:method=="PRIOR"?fits[o.Action.Identity].Prior:fits[o.Action.Identity].Ridge))
                        .Where(x=>x.Fit.Net>0&&x.Fit.MarginHours>0).OrderByDescending(x=>x.Fit.Net/x.Fit.MarginHours)
                        .ThenBy(x=>x.Fit.Loss).ThenBy(x=>x.Offer.Action.Identity,StringComparer.Ordinal).FirstOrDefault();
                    sc.Add(choice.Offer);
                }
            }
            reports.Add(new{Source=source,OriginalForecasts=original.Length,UniquePhysicalOffers=physical.Count,Coverage=coverage,
                Scores=scores.Select(x=>new{x.Key.Model,x.Key.Phase,x.Key.Symbol,x.Key.H,x.Key.Support,Metrics=x.Value.Receipt()}),
                DailyPhysical=daily.Select(x=>new{x.Key.Phase,x.Key.H,x.Key.Day,x.Key.Support,Metrics=x.Value.Receipt()}),
                Choices=choices.Select(x=>new{x.Key.Phase,x.Key.H,x.Key.Method,Metrics=x.Value.Receipt()})});
        }
        if(total!=65979||totalPhysical!=42545)throw new InvalidDataException("PGD_ACCEPTED_PHYSICAL_TOTAL");
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=PgdStudy,OriginalForecasts=total,UniquePhysicalOffers=totalPhysical,
            Reports=reports,CdfThresholdEur=PgdThresholds,RidgePenalty=1,SameSupport=true,WholeMatureDayPrefix=true,ExactGeometryIdentityPreserved=true,
            SelectedGeometryUniverseOnly=true,DistributionMarginalsNotJointPath=true,OriginalPoliciesReplayed=0,OriginalLabelsRegenerated=0,
            SourceBrokerRequests=0,Orders=0,CloudActivated=false,PortfolioEvaluated=false,IndependentConfirmation=false},Json));return 0;
    }
}
