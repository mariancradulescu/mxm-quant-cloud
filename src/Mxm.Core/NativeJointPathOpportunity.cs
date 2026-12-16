using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// Conditional price-path scenarios, NOT historical executable prices. M15
// chronology is preserved; within-bar order remains unknown.
internal sealed record NativePathStep(decimal Open,decimal High,decimal Low,decimal Close);
internal sealed record NativePathExit(decimal Bid,string Cause,int BarIndex,bool Ambiguous);
internal static class NativeJointPathOpportunity
{
    internal static NativePathStep[]? Project(NativePathStep[] normalized,decimal currentBid,
        decimal scale,decimal terminalBid)
    {
        if(normalized.Length==0||currentBid<=0||scale<=0||terminalBid<=0||
            normalized.Any(x=>x.High<Math.Max(x.Open,x.Close)||x.Low>Math.Min(x.Open,x.Close)))return null;
        // Anchor at current executable BID. A deterministic drift adjustment
        // aligns the conditional scenario terminal with the causal forecast
        // residual while retaining the historical intra-bar amplitude.
        decimal drift=terminalBid-currentBid-scale*normalized[^1].Close;
        var result=new NativePathStep[normalized.Length];
        for(int i=0;i<normalized.Length;i++)
        {
            var x=normalized[i];
            decimal d0=drift*i/normalized.Length,d1=drift*(i+1)/normalized.Length;
            decimal o=currentBid+scale*x.Open+d0,c=i==normalized.Length-1?terminalBid:currentBid+scale*x.Close+d1;
            decimal hi=Math.Max(Math.Max(o,c),currentBid+scale*x.High+Math.Max(d0,d1));
            decimal lo=Math.Min(Math.Min(o,c),currentBid+scale*x.Low+Math.Min(d0,d1));
            if(lo<=0)return null;
            result[i]=new(o,hi,lo,c);
        }
        if(result[^1].Close!=terminalBid)throw new ArgumentException("PATH_TERMINAL_IDENTITY");
        return result;
    }
    internal static NativePathExit? Resolve(NativePathStep[] path,int side,decimal spread,
        decimal stop,decimal adverseStop,decimal target,bool targetEconomicallyPermitted)
    {
        if(path.Length==0||side is not (1 or -1)||spread<0||stop<=0||adverseStop<=0||
            target<=0||side*(stop-adverseStop)<0)return null;
        decimal offset=side==1?0:spread;
        for(int i=0;i<path.Length;i++)
        {
            var x=path[i];
            if(x.Low<=0||x.High<Math.Max(x.Open,x.Close)||x.Low>Math.Min(x.Open,x.Close))return null;
            bool s=side==1?x.Low+offset<=stop:x.High+offset>=stop;
            bool t=targetEconomicallyPermitted&&(side==1?x.High+offset>=target:x.Low+offset<=target);
            if(s)
            {
                // Both levels within one bar: unfavorable order, never
                // assign an optimistic target fill. Gap-through at the
                // observed scenario opening cannot improve the stop price.
                decimal open=x.Open+offset;
                decimal exit=side==1?Math.Min(adverseStop,open):Math.Max(adverseStop,open);
                if(exit-offset<=0)return null;
                return new(exit-offset,"STOP",i,s&&t);
            }
            if(t)
            {
                if(target-offset<=0)return null;
                return new(target-offset,"TARGET",i,false);
            }
        }
        return new(path[^1].Close,"TERMINAL",path.Length-1,false);
    }

