using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;
public sealed record NativeRemainingMethodOutcome(string Source,string Key,string Position,long Origin,long DecisionAt,long AvailableAt,
    string Method,decimal ActualAdvantage,bool HoldSelected);
public sealed record NativeRemainingMethodChoice(string Method,string Reason,int Origins,int Days,long? LatestAvailableAt,
    Dictionary<string,decimal> PastRealizedBenefit)
{
    public bool CommonCapitalOpportunityPriced=>false;
    public bool PortfolioProfitCertified=>false;
}
// Causal research selection among currently supported monetary estimators.
// Regret is measured in money; this is never an execution authorization.
public static class NativeRemainingCausalMethod
{
    public static NativeRemainingMethodChoice Choose(IEnumerable<NativeRemainingMethodOutcome> prefix,string source,string key,
        long origin,long at,IEnumerable<string> supported,int minimumOrigins=24,int minimumDays=5)
    {
        if(minimumOrigins<2||minimumDays<2)throw new ArgumentException("REMAINING_METHOD_SUPPORT_MINIMA");
        var methods=supported.Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        if(methods.Length==0)return new("NONE","NO_SUPPORTED_CURRENT_DISTRIBUTION",0,0,null,new());
        var eligible=prefix.Where(r=>r.Source==source&&r.Key==key&&r.Origin<origin&&
            r.DecisionAt<r.AvailableAt&&r.AvailableAt<at&&methods.Contains(r.Method,StringComparer.Ordinal)).ToArray();
        // Compare methods only on the exact same physical evaluation states.
        var common=eligible.GroupBy(r=>(r.Position,r.DecisionAt)).Where(g=>
            g.Select(r=>r.Method).Distinct(StringComparer.Ordinal).Count()==methods.Length&&g.Count()==methods.Length).ToArray();
        int origins=common.Select(g=>g.First().Origin).Distinct().Count(),days=common.Select(g=>g.First().Origin/86400000L).Distinct().Count();
        if(origins<minimumOrigins||days<minimumDays)
            return new(methods.Contains("UNCONDITIONAL_PRIOR")?"UNCONDITIONAL_PRIOR":methods[0],
                "DECLARED_RESEARCH_FALLBACK_INSUFFICIENT_PAIRED_METHOD_HISTORY",origins,days,
                common.Length==0?null:common.Max(g=>g.First().AvailableAt),new());
        var means=new Dictionary<string,decimal>(StringComparer.Ordinal);
        foreach(var method in methods)
        {
            // Equal day, then equal H1 origin; dense reviews divide origin mass.
            var rows=common.Select(g=>g.Single(r=>r.Method==method)).ToArray();
            means[method]=rows.GroupBy(r=>r.Origin/86400000L).Average(day=>
                day.GroupBy(r=>r.Origin).Average(o=>o.Average(r=>r.HoldSelected?r.ActualAdvantage:0m)));
        }
        string best=means.OrderByDescending(x=>x.Value).ThenBy(x=>x.Key,StringComparer.Ordinal).First().Key;
        return new(best,"MATURE_PAIRED_MONETARY_BENEFIT",origins,days,common.Max(g=>g.Max(r=>r.AvailableAt)),means);
    }
}
