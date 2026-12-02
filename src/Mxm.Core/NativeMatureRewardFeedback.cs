namespace Mxm.Core;

// Stage-specific prequential monetary reward calibration. Experimental and
// not an admission policy. Observer and funded feedback remain separate;
// all outcomes are normalized by the risk that was known at that stage.
internal static class NativeMatureRewardFeedback
{
    const long Day=86_400_000L;
    internal sealed record Outcome(string Id,string Symbol,string Family,int Side,long At,long ClosedAt,long AvailableAt,
        decimal GrossR,decimal NetR);
    internal sealed record Error(string Id,string Symbol,string Family,int Side,string Stage,long At,long ClosedAt,long AvailableAt,
        decimal GrossErrorR,decimal NetErrorR,decimal ProbabilityError);
    internal sealed record Fit(decimal GrossR,decimal NetR,decimal Positive,int Days,int Observations,string Cohort);
    internal sealed record Forecast(Fit Baseline,Fit Adaptive,int FeedbackDays,int FeedbackObservations,decimal FeedbackWeight);

    static bool Valid(string id,string symbol,string family,int side,long at,long close,long ready)
        =>!string.IsNullOrWhiteSpace(id)&&!string.IsNullOrWhiteSpace(symbol)&&!string.IsNullOrWhiteSpace(family)&&
            side is 1 or -1&&at>=0&&at<=close&&close<=ready;

    // Identity and chronology validated at ingestion. The query also enforces
    // strict maturity, including when a settlement coincides with a decision.
    internal static void Validate(IEnumerable<Outcome> rows)
    {
        var a=rows.ToArray();
        if(a.Any(x=>!Valid(x.Id,x.Symbol,x.Family,x.Side,x.At,x.ClosedAt,x.AvailableAt))||
            a.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=a.Length||
            a.Select(x=>(x.Symbol,x.Family,x.Side,x.At)).Distinct().Count()!=a.Length)
            throw new ArgumentException("MATURE_REWARD_OBSERVER_IDENTITY");
    }

    static (T[] Rows,string Cohort) Pool<T>(T[] all,string symbol,Func<T,string> name,Func<T,long> ready,int minDays)
    {
        int Days(IEnumerable<T> rows)=>rows.Select(x=>ready(x)/Day).Distinct().Count();
        var local=all.Where(x=>name(x)==symbol).ToArray();
        if(Days(local)>=minDays)return (local,"LOCAL");
        // Pooling includes losing observations and is driven only by support.
        // Never pool across family or side, or select a cohort by its payoff.
        if(Days(all)>=minDays&&all.Select(name).Distinct(StringComparer.Ordinal).Count()>=2)
            return (all,"FAMILY_SIDE");
        return (Array.Empty<T>(),"INSUFFICIENT");
    }
    static (decimal Gross,decimal Net,decimal Positive,int Days) Means<T>(T[] rows,Func<T,string> symbol,
        Func<T,long> ready,Func<T,decimal> gross,Func<T,decimal> net,Func<T,decimal> positive)
    {
        var days=rows.GroupBy(x=>ready(x)/Day).Select(day=>
        {
            var syms=day.GroupBy(symbol).Select(g=>(Gross:g.Average(gross),Net:g.Average(net),Positive:g.Average(positive))).ToArray();
            return (Gross:syms.Average(x=>x.Gross),Net:syms.Average(x=>x.Net),Positive:syms.Average(x=>x.Positive));
        }).ToArray();
        return (days.Average(x=>x.Gross),days.Average(x=>x.Net),days.Average(x=>x.Positive),days.Length);
    }

    internal static Forecast? Predict(IEnumerable<Outcome> observer,IEnumerable<Error> errors,string symbol,string family,int side,
        string stage,long at,int days=30,int minimumDays=5,decimal priorDays=5m)
    {
        if(string.IsNullOrWhiteSpace(symbol)||string.IsNullOrWhiteSpace(family)||side is not (1 or -1)||
            stage is not ("ADMISSION" or "FILL")||at<0||days<minimumDays||minimumDays<1||priorDays<=0m)
            throw new ArgumentException("MATURE_REWARD_QUERY");
        long from=at-days*Day;
        var rows=observer.Where(x=>x.Family==family&&x.Side==side&&x.AvailableAt>=from&&x.AvailableAt<at).ToArray();
        var pool=Pool(rows,symbol,x=>x.Symbol,x=>x.AvailableAt,minimumDays);
        if(pool.Rows.Length==0)return null;
        var m=Means(pool.Rows,x=>x.Symbol,x=>x.AvailableAt,x=>x.GrossR,x=>x.NetR,x=>x.NetR>0m?1m:0m);
        var original=new Fit(m.Gross,m.Net,m.Positive,m.Days,pool.Rows.Length,pool.Cohort);
        var feedback=errors.Where(x=>x.Stage==stage&&x.Family==family&&x.Side==side&&x.AvailableAt>=from&&x.AvailableAt<at).ToArray();
        if(feedback.Any(x=>!Valid(x.Id,x.Symbol,x.Family,x.Side,x.At,x.ClosedAt,x.AvailableAt))||
            feedback.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=feedback.Length)
            throw new ArgumentException("MATURE_REWARD_FEEDBACK_IDENTITY");
        var e=Pool(feedback,symbol,x=>x.Symbol,x=>x.AvailableAt,minimumDays);
        if(e.Rows.Length==0)return new(original,original,0,0,0m);
        var correction=Means(e.Rows,x=>x.Symbol,x=>x.AvailableAt,x=>x.GrossErrorR,x=>x.NetErrorR,x=>x.ProbabilityError);
        decimal w=correction.Days/(correction.Days+priorDays);
        var adapted=original with{GrossR=original.GrossR+w*correction.Gross,
            NetR=original.NetR+w*correction.Net,
            Positive=Math.Clamp(original.Positive+w*correction.Positive,0m,1m),
            Cohort=original.Cohort+"/MATURE_"+stage+"_"+e.Cohort};
        return new(original,adapted,correction.Days,e.Rows.Length,w);
    }
}
