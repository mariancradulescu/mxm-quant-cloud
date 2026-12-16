using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

// OHLC-only causal ablation. No executable price, funded portfolio or promotion authority.
internal static class EstateCrossContext
{
    const long Hour=3600000, Day=86400000;
    static readonly HashSet<string> Reference=new("EURUSD,US500,XAUUSD,BTCUSD,AAPL.US,SpotBrent,GBPUSD,USDJPY,EURJPY,GER40-F,XAGUSD,ETHUSD,SpotCrude".Split(','),StringComparer.Ordinal);
    static readonly long Selection=new DateTimeOffset(2026,5,1,0,0,0,TimeSpan.Zero).ToUnixTimeMilliseconds();
    static readonly long Exposed=new DateTimeOffset(2026,8,1,0,0,0,TimeSpan.Zero).ToUnixTimeMilliseconds();
    static readonly JsonSerializerOptions Opt=new(){NumberHandling=JsonNumberHandling.AllowReadingFromString};
    record Item(string Symbol,string Timeframe,string File,string Sha256,int Rows);
    record Series(string Symbol,string Timeframe,NativeClosedMarketBar[] Bars);
    record Peer(double ReferenceSum,int ReferenceCount,double ExtendedSum,int ExtendedCount);
    static double Move(NativeClosedMarketBar b)=>(double)((b.Close-b.Open)/b.Open)*1000d;
    static string Hash(string path){using var s=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();}
    static void Need(bool b,string error){if(!b)throw new InvalidDataException(error);}
    sealed class Fit(int n)
    {
        readonly double[,] xx=new double[n,n];
        readonly double[] xy=new double[n];
        readonly HashSet<long> days=new();
        public int Count{get;private set;}
        public bool Ready=>Count>=24&&days.Count>=5;
        public void Add(double[] x,double y,long available)
        {
            Count++;days.Add(available/Day);
            for(int i=0;i<n;i++){xy[i]+=x[i]*y;for(int j=0;j<n;j++)xx[i,j]+=x[i]*x[j];}
        }
        public double Predict(double[] x)
        {
            var a=new double[n,n+1];
            for(int i=0;i<n;i++){for(int j=0;j<n;j++)a[i,j]=xx[i,j]+(i==j?1d:0d);a[i,n]=xy[i];}
            for(int i=0;i<n;i++)
            {
                double d=a[i,i];Need(d>0&&double.IsFinite(d),"ESTATE_RIDGE_POSITIVE");
                for(int j=i;j<=n;j++)a[i,j]/=d;
                for(int k=0;k<n;k++)if(k!=i){double f=a[k,i];for(int j=i;j<=n;j++)a[k,j]-=f*a[i,j];}
            }
            double result=0;for(int i=0;i<n;i++)result+=x[i]*a[i,n];
            Need(double.IsFinite(result),"ESTATE_PREDICTION_FINITE");return result;
        }
    }
    sealed class Score
    {
        public long N,BaseHits,ExpandedHits,BaseActive,ExpandedActive;
        public double BaseSE,ExpandedSE,ZeroSE,InvertedSE,BaseSigned,ExpandedSigned;
        public void Add(double a,double b,double actual)
        {
            N++;BaseSE+=(a-actual)*(a-actual);ExpandedSE+=(b-actual)*(b-actual);
            ZeroSE+=actual*actual;InvertedSE+=(-b-actual)*(-b-actual);
            if(a!=0){BaseActive++;BaseHits+=Math.Sign(a)*actual>0?1:0;BaseSigned+=Math.Sign(a)*actual;}
            if(b!=0){ExpandedActive++;ExpandedHits+=Math.Sign(b)*actual>0?1:0;ExpandedSigned+=Math.Sign(b)*actual;}
        }
        public object Report()=>new{Matched=N,BaseActive,ExpandedActive,BaseHits,ExpandedHits,
            BaseMse=N==0?(double?)null:BaseSE/N,ExpandedMse=N==0?(double?)null:ExpandedSE/N,
            ZeroControlMse=N==0?(double?)null:ZeroSE/N,InvertedExpandedControlMse=N==0?(double?)null:InvertedSE/N,
            BaseSignedCloseMove=N==0?(double?)null:BaseSigned/N,ExpandedSignedCloseMove=N==0?(double?)null:ExpandedSigned/N};
    }
    sealed record Example(long Available,double[] A,double[] B,double Actual);
    sealed class Pair(int a,int b)
    {
        readonly Fit left=new(a),right=new(b);
        readonly Queue<Example> pending=new();
        readonly Score selection=new(),exposed=new();
        public long CommonFeatures,MissingFeatures,TargetGaps,TrainingUpdates;
        public void Advance(long at)
        {
            while(pending.TryPeek(out var x)&&x.Available<at)
            {
                pending.Dequeue();left.Add(x.A,x.Actual,x.Available);right.Add(x.B,x.Actual,x.Available);TrainingUpdates++;
            }
        }
        public void Observe(long at,double[]? x,double[]? y,long maturity,double? actual)
        {
            Advance(at);
            if(x is null||y is null){MissingFeatures++;return;}CommonFeatures++;
            if(actual is null){TargetGaps++;return;}
            if(left.Ready&&right.Ready&&at>=Selection)
            {
                // Both models share identical scored and training support; no future selection.
                if((at<Exposed)==(maturity<Exposed))
                    (at<Exposed?selection:exposed).Add(left.Predict(x),right.Predict(y),actual.Value);
            }
            pending.Enqueue(new(maturity,x,y,actual.Value));
        }
        public object Report()=>new{CommonFeatures,MissingFeatures,TargetGaps,TrainingUpdates,Selection=selection.Report(),Exposed=exposed.Report()};
    }

