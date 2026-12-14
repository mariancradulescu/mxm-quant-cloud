using System.Runtime.CompilerServices;

namespace Mxm.Core;

internal sealed record NativeSourceObservation(long At,long AvailableAt,decimal[] Features,
    decimal Outcome,decimal Favorable,decimal Adverse);
internal sealed record NativeSourceForecast(decimal Mean,decimal Lower,decimal Upper,decimal PositiveFraction,
    decimal Favorable,decimal Adverse,decimal ValidationLoss,int Samples,int TrainingDays,int ValidationDays,
    int Rank,int[] RedundantFeatures,long LatestAvailableAt,int HorizonBars,decimal PriceRange);
// Completed price context can be useful without an executable quote/contract.
// Supplying a series never makes the instrument an executable market frame.
public sealed record NativeSourceSeries(string Symbol,string? AssetClass,NativeClosedMarketBar[] Bars);

// Price-information models, never a reconstructed fill or realized NET.
// Feature blocks: local H1 return; multiscale structure; activity/range;
// same-class and equal-class-weight cross-asset information. Every ablation
// uses the identical complete, aligned rows, including adverse outcomes.
internal sealed record NativeSourceDayLoss(long Day,decimal SquaredError);
internal sealed record NativeSourceCandidate(int Mask,NativeSourceForecast Forecast,NativeSourceDayLoss[] Validation);

