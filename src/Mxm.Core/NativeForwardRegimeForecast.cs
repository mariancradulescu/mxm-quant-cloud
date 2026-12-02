namespace Mxm.Core;

// Experimental price-state forecast; never treats an observed regime as a
// forecast of that regime. The caller must bind both states to closed-bar
// receipts at their respective clocks. No monetary or execution authority.
internal static class NativeForwardRegimeForecast
{
    const long Day=86_400_000L;
    internal sealed record Label(string Id,string Symbol,string Family,int Side,long At,
        long TargetAt,long AvailableAt,NativeRegimeTransitionState Origin,NativeRegimeTransitionState Target);
    internal sealed record Query(string Symbol,string Family,int Side,long At,long HorizonMs,
        NativeRegimeTransitionState Origin);
    internal sealed record Weights(decimal Slow,decimal Fast,decimal Expansion,decimal Relative);
    internal sealed record Cell(int FastShape,int Expansion,decimal Probability);
    internal sealed record Forecast(int Observations,int Days,decimal EffectiveDays,long LatestAvailableAt,Cell[] Cells)
    {
        internal decimal Up=>Cells.Where(x=>x.FastShape>0).Sum(x=>x.Probability);
        internal decimal Down=>Cells.Where(x=>x.FastShape<0).Sum(x=>x.Probability);
        internal decimal Expanding=>Cells.Where(x=>x.Expansion>0).Sum(x=>x.Probability);
    }
    static bool Valid(NativeRegimeTransitionState x)=>x.Slow is >=-3 and <=3&&x.Fast is >=-3 and <=3&&
        x.RangeShift is >=-1 and <=1&&(x.RelativeImpulse is null or >=-1 and <=1);

    // Nonnegative match bonuses, with all-zero weights as the same-clock
    // unconditional comparator. Missing peer information gives no bonus.
    // These are development hypotheses, not a calibrated optimum.
    internal static Forecast? Predict(IEnumerable<Label> history,Query q,Weights w)
    {
        if(string.IsNullOrWhiteSpace(q.Symbol)||string.IsNullOrWhiteSpace(q.Family)||
            q.Side is not (1 or -1)||q.HorizonMs<=0||q.At<0||!Valid(q.Origin)||
            w.Slow<0m||w.Fast<0m||w.Expansion<0m||w.Relative<0m)
            throw new ArgumentException("FORWARD_REGIME_QUERY");
        var rows=history.Where(x=>x.Symbol==q.Symbol&&x.Family==q.Family&&x.Side==q.Side&&
            x.AvailableAt<q.At&&x.At>=0&&x.TargetAt>x.At&&x.TargetAt-x.At==q.HorizonMs).ToArray();
        if(rows.Any(x=>string.IsNullOrWhiteSpace(x.Id)||x.TargetAt>x.AvailableAt||
            !Valid(x.Origin)||!Valid(x.Target))||
            rows.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=rows.Length||
            rows.Select(x=>x.At).Distinct().Count()!=rows.Length)
            throw new ArgumentException("FORWARD_REGIME_LABEL_IDENTITY_OR_MATURITY");
        if(rows.Length==0)return null;
        decimal Weight(Label x)=>1m+(x.Origin.Slow==q.Origin.Slow?w.Slow:0m)+
            (x.Origin.Fast==q.Origin.Fast?w.Fast:0m)+
            (x.Origin.RangeShift==q.Origin.RangeShift?w.Expansion:0m)+
            (x.Origin.RelativeImpulse is int peer&&q.Origin.RelativeImpulse==peer?w.Relative:0m);
        // Every origin-day has equal base mass regardless of call frequency.
        // Match weighting is explicit; effective days are descriptive, not
        // a claim of independent samples or a promotion threshold.
        var daily=rows.GroupBy(x=>x.At/Day).OrderBy(g=>g.Key).Select(g=>
        {
            var weighted=g.Select(x=>(Label:x,Weight:Weight(x)/g.Count())).ToArray();
            return (Rows:weighted,Mass:weighted.Sum(x=>x.Weight));
        }).ToArray();
        decimal mass=daily.Sum(g=>g.Mass),effective=mass*mass/daily.Sum(g=>g.Mass*g.Mass);
        var cellMass=new decimal[21];
        foreach(var day in daily)
            foreach(var x in day.Rows)
                cellMass[(x.Label.Target.Fast+3)*3+x.Label.Target.RangeShift+1]+=x.Weight;
        var cells=Enumerable.Range(0,21).Select(i=>new Cell(i/3-3,i%3-1,cellMass[i]/mass)).ToArray();
        return new(rows.Length,daily.Length,effective,rows.Max(x=>x.AvailableAt),cells);
    }

    // Proper multiclass score. Only score once the target label matures.
    internal static decimal Brier(Forecast prediction,NativeRegimeTransitionState target)
    {
        if(!Valid(target))throw new ArgumentException("FORWARD_REGIME_TARGET");
        return prediction.Cells.Sum(c=>
        {
            decimal error=c.Probability-(c.FastShape==target.Fast&&c.Expansion==target.RangeShift?1m:0m);
            return error*error;
        });
    }
}