    // Remaining-time diagnostic: drop fully elapsed historical bars; the
    // partial first bar retains its full adverse envelope, not invented
    // intra-bar timing. The interpolation is only an anchor, not a quote.
    internal static NativePathStep[]? ProjectRemaining(NativePathStep[] normalized,decimal currentBid,
        decimal scale,decimal terminalBid,long elapsedMs)
    {
        const long bar=900000L;
        long total=normalized.Length*bar;
        if(elapsedMs<0||elapsedMs>=total||currentBid<=0||scale<=0||terminalBid<=0)return null;
        if(elapsedMs==0)return Project(normalized,currentBid,scale,terminalBid);
        if(normalized.Any(x=>x.High<Math.Max(x.Open,x.Close)||x.Low>Math.Min(x.Open,x.Close)))return null;
        int first=(int)(elapsedMs/bar);
        decimal frac=(elapsedMs%bar)/(decimal)bar;
        decimal anchor=normalized[first].Open+frac*(normalized[first].Close-normalized[first].Open);
        decimal drift=terminalBid-currentBid-scale*(normalized[^1].Close-anchor);
        long remaining=total-elapsedMs;
        var result=new NativePathStep[normalized.Length-first];
        for(int i=first;i<normalized.Length;i++)
        {
            var x=normalized[i];
            long from=Math.Max(elapsedMs,i*bar),to=(i+1)*bar;
            decimal d0=drift*(from-elapsedMs)/remaining,d1=drift*(to-elapsedMs)/remaining;
            decimal o=i==first?currentBid:currentBid+scale*(x.Open-anchor)+d0;
            decimal c=i==normalized.Length-1?terminalBid:currentBid+scale*(x.Close-anchor)+d1;
            decimal hi=Math.Max(Math.Max(o,c),currentBid+scale*(x.High-anchor)+Math.Max(d0,d1));
            decimal lo=Math.Min(Math.Min(o,c),currentBid+scale*(x.Low-anchor)+Math.Min(d0,d1));
            if(lo<=0)return null;
            result[i-first]=new(o,hi,lo,c);
        }
        return result;
    }
    // Conditional bounds. An opening-level event has priority over the
    // unknown intra-bar sequence. Neither bound certifies executable fills.
    internal sealed record OrderedBounds(NativePathExit Lower,NativePathExit Upper,string Order);
    internal static OrderedBounds? ResolveOrdered(NativePathStep[] path,int side,decimal spread,
        decimal stop,decimal adverseStop,decimal target,bool targetEconomicallyPermitted)
    {
        if(path.Length==0||side is not (1 or -1)||spread<0||stop<=0||adverseStop<=0||target<=0||
            side*(stop-adverseStop)<0||side*(target-stop)<=0)return null;
        decimal offset=side==1?0:spread;
        bool Stop(decimal px)=>side*(px-stop)<=0;
        bool Target(decimal px)=>targetEconomicallyPermitted&&side*(px-target)>=0;
        for(int i=0;i<path.Length;i++)
        {
            var x=path[i];
            if(x.Low<=0||x.High<Math.Max(x.Open,x.Close)||x.Low>Math.Min(x.Open,x.Close))return null;
            decimal open=x.Open+offset;
            bool s=Stop((side==1?x.Low:x.High)+offset),t=Target((side==1?x.High:x.Low)+offset);
            decimal stopBid=(side==1?Math.Min(adverseStop,open):Math.Max(adverseStop,open))-offset;
            decimal targetBid=target-offset;
            if(Stop(open))
            {
                if(stopBid<=0)return null;
                var e=new NativePathExit(stopBid,"STOP",i,false);return new(e,e,"OPEN_STOP");
            }
            if(Target(open))
            {
                if(targetBid<=0)return null;
                var e=new NativePathExit(targetBid,"TARGET",i,false);return new(e,e,"OPEN_TARGET_CONDITION");
            }
            if(s&&t)
            {
                if(stopBid<=0||targetBid<=0)return null;
                return new(new(stopBid,"STOP",i,true),new(targetBid,"TARGET",i,true),"INTRABAR_UNKNOWN");
            }
            if(s)
            {
                if(stopBid<=0)return null;
                var e=new NativePathExit(stopBid,"STOP",i,false);return new(e,e,"STOP_ONLY");
            }
            if(t)
            {
                if(targetBid<=0)return null;
                var e=new NativePathExit(targetBid,"TARGET",i,false);return new(e,e,"TARGET_ONLY");
            }
        }
        var end=new NativePathExit(path[^1].Close,"TERMINAL",path.Length-1,false);
        return new(end,end,"TERMINAL");
    }
    internal static void OrderedSelfTest()
    {
        OrderedBounds? L(decimal open)=>ResolveOrdered(new[]{new NativePathStep(open,110,90,102)},1,2,95,93,105,true);
        OrderedBounds? S(decimal open)=>ResolveOrdered(new[]{new NativePathStep(open,110,90,102)},-1,2,107,109,97,true);
        if(L(106) is not {Order:"OPEN_TARGET_CONDITION",Lower.Bid:105,Upper.Bid:105}||
            L(100) is not {Order:"INTRABAR_UNKNOWN",Lower.Bid:93,Upper.Bid:105}||
            L(92) is not {Order:"OPEN_STOP",Lower.Bid:92}||
            S(94) is not {Order:"OPEN_TARGET_CONDITION",Lower.Bid:95}||
            S(100) is not {Order:"INTRABAR_UNKNOWN",Lower.Bid:107,Upper.Bid:95}||
            S(108) is not {Order:"OPEN_STOP",Lower.Bid:108})
            throw new ArgumentException("ORDERED_PATH_BOUND_TEST");
        var raw=new[]{new NativePathStep(0,2,-1,1),new NativePathStep(1,3,0,2),new NativePathStep(2,4,1,3),new NativePathStep(3,5,2,4)};
        var remaining=ProjectRemaining(raw,100,2,108,1350000);
        if(remaining is not {Length:3}||remaining[0].Open!=100||remaining[^1].Close!=108||ProjectRemaining(raw,100,2,108,3600000) is not null)
            throw new ArgumentException("ORDERED_REMAINING_HORIZON_TEST");
    }
    // Matched current-term scenario versus prior actual managed cycle,
    // a conditional transfer hypothesis, not a reconstruction of its fill.
    // Balance days and retain negative correction; shrink positive correction
    // using the lower paired mean and effective-day support.
    internal static (decimal Correction,decimal EffectiveDays,decimal Mean,decimal Lower)? Calibrate(
        decimal[] differences,decimal[] weights,long[] days,decimal equity)
    {
        if(differences.Length==0||differences.Length!=weights.Length||weights.Length!=days.Length||
            weights.Any(x=>x<=0)||equity<=0)return null;
        decimal mass=weights.Sum();
        decimal concentration=Enumerable.Range(0,weights.Length).GroupBy(i=>days[i])
            .Sum(g=>{decimal w=g.Sum(i=>weights[i])/mass;return w*w;});
        decimal effective=1m/concentration;
        if(days.Distinct().Count()<2)return null; // lower mean not finite on one day
        var u=NativeRobustEconomicUtility.Evaluate(differences,weights,days,equity,true);
        decimal conservative=Math.Min(0m,u.MeanEur)+Math.Max(0m,u.LowerMeanEur);
        return (conservative*effective/(effective+5m),effective,u.MeanEur,u.LowerMeanEur);
    }

