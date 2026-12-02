namespace Mxm.Core;

public sealed record NativeRegimeTransitionState(int Slow,int Fast,int RangeShift,int? RelativeImpulse)
{
    internal string Key => $"{Slow}/{Fast}/{RangeShift}/{RelativeImpulse?.ToString()??"MISSING"}";
}

// Price/context states are hypotheses, never future returns. Every label used
// below has already closed and settled before the current decision.
internal static class NativeRegimeTransition
{
    internal static (int Shape,int Expansion)? Shape(NativeClosedMarketBar[] bars,long at,int side)
    {
        if(side is not (1 or -1)||bars.Length<6||bars.Any(b=>b.CloseAt>=at||b.CloseAt<=b.OpenAt||b.High<=b.Low)||
            bars.Zip(bars.Skip(1),(a,b)=>a.CloseAt==b.OpenAt).Any(ok=>!ok))return null;
        var prior=bars.TakeLast(5).Take(4).ToArray();var last=bars[^1];
        decimal hi=prior.Max(b=>b.High),lo=prior.Min(b=>b.Low);
        int shape=last.Close>hi?side:last.Close<lo?-side:
            last.Low<lo&&last.Close>lo&&last.Close>last.Open?2*side:
            last.High>hi&&last.Close<hi&&last.Close<last.Open?-2*side:
            Math.Sign(last.Close-last.Open)==Math.Sign(bars[^2].Close-bars[^2].Open)?
                3*side*Math.Sign(last.Close-last.Open):0;
        return (shape,Math.Sign((last.High-last.Low)-prior.Average(b=>b.High-b.Low)));
    }

    internal static NativeRegimeTransitionState? Describe(Ucp1MarketFrame market,Ucp1Frame frame,int side)
    {
        NativeBarWindow? Window(Ucp1MarketFrame m,NativeBarTimeframe tf)=>m.ClosedBars?.DecisionAt==frame.At?
            m.ClosedBars.Windows.SingleOrDefault(w=>w.Timeframe==tf&&w.Ready):null;
        var slow=Window(market,NativeBarTimeframe.H1);var fast=Window(market,NativeBarTimeframe.M15);
        if(slow is null||fast is null||Shape(slow.Bars,frame.At,side) is not { } s||
            Shape(fast.Bars,frame.At,side) is not { } f)return null;
        decimal Impulse(NativeClosedMarketBar[] b)=>(b[^1].Close-b[^1].Open)/b[^1].Open-
            (b[^2].Close-b[^2].Open)/b[^2].Open;
        var peers=frame.Markets.Where(m=>m.Symbol!=market.Symbol&&market.OfficialAssetClass is not null&&
            m.OfficialAssetClass==market.OfficialAssetClass).Select(m=>Window(m,NativeBarTimeframe.H1))
            .OfType<NativeBarWindow>().Where(w=>w.ExpectedCloseAt==slow.ExpectedCloseAt&&w.Bars.Length>=2&&
                w.Bars.TakeLast(2).Select(b=>(b.OpenAt,b.CloseAt)).SequenceEqual(slow.Bars.TakeLast(2).Select(b=>(b.OpenAt,b.CloseAt)))&&
                w.Bars.TakeLast(2).All(b=>b.CloseAt<frame.At&&b.Open>0m)).ToArray();
        int? relative=peers.Length>0&&slow.Bars.TakeLast(2).All(b=>b.Open>0m)?
            Math.Sign(side*(Impulse(slow.Bars)-peers.Average(w=>Impulse(w.Bars)))):null;
        return new(s.Shape,f.Shape,s.Expansion,relative);
    }

    internal static NativeEurPayoff? Estimate(IEnumerable<NativeEurCalibrationOutcome> history,string family,int side,
        NativeEurDecisionContext context,long at,int minimumEpisodes,int minimumDays,decimal penalty)
    {
        if(context.RegimeTransition is not { } state)return null;
        int? Direction(NativeEurDecisionContext c)=>c.ClosedStates.SingleOrDefault(s=>s.Timeframe==NativeBarTimeframe.H1)?.Direction;
        var rows=history.Where(x=>x.Family==family&&x.Side==side&&x.RiskEur>0m&&x.AvailableAt<at&&
            x.ClosedAt<=x.AvailableAt&&x.Context?.RegimeTransition is not null&&Direction(x.Context)==Direction(context)).ToArray();
        bool Supported(NativeEurCalibrationOutcome[] pool)=>pool.Length>=minimumEpisodes&&
            pool.Select(x=>x.ClosedAt/86_400_000L).Distinct().Count()>=minimumDays;
        // Predetermined support hierarchy. A supported losing state is never
        // discarded to search for a profitable coarser one.
        for(int level=0;level<3;level++)
        {
            bool Match(NativeRegimeTransitionState x)=>x.Slow==state.Slow&&
                (level>=2||x.Fast==state.Fast)&&(level>=1||x.RangeShift==state.RangeShift&&x.RelativeImpulse==state.RelativeImpulse);
            var matched=rows.Where(x=>Match(x.Context!.RegimeTransition!)).ToArray();
            var local=matched.Where(x=>x.Context!.Symbol==context.Symbol).ToArray();
            NativeEurCalibrationOutcome[] pool=local;bool transfer=false;
            if(!Supported(pool)&&context.AssetClass is not null)
            {
                pool=matched.Where(x=>x.Context!.Symbol!=context.Symbol&&x.Context.AssetClass==context.AssetClass).ToArray();
                transfer=true;
                if(pool.Select(x=>x.Context!.Symbol).Distinct().Count()<2)continue;
            }
            if(!Supported(pool))continue;
            var value=NativeCenteredLifecycle.Estimate(pool,family,side,context,at,1m,0m,
                minimumEpisodes,minimumDays,penalty,transfer);
            return value is null?null:value with {Cohort=value.Cohort+"/REGIME_TRANSITION_LEVEL:"+level};
        }
        return null;
    }
}
