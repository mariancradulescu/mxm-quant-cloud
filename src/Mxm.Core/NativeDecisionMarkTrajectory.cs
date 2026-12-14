namespace Mxm.Core;

// Witnessed sampled liquidation-side marks, not a continuous tick path.
// A first sampled crossing is NOT a certified first barrier or execution.
internal sealed record NativeDecisionMark(long At,long BidAt,long AskAt,decimal Bid,decimal Ask);
internal static class NativeDecisionMarkTrajectory
{
    internal const long Step=300_000L,Offset=15_000L;
    internal static bool Valid(NativeDecisionMark q)=>q.At%Step==Offset&&q.BidAt<=q.At&&q.AskAt<=q.At&&
        q.At-q.BidAt<=30_000L&&q.At-q.AskAt<=30_000L&&q.Bid>0m&&q.Ask>=q.Bid;
    internal sealed record State(long At,decimal?[] Features,decimal Range,decimal Bid,decimal Ask);
    internal sealed record Forecast(State Origin,int Side,int Horizon,NativeTrajectoryDistribution Distribution);
    internal sealed record PathValue(decimal MeanNet,decimal LowerDecileNet,decimal MedianNet,decimal UpperDecileNet,
        decimal PositiveFraction,decimal TargetWitnessFraction,decimal StopWitnessFraction,decimal NeitherWitnessFraction,
        decimal MeanFavorableQuoteMove,decimal MeanAdverseQuoteMove);
    static bool ValidBar(NativeClosedMarketBar b)=>b.CloseAt-b.OpenAt==Step&&b.Low>0m&&
        b.Open>=b.Low&&b.Open<=b.High&&b.Close>=b.Low&&b.Close<=b.High;
    static decimal Range(NativeClosedMarketBar b,decimal prior)=>Math.Max(b.High-b.Low,Math.Max(Math.Abs(b.High-prior),Math.Abs(b.Low-prior)));

    internal sealed class Market
    {
        readonly Dictionary<long,NativeDecisionMark> marks;
        readonly Dictionary<long,State> states=new();
        readonly Dictionary<(int Side,int Horizon),NativeTrajectoryObservation[]> observations=new();
        internal Market(NativeClosedMarketBar[] bars,IEnumerable<NativeDecisionMark> quotes)
        {
            if(bars.Zip(bars.Skip(1)).Any(p=>p.First.CloseAt>=p.Second.CloseAt))throw new ArgumentException("DECISION_MARK_BAR_ORDER");
            marks=quotes.Where(Valid).ToDictionary(q=>q.At);
            for(int i=1;i<bars.Length;i++)
            {
                var b=bars[i];long at=b.CloseAt+Offset;
                if(!marks.TryGetValue(at,out var q)||!ValidBar(b)||!ValidBar(bars[i-1])||bars[i-1].CloseAt!=b.OpenAt)continue;
                decimal range=Range(b,bars[i-1].Close);if(range<=0m)continue;
                var x=new decimal?[7];x[0]=(b.Close-bars[i-1].Close)/range;
                // The quote displacement and spread are actually witnessed
                // AFTER the state bar, before the forward mark sequence.
                x[2]=((q.Bid+q.Ask)/2m-b.Close)/range;x[3]=(q.Ask-q.Bid)/range;
                if(i>=7&&Enumerable.Range(i-7,8).All(j=>ValidBar(bars[j]))&&
                    Enumerable.Range(i-6,7).All(j=>bars[j-1].CloseAt==bars[j].OpenAt))
                {
                    x[1]=(b.Close-bars[i-6].Close)/range;
                    decimal previous=Enumerable.Range(i-6,6).Average(j=>Range(bars[j],bars[j-1].Close));
                    if(previous>0m)x[4]=range/previous-1m;
                }
                states.Add(at,new(at,x,range,q.Bid,q.Ask));
            }
            foreach(int side in new[]{1,-1})
            foreach(int horizon in new[]{3,12})
            {
                var rows=new List<NativeTrajectoryObservation>();
                foreach(var state in states.Values.OrderBy(x=>x.At))
                    if(Outcome(state.At,side,horizon) is { } path)
                        rows.Add(new(state.At,state.At+horizon*Step,state.Features,path));
                observations.Add((side,horizon),rows.ToArray());
            }
        }
        internal State? At(long at)=>states.GetValueOrDefault(at);
        internal NativeTrajectoryPath? Outcome(long at,int side,int horizon)
        {
            if(side is not (-1 or 1)||horizon is not (3 or 12)||!states.TryGetValue(at,out var state))return null;
            decimal origin=side>0?state.Bid:state.Ask;
            var moves=new decimal[horizon];
            for(int j=0;j<horizon;j++)
            {
                if(!marks.TryGetValue(at+(j+1)*Step,out var q))return null;
                moves[j]=((side>0?q.Bid:q.Ask)-origin)/state.Range;
            }
            // One observed price at each sampling time. No high/low,
            // interpolation, continuous coverage or intraperiod ordering.
            return new(moves,moves.ToArray(),moves[^1]);
        }
        internal Forecast? Estimate(long at,int side,int horizon,int mask,bool conditional)
        {
            if(!states.TryGetValue(at,out var state)||!observations.TryGetValue((side,horizon),out var rows))return null;
            int lo=0,hi=rows.Length;long start=at-8*NativeConditionalTrajectory.Day;
            while(lo<hi){int m=lo+(hi-lo)/2;if(rows[m].At<start)lo=m+1;else hi=m;}
            // Match the decision's intrahour phase rather than recycling an
            // H1-origin path. Hourly-spaced states also avoid concentrating
            // the 72-row pilot history into a single six-hour session.
            var eligible=rows.Skip(lo).TakeWhile(r=>r.At<at)
                .Where(r=>r.At%NativeConditionalTrajectory.Hour==at%NativeConditionalTrajectory.Hour);
            var d=NativeConditionalTrajectory.Estimate(eligible,state.Features,at,mask,conditional);
            return d is null?null:new(state,side,horizon,d);
        }
    }

