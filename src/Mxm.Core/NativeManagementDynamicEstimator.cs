namespace Mxm.Core;

// A mark is a decision-time observation, not an outcome. No future episode
// fields enter this state. Mark gaps and changes of residual volume break
// the sampled trajectory; no interpolation or assumed intrabar extrema.
public sealed record NativeManagementDynamicMark(string Book,string Episode,long Sequence,long At,long OpenedAt,
    decimal Units,decimal Risk,decimal Liquidate,decimal NetMark,decimal Margin,
    string? Method=null,string? Target=null,long? Horizon=null,decimal? OriginalMean=null,decimal? OriginalProbability=null);
public sealed record NativeManagementDynamicState(NativeManagementDynamicMark Mark,
    decimal? ChangePerHour,decimal? Giveback,decimal? Favorable,decimal? Adverse,
    decimal? OriginalMeanChange,decimal? OriginalProbabilityChange,long? PreviousAt);
public sealed class NativeManagementDynamicPrefix
{
    sealed record Segment(NativeManagementDynamicMark Last,decimal Max,decimal Min);
    readonly Dictionary<(string,string),Segment> active=new();
    readonly Dictionary<(string,string),long> lastClock=new();
    public void Break(string book,string episode,long at)
    {
        var key=(book,episode);
        if(lastClock.TryGetValue(key,out long prior)&&at<prior)throw new ArgumentException("DYNAMIC_PREFIX_CLOCK");
        lastClock[key]=at;active.Remove(key);
    }
    public NativeManagementDynamicState Observe(NativeManagementDynamicMark m)
    {
        if(string.IsNullOrWhiteSpace(m.Book)||string.IsNullOrWhiteSpace(m.Episode)||m.Sequence<=0||
            m.OpenedAt>m.At||m.Units<=0m||m.Risk<=0m||m.Margin<0m||
            m.OriginalProbability is <0m or >1m)throw new ArgumentException("DYNAMIC_MARK_DOMAIN");
        var key=(m.Book,m.Episode);
        if(lastClock.TryGetValue(key,out long clock)&&m.At<=clock)
        {
            if(m.At<clock)throw new ArgumentException("DYNAMIC_PREFIX_CLOCK");
            Break(m.Book,m.Episode,m.At);
            return new(m,null,null,null,null,null,null,null);
        }
        lastClock[key]=m.At;
        if(!active.TryGetValue(key,out var p)||p.Last.Units!=m.Units||p.Last.OpenedAt!=m.OpenedAt)
        {
            active[key]=new(m,m.NetMark,m.NetMark);
            return new(m,null,null,null,null,null,null,null);
        }
        if(p.Last.Sequence>=m.Sequence)throw new ArgumentException("DYNAMIC_PREFIX_SEQUENCE");
        var max=Math.Max(p.Max,m.NetMark);var min=Math.Min(p.Min,m.NetMark);
        bool comparable=m.Method is not null&&m.Target is not null&&m.Method==p.Last.Method&&m.Target==p.Last.Target&&m.Horizon==p.Last.Horizon;
        active[key]=new(m,max,min);
        return new(m,(m.NetMark-p.Last.NetMark)*3600000m/(m.At-p.Last.At),
            max-m.NetMark,Math.Max(0m,max),Math.Max(0m,-min),
            comparable&&m.OriginalMean is decimal a&&p.Last.OriginalMean is decimal b?a-b:null,
            comparable&&m.OriginalProbability is decimal c&&p.Last.OriginalProbability is decimal d?c-d:null,p.Last.At);
    }
}
public sealed record NativeManagementDynamicSample(NativeManagementDynamicState State,long AvailableAt,
    decimal Outcome,string Target,string FundingScope);
public sealed record NativeManagementDynamicForecast(decimal Mean,decimal ResidualRms,decimal PositiveProbability,
    decimal ExpectedPositive,decimal ExpectedAdverse,int Episodes,int EntryDays,long LatestAvailableAt);