    // Incremental candidate: compare individually signed donor effects on the same
    // causal clock. Every skill observation is a forecast made before its label.
    sealed class Expert
    {
        readonly Fit local=new(3), augmented=new(4);
        double localLoss, donorLoss;
        public int Scored {get;private set;}
        public bool Ready=>local.Ready&&augmented.Ready;
        public double Skill=>Scored>=24&&localLoss>0?1-donorLoss/localLoss:0;
        public (double Local,double Donor)? Predict(double[] x,double feature)
            => Ready?(local.Predict(x),augmented.Predict(x.Append(feature).ToArray())):null;
        public void Mature(double[] x,double feature,double actual,long maturity,(double Local,double Donor)? forecast)
        {
            if(forecast is {} f)
            {
                localLoss+=(f.Local-actual)*(f.Local-actual);
                donorLoss+=(f.Donor-actual)*(f.Donor-actual);
                Scored++;
            }
            local.Add(x,actual,maturity);
            augmented.Add(x.Append(feature).ToArray(),actual,maturity);
        }
    }
    sealed record DonorObservation(string Key,double Feature,(double Local,double Donor)? Forecast);
    sealed record AdaptiveObservation(long Maturity,double[] Local,double[] Equal,double Actual,DonorObservation[] Donors);
    sealed class Adaptive
    {
        readonly Fit local=new(3),equal=new(4);
        readonly Dictionary<string,Expert> experts=new(StringComparer.Ordinal);
        readonly Queue<AdaptiveObservation> pending=new();
        readonly Score[] selection=Enumerable.Range(0,4).Select(_=>new Score()).ToArray();
        readonly Score[] exposed=Enumerable.Range(0,4).Select(_=>new Score()).ToArray();
        readonly Dictionary<string,long> used=new(StringComparer.Ordinal);
        public long Matured {get;private set;}
        public long NoEligibleDonor {get;private set;}
        public void Advance(long at)
        {
            while(pending.TryPeek(out var z)&&z.Maturity<at)
            {
                pending.Dequeue();Matured++;
                local.Add(z.Local,z.Actual,z.Maturity);equal.Add(z.Equal,z.Actual,z.Maturity);
                foreach(var d in z.Donors)experts[d.Key].Mature(z.Local,d.Feature,z.Actual,z.Maturity,d.Forecast);
            }
        }
        public void Observe(long at,double[] x,double[] b,Dictionary<string,double> features,long maturity,double? actual)
        {
            Advance(at);
            var ds=new List<DonorObservation>();
            var ranked=new List<(string Key,double Skill,double Correction)>();
            foreach(var (key,value) in features.OrderBy(z=>z.Key,StringComparer.Ordinal))
            {
                if(!experts.TryGetValue(key,out var e)){e=new Expert();experts.Add(key,e);}
                var p=e.Predict(x,value);ds.Add(new(key,value,p));
                if(p is {} f&&e.Skill>0)ranked.Add((key,e.Skill,f.Donor-f.Local));
            }
            var ordered=ranked.OrderByDescending(z=>z.Skill).ThenBy(z=>z.Key,StringComparer.Ordinal).ToArray();
            if(local.Ready&&equal.Ready&&at>=Selection)
            {
                double baseline=local.Predict(x),pool=equal.Predict(b);
                var h=ordered.Where(z=>z.Key.StartsWith("H1:",StringComparison.Ordinal)).ToArray();
                double Mix((string Key,double Skill,double Correction)[] list,int k)
                {
                    var top=list.Take(k).ToArray();double weight=top.Sum(z=>z.Skill);
                    return baseline+(weight>0?top.Sum(z=>z.Skill*z.Correction)/weight:0);
                }
                // The fallback is the local forecast, not an artificial missing-data rejection.
                double[] predictions={baseline,Mix(h,1),Mix(h,4),Mix(ordered,4)};
                if(actual is {} y&&(at<Exposed)==(maturity<Exposed))
                {
                    var scores=at<Exposed?selection:exposed;
                    for(int i=0;i<predictions.Length;i++)scores[i].Add(pool,predictions[i],y);
                    if(ordered.Length==0)NoEligibleDonor++;
                    foreach(var z in ordered.Take(4)){used.TryGetValue(z.Key,out long n);used[z.Key]=n+1;}
                }
            }
            if(actual is {} v)pending.Enqueue(new(maturity,x,b,v,ds.ToArray()));
        }
        public object Report()=>new{Matured,NoEligibleDonor,ExpertCount=experts.Count,
            Alternatives=new[]{"Local","H1Top1","H1Top4","H1M15M5Top4"},
            Selection=selection.Select(s=>s.Report()).ToArray(),Exposed=exposed.Select(s=>s.Report()).ToArray(),
            SelectedDonors=used.OrderByDescending(z=>z.Value).ThenBy(z=>z.Key,StringComparer.Ordinal).ToDictionary(z=>z.Key,z=>z.Value),
            Experts=experts.OrderBy(z=>z.Key,StringComparer.Ordinal).Select(z=>new{Key=z.Key,z.Value.Scored,z.Value.Skill}).ToArray()};
    }