    // Only the fresh exact snapshot can be repriced. An off-grid fill or a
    // different quote requires new supported evidence, never the old forecast.
    internal static PathValue? Value(Forecast f,LedgerQuote q,long at,decimal units,decimal stop,decimal target,
        decimal entrySlip,decimal exitSlip,decimal? fundingCeiling)
    {
        if(f.Distribution.LatestAvailableAt>=at)return null;
        return Evaluate(f,q,at,units,stop,target,entrySlip,exitSlip,fundingCeiling);
    }
    // A matured outcome uses the same fixed current cost/FX basis for scoring,
    // but is never passed through the prospective estimator as known at origin.
    internal static PathValue? ObservedValue(State origin,int side,int horizon,NativeTrajectoryPath path,long asOf,
        LedgerQuote quote,decimal units,decimal stop,decimal target,decimal entrySlip,decimal exitSlip,decimal? fundingCeiling)
    {
        if(horizon is not (3 or 12)||path.Highs.Length!=horizon||asOf<=origin.At+horizon*Step)return null;
        var d=new NativeTrajectoryDistribution(new[]{path},new[]{1m},1,1,origin.At+horizon*Step);
        return Evaluate(new(origin,side,horizon,d),quote,origin.At,units,stop,target,entrySlip,exitSlip,fundingCeiling);
    }
    static PathValue? Evaluate(Forecast f,LedgerQuote q,long at,decimal units,decimal stop,decimal target,
        decimal entrySlip,decimal exitSlip,decimal? fundingCeiling)
    {
        if(f.Origin.At!=at||q.At!=at||f.Origin.Bid!=q.Bid||f.Origin.Ask!=q.Ask||
            units<=0m||entrySlip<0m||exitSlip<0m||
            fundingCeiling is not >=0m||q.EurCredit<=0m||q.EurDebit<q.EurCredit)return null;
        int side=f.Side;decimal now=side>0?q.Bid:q.Ask;
        if(side is not (-1 or 1)||side*(target-now)<=0m||side*(now-stop)<=0m||stop<=0m||target<=0m)return null;
        decimal entry=NativeExecutableEconomics.EntryPrice(q,side,entrySlip);
        if(entry<=0m||side*(target-entry)<=0m)return null;
        var values=new List<(decimal Net,decimal Weight,int Witness)>();
        for(int i=0;i<f.Distribution.Paths.Length;i++)
        {
            var path=f.Distribution.Paths[i];decimal[] prices=path.Highs.Select(x=>now+x*f.Origin.Range).ToArray();
            if(prices.Any(x=>x<=0m||NativeExecutableEconomics.ExitPrice(x,side,exitSlip)<=0m))return null;
            decimal mark=prices[^1];int witness=0;
            foreach(decimal price in prices)
            {
                if(side*(price-stop)<=0m){mark=price;witness=-1;break;}
                if(side*(price-target)>=0m){mark=price;witness=1;break;}
            }
            // Conditional CURRENT fee/FX basis and a debit ceiling; this is
            // a sampled-mark NET proxy, not a future realized fill or funding.
            decimal net=NativeExecutableEconomics.EstimateNet(q,q,side,units,entry,mark,exitSlip)-fundingCeiling.Value;
            values.Add((net,f.Distribution.Weights[i],witness));
        }
        decimal Mean(Func<(decimal Net,decimal Weight,int Witness),decimal> x)=>values.Sum(v=>x(v)*v.Weight);
        decimal Quantile(decimal p){decimal sum=0m;foreach(var v in values.OrderBy(x=>x.Net)){sum+=v.Weight;if(sum>=p)return v.Net;}return values.Max(x=>x.Net);}
        return new(Mean(v=>v.Net),Quantile(.1m),Quantile(.5m),Quantile(.9m),Mean(v=>v.Net>0m?1m:0m),
            Mean(v=>v.Witness==1?1m:0m),Mean(v=>v.Witness==-1?1m:0m),Mean(v=>v.Witness==0?1m:0m),
            f.Distribution.Mean(p=>p.Favorable(side))*f.Origin.Range,
            f.Distribution.Mean(p=>p.Adverse(side))*f.Origin.Range);
    }
}