public sealed class NativeManagementDynamicEstimator
{
    const long Day=86400000L;
    // Fixed ex ante; standardised covariates, intercept never penalised.
    // 0.1 means shrink the unit-variance diagonal by a 10% ridge penalty.
    public const decimal RidgePenalty=0.1m;
    public static readonly string[] BaseModes={"ZERO","MEAN_EUR","RISK_NORMALIZED","RISK_MSE","AFFINE_EUR","AFFINE_WINSOR"};
    public static readonly string[] PathModes={"CURRENT_MATCHED","RATE","EXCURSION","PATH"};
    public static readonly string[] ForecastModes={"PATH_FORECAST_MATCHED","PATH_FORECAST_LEVEL","PATH_FORECAST_DELTA"};
    sealed record Weighted(NativeManagementDynamicSample Sample,decimal Weight);
    sealed record Model(Func<NativeManagementDynamicState,decimal?> Predict,decimal Rms,
        decimal[] Residual,decimal[] WeightPrefix,decimal[] MoneyPrefix,int Episodes,int Days,long Latest);
    readonly string book;readonly long cutoff;readonly Dictionary<string,Model> models=new(StringComparer.Ordinal);
    NativeManagementDynamicEstimator(string b,long c){book=b;cutoff=c;}
    static Weighted[] Balance(NativeManagementDynamicSample[] a)
        =>a.GroupBy(x=>x.State.Mark.Episode,StringComparer.Ordinal).SelectMany(g=>g.Select(x=>new Weighted(x,1m/g.Count()))).ToArray();
    static decimal Avg(Weighted[] a,Func<NativeManagementDynamicSample,decimal> v)
        =>a.Sum(x=>x.Weight*v(x.Sample))/a.Sum(x=>x.Weight);
    static decimal Quantile(Weighted[] a,decimal p)
    {
        decimal threshold=a.Sum(x=>x.Weight)*p,sum=0m;
        foreach(var x in a.OrderBy(x=>x.Sample.Outcome)){sum+=x.Weight;if(sum>=threshold)return x.Sample.Outcome;}
        return a.Max(x=>x.Sample.Outcome);
    }
    static bool Path(NativeManagementDynamicState s)=>s.ChangePerHour.HasValue&&s.Giveback.HasValue&&s.Favorable.HasValue&&s.Adverse.HasValue;
    static bool Forecast(NativeManagementDynamicState s)=>Path(s)&&s.Mark.OriginalMean.HasValue&&s.OriginalMeanChange.HasValue;
    static decimal[] Features(NativeManagementDynamicState s,string mode)
    {
        var m=s.Mark;
        var a=new List<decimal>{m.Risk,m.Liquidate,m.NetMark,(m.At-m.OpenedAt)/3600000m,m.Margin};
        if(mode is "RATE" or "PATH" or "PATH_FORECAST_MATCHED" or "PATH_FORECAST_LEVEL" or "PATH_FORECAST_DELTA")a.Add(s.ChangePerHour!.Value);
        if(mode is "EXCURSION" or "PATH" or "PATH_FORECAST_MATCHED" or "PATH_FORECAST_LEVEL" or "PATH_FORECAST_DELTA")
            a.AddRange(new[]{s.Giveback!.Value,s.Favorable!.Value,s.Adverse!.Value});
        if(mode is "PATH_FORECAST_LEVEL" or "PATH_FORECAST_DELTA")a.Add(m.OriginalMean!.Value);
        if(mode=="PATH_FORECAST_DELTA")a.Add(s.OriginalMeanChange!.Value);
        return a.ToArray();
    }
    static decimal Sqrt(decimal d)=>d<=0m?0m:(decimal)Math.Sqrt((double)d);
    static Func<NativeManagementDynamicState,decimal?> Ridge(Weighted[] a,string mode,bool prediction)
    {
        int n=Features(a[0].Sample.State,mode).Length;
        var raw=a.Select(x=>Features(x.Sample.State,mode)).ToArray();
        decimal w=a.Sum(x=>x.Weight),my=Avg(a,x=>x.Outcome);
        var mean=new decimal[n];var scale=new decimal[n];var z=new decimal[a.Length,n];
        for(int j=0;j<n;j++)
        {
            for(int i=0;i<a.Length;i++)mean[j]+=a[i].Weight*raw[i][j]/w;
            decimal v=0m;for(int i=0;i<a.Length;i++){decimal d=raw[i][j]-mean[j];v+=a[i].Weight*d*d/w;}
            scale[j]=Sqrt(v);
            for(int i=0;i<a.Length;i++)z[i,j]=scale[j]==0m?0m:(raw[i][j]-mean[j])/scale[j];
        }
        var mat=new decimal[n,n+1];
        for(int j=0;j<n;j++)
        {
            for(int k=0;k<n;k++){for(int i=0;i<a.Length;i++)mat[j,k]+=a[i].Weight*z[i,j]*z[i,k]/w;}
            mat[j,j]+=RidgePenalty;
            for(int i=0;i<a.Length;i++)mat[j,n]+=a[i].Weight*z[i,j]*(a[i].Sample.Outcome-my)/w;
        }
        // Positive definite ridge system; pivoting and exact zero checks.
        for(int j=0;j<n;j++)
        {
            int best=j;for(int k=j+1;k<n;k++)if(Math.Abs(mat[k,j])>Math.Abs(mat[best,j]))best=k;
            if(mat[best,j]==0m)throw new ArithmeticException("DYNAMIC_RIDGE_SINGULAR");
            for(int k=j;k<=n;k++)(mat[j,k],mat[best,k])=(mat[best,k],mat[j,k]);
            decimal pivot=mat[j,j];for(int k=j;k<=n;k++)mat[j,k]/=pivot;
            for(int i=0;i<n;i++)if(i!=j){decimal factor=mat[i,j];for(int k=j;k<=n;k++)mat[i,k]-=factor*mat[j,k];}
        }
        var beta=Enumerable.Range(0,n).Select(j=>mat[j,n]).ToArray();
        return s=>{
            if(prediction?!Forecast(s):!Path(s))return null;
            var x=Features(s,mode);decimal y=my;
            for(int j=0;j<n;j++)if(scale[j]!=0m)y+=beta[j]*(x[j]-mean[j])/scale[j];
            return y;
        };
    }
    void Add(string mode,Weighted[] a,Func<NativeManagementDynamicState,decimal?> predict)
    {
        var residual=a.Select(x=>(Value:x.Sample.Outcome-predict(x.Sample.State)!.Value,x.Weight)).OrderBy(x=>x.Value).ToArray();
        decimal total=a.Sum(x=>x.Weight),sq=residual.Sum(x=>x.Weight*x.Value*x.Value)/total;
        var wp=new decimal[residual.Length+1];var mp=new decimal[wp.Length];
        for(int i=0;i<residual.Length;i++){wp[i+1]=wp[i]+residual[i].Weight;mp[i+1]=mp[i]+residual[i].Weight*residual[i].Value;}
        models.Add(mode,new(predict,Sqrt(sq),residual.Select(x=>x.Value).ToArray(),wp,mp,
            a.Select(x=>x.Sample.State.Mark.Episode).Distinct().Count(),a.Select(x=>x.Sample.State.Mark.OpenedAt/Day).Distinct().Count(),
            a.Max(x=>x.Sample.AvailableAt)));
    }
    static bool Supported(Weighted[] a)=>a.Select(x=>x.Sample.State.Mark.Episode).Distinct().Count()>=5&&
        a.Select(x=>x.Sample.State.Mark.OpenedAt/Day).Distinct().Count()>=5;
    public static NativeManagementDynamicEstimator Fit(string book,long cutoff,IEnumerable<NativeManagementDynamicSample> source)
    {
        var all=source.ToArray();
        if(all.Any(x=>x.State.Mark.Book!=book||x.AvailableAt<x.State.Mark.At||x.State.Mark.Risk<=0m||
            x.Target!=NativeOriginalManagementLearning.Target||x.FundingScope!=NativeOriginalManagementEstimator.QualifiedFundingScope)||
            all.Select(x=>x.State.Mark.Sequence).Distinct().Count()!=all.Length)throw new ArgumentException("DYNAMIC_SAMPLE_DOMAIN");
        var m=new NativeManagementDynamicEstimator(book,cutoff);
        var matured=all.Where(x=>x.AvailableAt<cutoff).ToArray();var a=Balance(matured);
        if(!Supported(a))return m;
        decimal my=Avg(a,x=>x.Outcome),mr=Avg(a,x=>x.State.Mark.Risk);
        decimal norm=matured.GroupBy(x=>x.State.Mark.Episode).Average(g=>g.Average(x=>x.Outcome/x.State.Mark.Risk));
        decimal beta=Avg(a,x=>x.State.Mark.Risk*x.Outcome)/Avg(a,x=>x.State.Mark.Risk*x.State.Mark.Risk);
        decimal v=Avg(a,x=>(x.State.Mark.Risk-mr)*(x.State.Mark.Risk-mr));
        decimal slope=v==0m?0m:Avg(a,x=>(x.State.Mark.Risk-mr)*(x.Outcome-my))/v;
        decimal lo=Quantile(a,.05m),hi=Quantile(a,.95m);
        decimal Robust(NativeManagementDynamicSample x)=>Math.Clamp(x.Outcome,lo,hi);
        decimal ry=Avg(a,Robust),rs=v==0m?0m:Avg(a,x=>(x.State.Mark.Risk-mr)*(Robust(x)-ry))/v;
        m.Add("ZERO",a,s=>0m);m.Add("MEAN_EUR",a,s=>my);
        m.Add("RISK_NORMALIZED",a,s=>norm*s.Mark.Risk);m.Add("RISK_MSE",a,s=>beta*s.Mark.Risk);
        m.Add("AFFINE_EUR",a,s=>my+slope*(s.Mark.Risk-mr));m.Add("AFFINE_WINSOR",a,s=>ry+rs*(s.Mark.Risk-mr));
        var path=Balance(matured.Where(x=>Path(x.State)).ToArray());
        if(Supported(path))foreach(string mode in PathModes)m.Add(mode,path,Ridge(path,mode,false));
        // Forecast deltas are proxy features, never relabelled as the monetary target.
        var f=Balance(matured.Where(x=>Forecast(x.State)).ToArray());
        if(Supported(f))foreach(string mode in ForecastModes)m.Add(mode,f,Ridge(f,mode,true));
        return m;
    }
    public NativeManagementDynamicForecast? Estimate(NativeManagementDynamicState s,string mode)
    {
        if(s.Mark.Book!=book||s.Mark.At<cutoff)throw new ArgumentException("DYNAMIC_QUERY_DOMAIN");
        if(!models.TryGetValue(mode,out var m)||m.Predict(s) is not decimal y)return null;
        int l=0,h=m.Residual.Length;
        while(l<h){int mid=(l+h)/2;if(m.Residual[mid]<=-y)l=mid+1;else h=mid;}
        decimal total=m.WeightPrefix[^1],neg=m.WeightPrefix[l],pos=total-neg;
        decimal positive=Math.Max(0m,(m.MoneyPrefix[^1]-m.MoneyPrefix[l]+y*pos)/total);
        decimal adverse=Math.Max(0m,-(m.MoneyPrefix[l]+y*neg)/total);
        return new(y,m.Rms,pos/total,positive,adverse,m.Episodes,m.Days,m.Latest);
    }
}