    sealed class AdaptiveV2
    {
        readonly NativeDonorCorrection engine=new();
        readonly Score selection=new(),exposed=new(),selectionNoPool=new(),exposedNoPool=new(),selectionPool=new(),exposedPool=new();
        readonly Dictionary<(string Phase,string Key),(long Count,double Weight,double Correction,int MinPaired,int MaxPaired,double MinSkill,double MaxSkill)> used=new();
        long issued,missingPool,noDonor,unmatured;
        public void Observe(long at,double own,bool poolKnown,NativeDonorCorrection.Feature[] features,long maturity,double? actual)
        {
            var p=engine.Observe(at,maturity,own,0,features,actual);
            if(!p.Ready||at<Selection)return;
            issued++;
            if(!poolKnown)missingPool++;
            if(p.Selected.Length==0)noDonor++;
            string phase=at<Exposed?"Selection":"Exposed";
            // Actual availability affects score only, never the prediction.
            foreach(var d in p.Selected)
            {
                var key=(phase,d.Key);var old=used.GetValueOrDefault(key);
                used[key]=(old.Count+1,old.Weight+d.Weight,old.Correction+d.Weight*d.Correction,
                    old.Count==0?d.PairedScores:Math.Min(old.MinPaired,d.PairedScores),Math.Max(old.MaxPaired,d.PairedScores),
                    old.Count==0?d.Skill:Math.Min(old.MinSkill,d.Skill),Math.Max(old.MaxSkill,d.Skill));
            }
            if(actual is not double y||(at<Exposed)!=(maturity<Exposed)){unmatured++;return;}
            (at<Exposed?selection:exposed).Add(p.Local,p.Adaptive,y);
            if(!poolKnown)(at<Exposed?selectionNoPool:exposedNoPool).Add(p.Local,p.Adaptive,y);
            else (at<Exposed?selectionPool:exposedPool).Add(p.Local,p.Adaptive,y);
        }
        public object Report()=>new{Issued=issued,MissingPool=missingPool,NoDonor=noDonor,Unscored=unmatured,
            LocalControl="OWN_CLOSED_H1_ONLY",Selection=selection.Report(),Exposed=exposed.Report(),
            SelectionWithoutBothPools=selectionNoPool.Report(),ExposedWithoutBothPools=exposedNoPool.Report(),
            SelectionWithBothPools=selectionPool.Report(),ExposedWithBothPools=exposedPool.Report(),
            DonorUsage=used.OrderBy(x=>x.Key.Phase,StringComparer.Ordinal).ThenBy(x=>x.Key.Key,StringComparer.Ordinal)
                .Select(x=>new{x.Key.Phase,x.Key.Key,x.Value.Count,x.Value.Weight,x.Value.Correction,x.Value.MinPaired,x.Value.MaxPaired,x.Value.MinSkill,x.Value.MaxSkill}).ToArray(),
            GroupDeduplicated=true,DonorSpecificSupportsDisclosed=true,DecayedPairedSkillHalfLifeDays=7};
    }
    static Dictionary<long,double> Fine(NativeClosedMarketBar[] bars,int n)
    {
        var result=new Dictionary<long,double>();
        for(int i=n-1;i<bars.Length;i++)
        {
            if(bars[i].CloseAt%Hour!=0||bars[i].CloseAt-bars[i-n+1].OpenAt!=Hour)continue;
            bool contiguous=true;double previous=0;
            for(int j=i-n+1;j<i;j++){if(bars[j].CloseAt!=bars[j+1].OpenAt){contiguous=false;break;}previous+=Move(bars[j]);}
            if(contiguous)result.Add(bars[i].CloseAt,Move(bars[i])-previous/(n-1));
        }
        return result;
    }
    public static int SelfTest()
    {
        var p=new Pair(1,2);
        for(int i=1;i<=30;i++)p.Observe(i*Day+1,new[]{1d},new[]{1d,2d},(i+1)*Day,3d);
        Need(p.TrainingUpdates==29,"ESTATE_STRICT_MATURITY");
        p.Advance(31*Day);Need(p.TrainingUpdates==29,"ESTATE_EQUAL_CLOCK_NOT_AVAILABLE");
        p.Advance(31*Day+1);Need(p.TrainingUpdates==30,"ESTATE_RELEASE_AFTER_CLOCK");
        var f=new Fit(1);for(int i=1;i<=30;i++)f.Add(new[]{1d},2d,i*Day);
        Need(f.Ready&&Math.Abs(f.Predict(new[]{1d})-60d/31d)<1e-10,"ESTATE_RIDGE_LITERAL");
        var e=new Expert();
        for(int i=1;i<=80;i++){double v=i%2==0?1d:-1d;var x=new[]{1d,0d,0d};var pred=e.Predict(x,v);e.Mature(x,v,-3*v,i*Day,pred);}
        Need(e.Skill>0.9&&e.Predict(new[]{1d,0d,0d},1d)!.Value.Donor<0,"ESTATE_ADAPTIVE_INVERSE_DONOR");
        var ad=new Adaptive();ad.Observe(Day,new[]{1d,0d,0d},new[]{1d,0d,0d,0d},new(){["H1:test"]=1},2*Day,1);
        ad.Advance(2*Day);Need(ad.Matured==0,"ESTATE_ADAPTIVE_EQUAL_CLOCK");
        ad.Advance(2*Day+1);Need(ad.Matured==1,"ESTATE_ADAPTIVE_STRICT_MATURITY");
        NativeDonorCorrection.SelfTest();
        return 0;
    }
    public static int Run(string root,string manifestPath,string output,bool adaptive=false,bool adaptiveV2=false)
    {
        var roster=JsonSerializer.Deserialize<Item[]>(File.ReadAllBytes(manifestPath),Opt)!;
        Need(roster.Length==709&&roster.Select(x=>(x.Symbol,x.Timeframe)).Distinct().Count()==709&&roster.Select(x=>x.Symbol).Distinct().Count()==111,"ESTATE_EXACT_ROSTER");
        var coverage=new List<object>();var peers=new Dictionary<long,Peer>();
        var hourly=new Dictionary<string,NativeClosedMarketBar[]>(StringComparer.Ordinal);
        var donors=new Dictionary<long,Dictionary<string,double>>();
        var fine=new Dictionary<(string,string),Dictionary<long,double>>();
        foreach(var item in roster)
        {
            string path=Path.GetFullPath(Path.Combine(root,item.File));
            Need(path.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&Hash(path)==item.Sha256,"ESTATE_BOUND_MEMBER_HASH");
            var s=JsonSerializer.Deserialize<Series>(File.ReadAllBytes(path),Opt)!;var bars=s.Bars;
            Need(s.Symbol==item.Symbol&&s.Timeframe==item.Timeframe&&bars.Length==item.Rows,"ESTATE_BOUND_MEMBER_IDENTITY");
            long gaps=0;
            for(int i=0;i<bars.Length;i++)
            {
                var b=bars[i];Need(b.OpenAt<b.CloseAt&&b.Low>0&&b.Low<=Math.Min(b.Open,b.Close)&&b.High>=Math.Max(b.Open,b.Close),"ESTATE_BAR_GEOMETRY");
                if(i>0){Need(bars[i-1].CloseAt<=b.OpenAt,"ESTATE_BAR_ORDER");if(bars[i-1].CloseAt<b.OpenAt)gaps++;}
                if(item.Timeframe is "M5" or "M15")Need(b.CloseAt-b.OpenAt==(item.Timeframe=="M5"?300000:900000),"ESTATE_FINE_WIDTH");
                if(item.Timeframe=="H1")
                {
                    Need(b.CloseAt-b.OpenAt==Hour,"ESTATE_H1_WIDTH");
                    if(!peers.TryGetValue(b.CloseAt,out var old))old=new(0,0,0,0);
                    double m=Move(b);
                    if(adaptive||adaptiveV2)
                    {
                        if(!donors.TryGetValue(b.CloseAt,out var row)){row=new(StringComparer.Ordinal);donors.Add(b.CloseAt,row);}
                        row.Add(item.Symbol,m);
                    }
                    peers[b.CloseAt]=Reference.Contains(item.Symbol)?old with{ReferenceSum=old.ReferenceSum+m,ReferenceCount=old.ReferenceCount+1}:old with{ExtendedSum=old.ExtendedSum+m,ExtendedCount=old.ExtendedCount+1};
                }
            }
            coverage.Add(new{item.Symbol,item.Timeframe,item.Sha256,item.Rows,FirstOpen=bars.Length==0?(long?)null:bars[0].OpenAt,
                FirstClose=bars.Length==0?(long?)null:bars[0].CloseAt,LastClose=bars.Length==0?(long?)null:bars[^1].CloseAt,CalendarGapIntervals=gaps});
            if(!Reference.Contains(item.Symbol))continue;
            if(item.Timeframe=="H1")hourly.Add(item.Symbol,bars);
            if(item.Timeframe is "M15" or "M5")fine.Add((item.Symbol,item.Timeframe),Fine(bars,item.Timeframe=="M15"?4:12));
        }
        var results=new List<object>();
        foreach(var (symbol,bars) in hourly.OrderBy(x=>x.Key,StringComparer.Ordinal))
        {
            var ab=new Pair(3,4);var m15=new Pair(4,5);var m5=new Pair(5,6);var adaptiveFit=new Adaptive();var v2Fit=new AdaptiveV2();
            fine.TryGetValue((symbol,"M15"),out var f15);fine.TryGetValue((symbol,"M5"),out var f5);
            long extendedDonorOccurrences=0,referenceDonorOccurrences=0;
            for(int i=0;i<bars.Length;i++)
            {
                var h=bars[i];long at=h.CloseAt+1;var peer=peers[h.CloseAt];double own=Move(h);
                double[]? a=peer.ReferenceCount>1?new[]{1d,own,(peer.ReferenceSum-own)/(peer.ReferenceCount-1)}:null;
                double[]? b=a is not null&&peer.ExtendedCount>0?new[]{a[0],a[1],a[2],peer.ExtendedSum/peer.ExtendedCount}:null;
                double[]? c=b is not null&&f15 is not null&&f15.TryGetValue(h.CloseAt,out double f)?b.Append(f).ToArray():null;
                double[]? d=c is not null&&f5 is not null&&f5.TryGetValue(h.CloseAt,out double g)?c.Append(g).ToArray():null;
                if(b is not null){extendedDonorOccurrences+=peer.ExtendedCount;referenceDonorOccurrences+=peer.ReferenceCount-1;}
                double? actual=i+1<bars.Length&&bars[i+1].OpenAt==h.CloseAt&&bars[i+1].CloseAt==h.CloseAt+Hour?
                    (double)((bars[i+1].Close-h.Close)/h.Close)*1000d:null;
                if(adaptiveV2)
                {
                    var features=new List<NativeDonorCorrection.Feature>();
                    foreach(long lag in new[]{0L,Hour})
                        if(donors.TryGetValue(h.CloseAt-lag,out var row))
                            foreach(var (key,value) in row)
                                if(key!=symbol)features.Add(new("H1:"+key+":"+(lag/Hour),key,value));
                    if(f15 is not null&&f15.TryGetValue(h.CloseAt,out double f15v))features.Add(new("M15:local","LOCAL_FINE",f15v));
                    if(f5 is not null&&f5.TryGetValue(h.CloseAt,out double f5v))features.Add(new("M5:local","LOCAL_FINE",f5v));
                    v2Fit.Observe(at,own,b is not null,features.ToArray(),h.CloseAt+Hour,actual);
                }
                else if(adaptive)
                {
                    adaptiveFit.Advance(at);
                    if(a is not null&&b is not null)
                    {
                        var features=new Dictionary<string,double>(StringComparer.Ordinal);
                        foreach(long lag in new[]{0L,Hour})
                            if(donors.TryGetValue(h.CloseAt-lag,out var row))
                                foreach(var (key,value) in row)
                                    if(key!=symbol)features.Add("H1:"+key+":"+(lag/Hour),value);
                        if(f15 is not null&&f15.TryGetValue(h.CloseAt,out double f15v))features.Add("M15:local",f15v);
                        if(f5 is not null&&f5.TryGetValue(h.CloseAt,out double f5v))features.Add("M5:local",f5v);
                        adaptiveFit.Observe(at,a,b,features,h.CloseAt+Hour,actual);
                    }
                }
                else{ab.Observe(at,a,b,h.CloseAt+Hour,actual);m15.Observe(at,b,c,h.CloseAt+Hour,actual);m5.Observe(at,c,d,h.CloseAt+Hour,actual);}
            }
            if(adaptiveV2)results.Add(new{Symbol=symbol,AdaptiveV2=v2Fit.Report()});
            else if(adaptive)results.Add(new{Symbol=symbol,Adaptive=adaptiveFit.Report()});
            else results.Add(new{Symbol=symbol,ExtendedDonorOccurrences=extendedDonorOccurrences,ReferenceDonorOccurrences=referenceDonorOccurrences,
                Breadth=ab.Report(),M15Increment=m15.Report(),M5Increment=m5.Report()});
        }
        Need(hourly.Count==13,"ESTATE_REFERENCE_TARGETS");
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=adaptiveV2?"OWNER_ESTATE_DONOR_CAUSAL_V2":adaptive?"OWNER_ESTATE_ADAPTIVE_DONOR_1":"OWNER_ESTATE_CROSS_CONTEXT_1",ManifestSha256=Hash(manifestPath),
            Coverage=coverage,Results=results,PriceInformationOnly=true,Scale="return times 1000",PortfolioEvaluated=false,
            IndependentConfirmationCertified=false,Orders=0,CloudActivated=false}));
        return 0;
    }
}