internal static class NativeComplementarySources
{
    const long Day=86_400_000L;
    internal static readonly int[] Masks={0,1,2,4,3,5,6,7};
    sealed record Column(int Index,double Mean,double Scale,double[] Projection,double ResidualScale,double Coefficient);
    sealed record Model(double Intercept,Column[] Columns,int[] Redundant)
    {
        internal double Predict(decimal[] x)
        {
            var basis=new double[Columns.Length];double value=Intercept;
            for(int i=0;i<Columns.Length;i++)
            {
                var c=Columns[i];double v=((double)x[c.Index]-c.Mean)/c.Scale;
                for(int j=0;j<i;j++)v-=c.Projection[j]*basis[j];
                basis[i]=v/c.ResidualScale;value+=basis[i]*c.Coefficient;
            }
            return value;
        }
    }
    static int[] Columns(int mask)=>new[]{0}.Concat((mask&1)!=0?new[]{1,2}:Array.Empty<int>())
        .Concat((mask&2)!=0?new[]{3,4}:Array.Empty<int>()).Concat((mask&4)!=0?new[]{5,6}:Array.Empty<int>()).ToArray();
    static double[] Weights(NativeSourceObservation[] rows)
    {
        var counts=rows.GroupBy(x=>x.AvailableAt/Day).ToDictionary(g=>g.Key,g=>g.Count());
        return rows.Select(x=>1d/(counts.Count*counts[x.AvailableAt/Day])).ToArray();
    }
    static Model Fit(NativeSourceObservation[] rows,int mask,int[]? activeColumns=null)
    {
        var weights=Weights(rows);double mean=rows.Select((r,i)=>(double)r.Outcome*weights[i]).Sum();
        var columns=new List<Column>();var basis=new List<double[]>();var redundant=new List<int>();
        foreach(int k in Columns(mask).Where(k=>activeColumns is null||activeColumns.Contains(k)))
        {
            double center=rows.Select((r,i)=>(double)r.Features[k]*weights[i]).Sum();
            var x=rows.Select(r=>(double)r.Features[k]-center).ToArray();
            double scale=Math.Sqrt(x.Select((v,i)=>v*v*weights[i]).Sum());
            if(scale<1e-10){redundant.Add(k);continue;}
            for(int i=0;i<x.Length;i++)x[i]/=scale;
            var projections=new double[basis.Count];
            // Orthogonalize on older fit rows only. Duplicate or linearly
            // dependent sources add no rank, weight or fictitious support.
            for(int j=0;j<basis.Count;j++)
            {
                projections[j]=x.Select((v,i)=>v*basis[j][i]*weights[i]).Sum();
                for(int i=0;i<x.Length;i++)x[i]-=projections[j]*basis[j][i];
            }
            double residualScale=Math.Sqrt(x.Select((v,i)=>v*v*weights[i]).Sum());
            if(residualScale<1e-8){redundant.Add(k);continue;}
            for(int i=0;i<x.Length;i++)x[i]/=residualScale;
            double coefficient=rows.Select((r,i)=>((double)r.Outcome-mean)*x[i]*weights[i]).Sum()/1.25d;
            columns.Add(new(k,center,scale,projections,residualScale,coefficient));basis.Add(x);
        }
        return new(mean,columns.ToArray(),redundant.ToArray());
    }
    internal static NativeSourceForecast? Estimate(IEnumerable<NativeSourceObservation> history,decimal[] target,
        long at,int mask,int horizon=1,decimal priceRange=1m,Action<NativeSourceDayLoss[]>? captureValidation=null,int[]? activeColumns=null)
    {
        if(mask is <0 or >7||horizon is <1 or >2||target.Length!=7||priceRange<=0m)
            throw new ArgumentException("COMPLEMENTARY_SOURCE_OPTIONS");
        var eligible=history.Where(r=>r.At<r.AvailableAt&&r.AvailableAt<at&&r.Features.Length==7&&
            r.Favorable>=0m&&r.Adverse>=0m).ToArray();
        if(eligible.Select(r=>r.At).Distinct().Count()!=eligible.Length)throw new ArgumentException("COMPLEMENTARY_SOURCE_DUPLICATE_STATE");
        var rows=eligible.OrderBy(r=>r.At).TakeLast(72).ToArray();
        var dates=rows.Select(r=>r.AvailableAt/Day).Distinct().OrderBy(x=>x).ToArray();
        if(dates.Length<3)return null;
        long split=dates[^2]*Day;
        var train=rows.Where(r=>r.AvailableAt<split).ToArray();
        // Decision and outcome must remain on the validation side. This
        // purges labels crossing the internal fit/calibration boundary.
        var validation=rows.Where(r=>r.At>=split&&r.AvailableAt>=split).ToArray();
        if(train.Length<16||validation.Length<8||validation.Select(r=>r.AvailableAt/Day).Distinct().Count()<2)return null;
        var older=Fit(train,mask,activeColumns);var w=Weights(validation);
        var errors=validation.Select(r=>(double)r.Outcome-older.Predict(r.Features)).ToArray();
        double correction=errors.Select((v,i)=>v*w[i]).Sum();
        double loss=errors.Select((v,i)=>v*v*w[i]).Sum()/horizon;
        // Only older fit predictions against already available calibration
        // labels. This optional diagnostic leaves the original fit unchanged.
        if(captureValidation is not null)
            captureValidation(validation.Select((r,i)=>(Day:r.AvailableAt/Day,Error:errors[i]))
                .GroupBy(r=>r.Day).OrderBy(g=>g.Key)
                .Select(g=>new NativeSourceDayLoss(g.Key,(decimal)(g.Average(r=>r.Error*r.Error)/horizon))).ToArray());
        var days=validation.Select((r,i)=>(Day:r.AvailableAt/Day,Error:errors[i],Weight:w[i])).GroupBy(r=>r.Day)
            .Select(g=>g.Sum(r=>r.Error*r.Weight)/g.Sum(r=>r.Weight)).ToArray();
        double sampleVariance=errors.Select((v,i)=>(v-correction)*(v-correction)*w[i]).Sum();
        double sem=Math.Max(Math.Sqrt(sampleVariance/Math.Max(1,validation.Length-1)),
            Math.Sqrt(days.Sum(v=>(v-correction)*(v-correction))/(days.Length*(days.Length-1d))));
        var current=Fit(rows,mask,activeColumns);double predicted=current.Predict(target),mean=predicted+correction;
        decimal Weighted(Func<NativeSourceObservation,decimal> get)=>validation.Select((r,i)=>get(r)*(decimal)w[i]).Sum();
        decimal probability=(decimal)validation.Select((r,i)=>predicted+errors[i]>0?w[i]:0d).Sum();
        return new((decimal)mean,(decimal)(mean-sem),(decimal)(mean+sem),probability,
            Weighted(r=>r.Favorable),Weighted(r=>r.Adverse),(decimal)loss,rows.Length,
            train.Select(r=>r.AvailableAt/Day).Distinct().Count(),days.Length,current.Columns.Length,current.Redundant,
            rows.Max(r=>r.AvailableAt),horizon,priceRange);
    }
    // Experimental source selector on identical already matured labels.
    // The local model is the control. Require paired improvement exceeding
    // one day-cluster standard error; this is a development heuristic, not
    // a significance test, economic admission gate or independent evidence.
    internal static NativeSourceCandidate SelectAdaptive(IReadOnlyList<NativeSourceCandidate> candidates)
    {
        if(candidates.Count==0||candidates.Select(c=>c.Mask).Distinct().Count()!=candidates.Count||
            candidates.Any(c=>c.Mask is <0 or >7)||!candidates.Any(c=>c.Mask==0))
            throw new ArgumentException("ADAPTIVE_SOURCE_CANDIDATES");
        var baseline=candidates.Single(c=>c.Mask==0);
        var reference=baseline.Forecast;
        var days=baseline.Validation.Select(d=>d.Day).ToArray();
        if(days.Length<2||days.Distinct().Count()!=days.Length||days.Length!=reference.ValidationDays||
            candidates.Any(c=>!c.Validation.Select(d=>d.Day).SequenceEqual(days)||
                c.Validation.Any(d=>d.SquaredError<0m)||c.Forecast.Samples!=reference.Samples||
                c.Forecast.TrainingDays!=reference.TrainingDays||c.Forecast.ValidationDays!=reference.ValidationDays||
                c.Forecast.HorizonBars!=reference.HorizonBars||c.Forecast.LatestAvailableAt!=reference.LatestAvailableAt||
                c.Forecast.PriceRange!=reference.PriceRange))
            throw new ArgumentException("ADAPTIVE_SOURCE_UNPAIRED_VALIDATION");
        var best=baseline;decimal bestGain=0m;
        int Complexity(int mask)=>(mask&1)+((mask>>1)&1)+((mask>>2)&1);
        foreach(var candidate in candidates.Where(c=>c.Mask!=0)
            .OrderBy(c=>Complexity(c.Mask)).ThenBy(c=>c.Forecast.Rank).ThenBy(c=>c.Mask))
        {
            var gains=baseline.Validation.Zip(candidate.Validation,(a,b)=>a.SquaredError-b.SquaredError).ToArray();
            decimal mean=gains.Average();
            if(mean<=bestGain)continue;
            double se=Math.Sqrt(gains.Sum(v=>Math.Pow((double)(v-mean),2))/(gains.Length*(gains.Length-1d)));
            if((double)mean<=se)continue;
            best=candidate;bestGain=mean;
        }
        return best;
    }
    static decimal Range(NativeClosedMarketBar bar,decimal previous)=>Math.Max(bar.High-bar.Low,
        Math.Max(Math.Abs(bar.High-previous),Math.Abs(bar.Low-previous)));
    static NativeClosedMarketBar[] Prefix(NativeClosedMarketBar[] bars,long at,int maximumBars=72)
    {
        int lo=0,hi=bars.Length;
        while(lo<hi){int m=lo+(hi-lo)/2;if(bars[m].CloseAt<at)lo=m+1;else hi=m;}
        return bars[Math.Max(0,lo-maximumBars)..lo];
    }
    internal static NativeSourceSeries[] ClosedSeries(IEnumerable<NativeSourceSeries> series,long at,int maximumBars=72)
    {
        if(maximumBars is not (72 or 288))throw new ArgumentException("CLOSED_CONTEXT_HISTORY_SCOPE");
        return series.Select(s=>s with {Bars=Prefix(s.Bars,at,maximumBars)}).ToArray();
    }
    internal static (NativeSourceObservation[] Rows,decimal[] Target,decimal Range)? Observations(
        NativeSourceSeries[] series,string symbol,long at,int horizon)
    {
        var local=series.SingleOrDefault(x=>x.Symbol==symbol);
        if(local?.AssetClass is null||horizon is <1 or >2)return null;
        var bars=Prefix(local.Bars,at);if(bars.Length<40)return null;
        var peers=series.Where(x=>x.Symbol!=symbol&&x.AssetClass is not null)
            .Select(x=>(x.AssetClass,Rows:Prefix(x.Bars,at).ToDictionary(b=>(b.OpenAt,b.CloseAt))))
            .ToArray();
        decimal[]? Features(int i)
        {
            if(i<12||bars.Skip(i-12).Take(13).Any(b=>b.Low<=0m||b.High<b.Low||b.OpenAt>=b.CloseAt)||
                Enumerable.Range(i-11,12).Any(j=>bars[j-1].CloseAt!=bars[j].OpenAt))return null;
            var b=bars[i];decimal range=Range(b,bars[i-1].Close);if(range<=0m)return null;
            var prior=bars.Skip(i-6).Take(6).ToArray();decimal volume=prior.Average(x=>(decimal)x.TickVolume);
            decimal oldRange=Enumerable.Range(i-6,6).Average(j=>Range(bars[j],bars[j-1].Close));
            if(volume<=0m||oldRange<=0m)return null;
            var aligned=peers.Where(p=>p.Rows.ContainsKey((b.OpenAt,b.CloseAt))).ToArray();
            var same=aligned.Where(p=>p.AssetClass==local.AssetClass).ToArray();
            var other=aligned.Where(p=>p.AssetClass!=local.AssetClass).GroupBy(p=>p.AssetClass).ToArray();
            if(same.Length<2||other.Length<2)return null;
            decimal PeerMove(Dictionary<(long,long),NativeClosedMarketBar> p)
            {var q=p[(b.OpenAt,b.CloseAt)];return q.Open>0m?(q.Close-q.Open)/q.Open:0m;}
            if(aligned.Any(p=>p.Rows[(b.OpenAt,b.CloseAt)].Open<=0m))return null;
            decimal path=Enumerable.Range(i-11,12).Sum(j=>Math.Abs(bars[j].Close-bars[j-1].Close));
            return new[]{(b.Close-bars[i-1].Close)/range,(b.Close-bars[i-4].Close)/range,
                path>0m?(b.Close-bars[i-12].Close)/path:0m,b.TickVolume/volume-1m,range/oldRange-1m,
                same.Average(p=>PeerMove(p.Rows))*b.Close/range,other.Average(g=>g.Average(p=>PeerMove(p.Rows)))*b.Close/range};
        }
        var target=Features(bars.Length-1);if(target is null)return null;
        var rows=new List<NativeSourceObservation>();
        for(int i=12;i+horizon<bars.Length;i++)
        {
            var features=Features(i);if(features is null)continue;
            if(Enumerable.Range(i+1,horizon).Any(j=>bars[j-1].CloseAt!=bars[j].OpenAt))continue;
            var state=bars[i];decimal range=Range(state,bars[i-1].Close);
            var labels=bars.Skip(i+1).Take(horizon).ToArray();
            rows.Add(new(state.CloseAt,bars[i+horizon].CloseAt,features,(bars[i+horizon].Close-state.Close)/range,
                Math.Max(0m,(labels.Max(b=>b.High)-state.Close)/range),Math.Max(0m,(state.Close-labels.Min(b=>b.Low))/range)));
        }
        return (rows.ToArray(),target,Range(bars[^1],bars[^2].Close));
    }
    internal static NativeSourceForecast? Forecast(NativeSourceSeries[] series,string symbol,long at,int mask)
    {
        // Horizon choice uses normalized internal chronological validation
        // loss, never realized outcomes following this decision. It does not
        // impose an exit time or a holding-duration rule.
        var forecasts=new List<NativeSourceForecast>();
        foreach(int horizon in new[]{1,2})
            if(Observations(series,symbol,at,horizon) is { } data&&
                Estimate(data.Rows,data.Target,at,mask,horizon,data.Range) is { } f)forecasts.Add(f);
        return forecasts.OrderBy(f=>f.ValidationLoss).ThenBy(f=>f.HorizonBars).FirstOrDefault();
    }
    static readonly ConditionalWeakTable<object,Dictionary<(string Symbol,long At),Dictionary<int,NativeSourceForecast?>>> cache=new();
    internal static NativeSourceForecast? Forecast(Ucp1MarketFrame market,Ucp1Frame? frame,long at,int mask)
    {
        if(frame is null||frame.At!=at||market.ClosedBars?.DecisionAt!=at)return null;
        if(frame.ContextualH1Sources?.Any(s=>s.Bars.Any(b=>b.CloseAt>=at))==true)return null;
        object identity=frame.ContextualH1Sources??(object)frame.Markets;
        var bySymbol=cache.GetOrCreateValue(identity);
        // A shared immutable completed context is reusable until its next H1
        // state. No quote, cost, capital or execution decision is cached here.
        long clock=frame.ContextualH1Sources is not null?0:at;
        lock(bySymbol)
        {
            if(!bySymbol.TryGetValue((market.Symbol,clock),out var byMask))bySymbol.Add((market.Symbol,clock),byMask=new());
            if(byMask.TryGetValue(mask,out var saved))return saved;
            var series=frame.ContextualH1Sources??frame.Markets.Where(m=>m.ClosedBars?.DecisionAt==at).Select(m=>new NativeSourceSeries(m.Symbol,m.OfficialAssetClass,
                m.EconomicTransitionWindows?.FirstOrDefault(w=>w.Timeframe==NativeBarTimeframe.H1&&w.Ready&&w.Bars.All(b=>b.CloseAt<at))?.Bars
                ??Array.Empty<NativeClosedMarketBar>())).ToArray();
            var result=Forecast(series,market.Symbol,at,mask);byMask.Add(mask,result);return result;
        }
    }
}