    internal static void SelfTest()
    {
        var normalized=new[]{new NativePathStep(0,2,-1,1),new NativePathStep(1,3,0,2)};
        var p=Project(normalized,100,2,106)!;
        if(p[^1].Close!=106||p.Any(x=>x.Low<=0||x.High<Math.Max(x.Open,x.Close)))throw new ArgumentException("PATH_PROJECT_TEST");
        var stop=Resolve(new[]{new NativePathStep(100,110,90,102)},1,2,95,93,105,true);
        if(stop is not {Cause:"STOP",Ambiguous:true,Bid:93})throw new ArgumentException("PATH_AMBIGUOUS_LONG");
        var shortStop=Resolve(new[]{new NativePathStep(100,110,90,102)},-1,2,107,109,96,true);
        if(shortStop is not {Cause:"STOP",Ambiguous:true,Bid:107})throw new ArgumentException("PATH_AMBIGUOUS_SHORT");
        var target=Resolve(new[]{new NativePathStep(100,106,99,103),new NativePathStep(103,104,89,90)},1,2,95,93,105,true);
        if(target is not {Cause:"TARGET",BarIndex:0,Bid:105})throw new ArgumentException("PATH_DISTINCT_BAR_ORDER");
        if(Resolve(new[]{new NativePathStep(100,106,99,103)},1,2,95,93,105,false) is not {Cause:"TERMINAL"})
            throw new ArgumentException("PATH_TARGET_COST_GATE");
        var c=Calibrate(new[]{-2m,-2m,1m},new[]{.25m,.25m,.5m},new[]{1L,1L,2L},300m);
        if(c is null||c.Value.Correction>=0m||c.Value.EffectiveDays!=2m||
            Calibrate(new[]{1m},new[]{1m},new[]{1L},300m) is not null)throw new ArgumentException("PATH_CALIBRATION_TEST");
    }
}

// One liquidation-equity basis. No claim that modeled stop stress is a
// certified worst case. Unknown inputs cannot generate risk headroom.
internal sealed record NativeHeldStress(string Id,decimal? CurrentLiquidation,decimal? AdverseLiquidation);
internal sealed record NativePendingStress(string Id,decimal? AdditionalLoss);
internal sealed record NativeResidualStress(decimal CurrentDeficit,decimal HeldLoss,decimal PendingLoss,decimal TotalLoss,
    decimal Headroom,bool StrictlyWithinLimit);
internal static class NativeResidualStressBudget
{
    internal static NativeResidualStress? Evaluate(decimal? peak,decimal? equity,
        NativeHeldStress[] held,NativePendingStress[] pending)
    {
        if(peak is not decimal p||equity is not decimal e||p<=0||e<=0||e>p||
            held.Any(x=>x.CurrentLiquidation is null||x.AdverseLiquidation is null)||
            pending.Any(x=>x.AdditionalLoss is null or <0m))return null;
        var ids=held.Select(x=>x.Id).Concat(pending.Select(x=>x.Id)).ToArray();
        if(ids.Any(string.IsNullOrWhiteSpace)||ids.Distinct(StringComparer.Ordinal).Count()!=ids.Length)
            throw new ArgumentException("STRESS_DUPLICATE_EXPOSURE");
        decimal h=held.Sum(x=>Math.Max(0m,x.CurrentLiquidation!.Value-x.AdverseLiquidation!.Value));
        decimal n=pending.Sum(x=>x.AdditionalLoss!.Value);
        decimal d=p-e,total=d+h+n;
        return new(d,h,n,total,.30m*p-total,total<.30m*p);
    }
    internal static void SelfTest()
    {
        NativeResidualStress? S(decimal p,decimal e,decimal? current,decimal? adverse,decimal pending=0)
            =>Evaluate(p,e,new[]{new NativeHeldStress("H",current,adverse)},new[]{new NativePendingStress("P",pending)});
        if(S(300,290,-10,-25)?.TotalLoss!=25||S(310,310,13,1)?.TotalLoss!=12||
            S(300,290,-10,-50)?.TotalLoss!=50||S(300,290,-10,-25,60)?.TotalLoss!=85||
            S(300,290,-10,null) is not null||S(300,290,-10,-25,65)?.StrictlyWithinLimit!=false)
            throw new ArgumentException("STRESS_REBASE_FIXTURES");
    }
}
