using Mxm.Core;

internal static class NativeDecisionMarkTrajectoryChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long step=300_000L,offset=15_000L,day=86_400_000L;
        var bars=Enumerable.Range(0,7*288).Select(i=>
        {
            long close=day+(i+1)*step;decimal p=100m+i*.001m;
            return new NativeClosedMarketBar(close-step,close,p,p+.02m,p-.02m,p+.001m,100);
        }).ToArray();
        var quotes=bars.Select((b,i)=>new NativeDecisionMark(b.CloseAt+offset,b.CloseAt+offset,b.CloseAt+offset,
            b.Close-.001m,b.Close+.001m+(i%3)*.0001m)).ToArray();
        long at=quotes[^13].At;
        var market=new NativeDecisionMarkTrajectory.Market(bars,quotes);
        var f=market.Estimate(at,1,3,3,true);
        check(f is not null&&f.Origin.At==at&&f.Distribution.LatestAvailableAt<at,
            "decision quote trajectory uses matched intrahour phase and strictly matured marks");
        var origin=market.At(at)!;
        var quote=new LedgerQuote("TEST",at,origin.Bid,origin.Ask,1m,1m,.001m,0m,1m);
        var value=NativeDecisionMarkTrajectory.Value(f!,quote,at,1m,origin.Bid-.1m,origin.Bid+.1m,0m,0m,0m);
        check(value is not null&&Math.Abs(value.TargetWitnessFraction+value.StopWitnessFraction+value.NeitherWitnessFraction-1m)<.000000000001m,
            "sampled path value includes executable-side entry costs and preserves probability mass");
        check(NativeDecisionMarkTrajectory.Value(f!,quote with {At=at+1},at+1,1m,origin.Bid-.1m,origin.Bid+.1m,0m,0m,0m) is null,
            "a later fill cannot reuse a partially consumed decision quote trajectory");
        check(NativeDecisionMarkTrajectory.Value(f!,quote,at,1m,origin.Bid-.1m,origin.Bid+.1m,0m,0m,null) is null,
            "unknown financing ceiling is never silently zero in monetary proxy");
        var actual=market.Outcome(at,1,3)!;
        check(NativeDecisionMarkTrajectory.ObservedValue(origin,1,3,actual,at+3*step,quote,1m,origin.Bid-.1m,origin.Bid+.1m,0m,0m,0m) is null,
            "outcome scoring requires a matured later observation clock");
        var missing=new NativeDecisionMarkTrajectory.Market(bars,quotes.Where(q=>q.At!=at+step));
        check(missing.Outcome(at,1,3) is null,"missing intermediate quote cannot become an interpolated path");
        var future=new NativeDecisionMarkTrajectory.Market(bars,quotes.Select(q=>q.At>=at+step?q with {Bid=q.Bid+5m,Ask=q.Ask+5m}:q));
        var again=future.Estimate(at,1,3,3,true);
        check(again is not null&&again.Distribution.Weights.SequenceEqual(f!.Distribution.Weights)&&
            again.Distribution.Mean(p=>p.Terminal)==f.Distribution.Mean(p=>p.Terminal),
            "future witnessed marks cannot change a prior conditional forecast");
        var up=market.Outcome(at,1,3)!;var down=market.Outcome(at,-1,3)!;
        check(up.Highs.Zip(down.Highs).Any(p=>p.First!=p.Second),"long BID and short ASK paths preserve distinct spread variation");
    }
}
