using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

public sealed record NativePairedRegimeState(int Impulse,int Trend,int Efficiency,int Range,int? Volume,int? Peer);
public sealed record NativePairedRegimeLabel(string Identity,string Source,string Action,string GeometryIdentity,
    long Origin,long AvailableAt,NativePairedRegimeState State,decimal Gross,decimal Net);
public sealed record NativePairedRegimeVerdict(bool Switch,string Status,int? ContextLevel,int? LookbackDays,
    int Pairs,int Days,int TransferredPairs,int ConflictingOrigins,long? LatestAvailableAt,
    decimal? GrossAdvantage,decimal? NetAdvantage,decimal? GrossAdjusted,decimal? NetAdjusted,string? EvidenceIdentity)
{
    public bool ConfidenceCoverageCertified=>false;
}
// Matched, maturity-limited conditional action labels. No hindsight
// champion selection, no invented counterfactual, no portfolio independence.
public static class NativePairedRegimeMemory
{
    const long Day=86400000L;
    static readonly int[] Windows={7,14,28,56,0};
    public static NativePairedRegimeState? State(decimal?[] f)
    {
        if(f.Length!=9||f[0] is not decimal impulse||f[1] is not decimal trend||
            f[2] is not decimal efficiency||f[4] is not decimal range)return null;
        return new(Math.Sign(impulse),Math.Sign(trend),Math.Sign(efficiency),Math.Sign(range),
            f[3] is decimal volume?Math.Sign(volume):null,f[5] is decimal peer?Math.Sign(peer):null);
    }
    sealed record Pair(NativePairedRegimeLabel Baseline,NativePairedRegimeLabel Alternative)
    {
        public long Origin=>Baseline.Origin;
        public long AvailableAt=>Math.Max(Baseline.AvailableAt,Alternative.AvailableAt);
        public decimal Gross=>Alternative.Gross-Baseline.Gross;
        public decimal Net=>Alternative.Net-Baseline.Net;
    }
    public static NativePairedRegimeVerdict Compare(IEnumerable<NativePairedRegimeLabel> history,string baseline,string alternative,
        NativePairedRegimeState? target,long at,string currentSource)
    {
        NativePairedRegimeVerdict Missing(string status,int conflicts=0)=>new(false,status,null,null,0,0,0,conflicts,null,null,null,null,null,null);
        if(target is null||baseline==alternative)return Missing("NO_DISTINCT_CONTEXTUAL_ACTION");
        var rows=history.Where(x=>(x.Action==baseline||x.Action==alternative)&&x.Origin>0&&x.AvailableAt>x.Origin&&
            x.AvailableAt<at).ToArray();
        int conflicts=0;
        var pairs=new List<Pair>();
        foreach(var origin in rows.GroupBy(x=>x.Origin).OrderBy(g=>g.Key))
        {
            var a=origin.Where(x=>x.Action==baseline).ToArray();var b=origin.Where(x=>x.Action==alternative).ToArray();
            if(a.Length==0||b.Length==0)continue;
            bool Same(NativePairedRegimeLabel[] xs)=>xs.All(x=>x.GeometryIdentity==xs[0].GeometryIdentity&&x.State==xs[0].State&&
                x.AvailableAt==xs[0].AvailableAt&&x.Gross==xs[0].Gross&&x.Net==xs[0].Net);
            if(!Same(a)||!Same(b)||a[0].State!=b[0].State){conflicts++;continue;}
            NativePairedRegimeLabel Canonical(NativePairedRegimeLabel[] xs)=>xs.OrderByDescending(x=>x.Source==currentSource)
                .ThenBy(x=>x.Identity,StringComparer.Ordinal).First();
            pairs.Add(new(Canonical(a),Canonical(b)));
        }
        bool Match(NativePairedRegimeState x,int level)=>x.Trend==target.Trend&&x.Efficiency==target.Efficiency&&x.Range==target.Range&&
            (level>=2||x.Impulse==target.Impulse&&x.Volume==target.Volume)&&(level>=1||x.Peer==target.Peer);
        for(int level=0;level<3;level++)
        foreach(int daysWindow in Windows)
        {
            var pool=pairs.Where(x=>Match(x.Baseline.State,level)&&(daysWindow==0||x.Origin>=at-daysWindow*Day)).ToArray();
            var counts=pool.GroupBy(x=>x.Origin/Day).ToDictionary(g=>g.Key,g=>g.Count());
            if(pool.Length<24||counts.Count<5)continue;
            NativePairedAdvantageSensitivity Measure(Func<Pair,decimal> value)=>NativeDependenceSensitivity.PairedAdvantage(
                pool.Select(x=>new NativeDependenceObservation(x.Origin,x.AvailableAt,1m/counts[x.Origin/Day],value(x))),at);
            var gross=Measure(x=>x.Gross);var net=Measure(x=>x.Net);
            if(!gross.Uncertainty.HasValue||!net.Uncertainty.HasValue)continue;
            bool selected=gross.Eligible&&net.Eligible;
            return new(selected,selected?"SUPPORTED_PAIRED_GROSS_NET_SWITCH":"SUPPORTED_PAIR_BASELINE_RETAINED",
                level,daysWindow,pool.Length,counts.Count,pool.Count(x=>x.Baseline.Source!=currentSource||x.Alternative.Source!=currentSource),
                conflicts,pool.Max(x=>x.AvailableAt),gross.MeanAdvantage,net.MeanAdvantage,gross.AdjustedAdvantage,net.AdjustedAdvantage,
                NativeActionTargets.Hash(new{baseline,alternative,target,at,level,daysWindow,Support=pool.Select(x=>new{x.Baseline,x.Alternative})}));
        }
        return Missing("INSUFFICIENT_MATCHED_MATURE_DEPENDENCE_SUPPORT",conflicts);
    }
}
