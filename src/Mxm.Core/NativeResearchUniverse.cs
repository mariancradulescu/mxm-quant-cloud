using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core;

// Read-only product input surface: proactively observe configured symbols before
// there is a position in them. Never creates an opportunity or order permission.
public sealed record NativeResearchUniversePlan(
    string[] Symbols,string[] ResearchSymbols,string[] Unavailable,string Status);

public static class NativeResearchUniverse
{
    public const int MaxResearchSymbols = 32;
    public const int MaxConfiguredResearchSymbols = 256;

    // Official inventory is a separate input from the legacy manually configured
    // list. Bound expensive observation work per cycle, not inventory membership.
    // Priorities are observational only, never permission to fund an order.
    public static NativeResearchUniversePlan ResolveInventory(IEnumerable<string> inventory,
        string chartSymbol,IEnumerable<string>? exposureSymbols,Func<string,bool> isAvailable,
        long sweep,int observationBudget)
    {
        if(inventory is null||isAvailable is null)throw new ArgumentNullException();
        var forced=(exposureSymbols??Array.Empty<string>()).Append(chartSymbol)
            .Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
        if(sweep<0||observationBudget<1||observationBudget>MaxResearchSymbols)
            return new(forced,Array.Empty<string>(),Array.Empty<string>(),"NATIVE_INVENTORY_RESOURCE_BUDGET_INVALID");
        // Preserve the supplied official names verbatim. Stable order permits
        // full coverage for a stable roster; changes in roster are not claimed
        // to preserve observation continuity. No 256-symbol inventory ceiling.
        var names=inventory.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal)
            .Where(x=>!forced.Contains(x,StringComparer.Ordinal)).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        if(names.Length==0)return new(forced,Array.Empty<string>(),Array.Empty<string>(),"NATIVE_INVENTORY_EMPTY");
        var length=Math.Min(observationBudget,names.Length);
        // Modulo first to avoid overflow in a long-lived observation session.
        long offset=(sweep%names.Length*length)%names.Length;
        var available=new List<string>();var unavailable=new List<string>();
        for(int i=0;i<length;i++)
        {
            var name=names[(int)((offset+i)%names.Length)];
            if(isAvailable(name))available.Add(name);else unavailable.Add(name);
        }
        return new(forced.Concat(available).ToArray(),available.ToArray(),unavailable.ToArray(),
            unavailable.Count>0?"NATIVE_INVENTORY_PARTIAL_AVAILABILITY":"NATIVE_INVENTORY_BOUNDED_OBSERVATION_ONLY");
    }

    public static NativeResearchUniversePlan Resolve(string? requested,string chartSymbol,
        IEnumerable<string>? exposureSymbols,Func<string,bool> isAvailable,int sweep=0)
    {
        if(isAvailable is null)throw new ArgumentNullException(nameof(isAvailable));
        var forced=(exposureSymbols??Array.Empty<string>())
            .Where(x=>!string.IsNullOrWhiteSpace(x))
            .Concat(string.IsNullOrWhiteSpace(chartSymbol)
                ? Array.Empty<string>() : new[]{chartSymbol})
            .Distinct(StringComparer.Ordinal).ToArray();
        NativeResearchUniversePlan Reject(string reason)=>
            new(forced,Array.Empty<string>(),Array.Empty<string>(),reason);

        if(requested is null || requested.Length>16384 || sweep<0)
            return Reject("NATIVE_UNIVERSE_INVALID_CONFIGURATION");
        var names=requested.Split(new[]{',',';'},StringSplitOptions.TrimEntries|
            StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.Ordinal).ToArray();
        if(names.Length>MaxConfiguredResearchSymbols ||
           names.Any(x=>x.Length>64 || x.Any(c=>!(char.IsLetterOrDigit(c)||
                    c is '.' or '-' or '_' or '#'))))
            return Reject("NATIVE_UNIVERSE_INVALID_OR_TOO_LARGE");
        var available=new List<string>();
        var unavailable=new List<string>();
        // Deterministic bounded rotation: more research symbols can be
        // explored over successive completed observation cycles, without
        // suppressing ANY model or broker position outside the current slice.
        var window=names.Length<=MaxResearchSymbols?names:
            Enumerable.Range(0,MaxResearchSymbols).Select(i=>
                names[(int)(((long)sweep*MaxResearchSymbols+i)%names.Length)]).ToArray();
        foreach(var name in window)
        {
            if(isAvailable(name))available.Add(name);
            else unavailable.Add(name);
        }
        return new(forced.Concat(available).Distinct(StringComparer.Ordinal).ToArray(),
            available.ToArray(),unavailable.ToArray(),
            unavailable.Count>0?"NATIVE_UNIVERSE_PARTIAL_BROKER_AVAILABILITY":
                names.Length>MaxResearchSymbols?
                    "NATIVE_UNIVERSE_ROTATING_OBSERVATION_ONLY":
                    "NATIVE_UNIVERSE_CONFIGURED_OBSERVATION_ONLY");
    }
}

// Current cTrader account/broker snapshot only: margin can depend on existing
// exposure and does NOT certify portfolio feasibility, past costs, or fills.
public sealed record NativeResearchMarketTerms(string Symbol,bool TradingEnabled,
    double Bid,double Ask,double MinimumVolumeUnits,double BuyMinimumMarginEur,
    double SellMinimumMarginEur);
public sealed record NativeResearchMarketScreen(string Symbol,decimal? SpreadBps,
    bool QuoteUsable,bool EitherDirectionWithinInitial300,
    bool BothDirectionsWithinStressed210,string Status);

public static class NativeResearchMarketCapacity
{
    public static NativeResearchMarketScreen Screen(NativeResearchMarketTerms t)
    {
        NativeResearchMarketScreen Unknown(string reason)=>
            new(t.Symbol,null,false,false,false,reason);
        if(string.IsNullOrWhiteSpace(t.Symbol)||!t.TradingEnabled)
            return Unknown("BROKER_SYMBOL_UNAVAILABLE");
        var values=new[]{t.Bid,t.Ask,t.MinimumVolumeUnits,
            t.BuyMinimumMarginEur,t.SellMinimumMarginEur};
        if(values.Any(x=>!double.IsFinite(x)||x<0||x>1e12)||
           t.Bid<=0||t.Ask<t.Bid||t.MinimumVolumeUnits<=0||
           t.BuyMinimumMarginEur<=0||t.SellMinimumMarginEur<=0)
            return Unknown("BROKER_MARK_OR_MINIMUM_MARGIN_UNKNOWN");
        decimal bid=(decimal)t.Bid,ask=(decimal)t.Ask;
        decimal buy=(decimal)t.BuyMinimumMarginEur;
        decimal sell=(decimal)t.SellMinimumMarginEur;
        decimal initial=OwnerRiskAuthority.InitialCapitalEur;
        decimal stressed=initial*(1-OwnerRiskAuthority.MaximumSystemDrawdown);
        return new(t.Symbol,10000m*(ask-bid)/((ask+bid)/2m),true,
            Math.Min(buy,sell)<=initial,Math.Max(buy,sell)<=stressed,
            "BROKER_PRESENT_SNAPSHOT_ONLY_NOT_FINANCED_NET");
    }
}

public sealed record NativeResearchSurveyEvidence(string Symbol,long AttemptAt,
    long? SupportedAt=null,long? SessionKnownAt=null,bool? SessionOpen=null,long? SessionBoundaryAt=null,
    long? MarginKnownAt=null,decimal? MinimumMarginEur=null,long? PayoffKnownAt=null,decimal? NetLowerPerMargin=null);
public sealed record NativeResearchSurveyPayoff(string Symbol,long At,decimal NetLowerPerMargin);
public sealed record NativeResearchSurveyPlan(string[] Forced,string[] Selected,int Inventory,
    int DeferredClosed,int PreviouslyAttempted,int PreviouslySupported,long MaximumAttemptAgeMs,int CoverageCycles);

// Observation scheduling only. Nothing here creates a financeability or order
// permission. Previously observed margin is not a current portfolio margin.
public static class NativeResearchSurvey
{
    public static NativeResearchSurveyPlan Plan(IEnumerable<string> inventory,IEnumerable<string> forced,
        IEnumerable<NativeResearchSurveyEvidence> history,long at,long step,int budget,decimal? priorFreeMargin)
    {
        if(at<=0||step<=0||budget<1||budget>NativeResearchUniverse.MaxResearchSymbols)
            throw new ArgumentException("SURVEY_RESOURCE_OR_CLOCK");
        var mandatory=forced.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
        var roster=inventory.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
        var seen=history.Where(x=>x.AttemptAt>0&&x.AttemptAt<at)
            .GroupBy(x=>x.Symbol,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.OrderByDescending(x=>x.AttemptAt).First(),StringComparer.Ordinal);
        var names=roster.Except(mandatory,StringComparer.Ordinal).ToArray();
        bool Known(long? t)=>t is >0&&t<at;
        bool? Open(NativeResearchSurveyEvidence? e)=>e is not null&&Known(e.SessionKnownAt)&&
            e.SessionBoundaryAt>at?e.SessionOpen:null;
        bool Affordable(NativeResearchSurveyEvidence? e)=>priorFreeMargin is >0m&&e is not null&&
            Known(e.MarginKnownAt)&&e.MinimumMarginEur is >0m&&e.MinimumMarginEur<priorFreeMargin;
        decimal? Payoff(NativeResearchSurveyEvidence? e)=>e is not null&&Known(e.PayoffKnownAt)?e.NetLowerPerMargin:null;
        var eligible=names.Select(n=>(Name:n,E:seen.GetValueOrDefault(n)))
            .Where(x=>Open(x.E)!=false).ToArray();
        int cycles=(int)Math.Max(1L,(eligible.LongLength+budget-1)/budget);
        long ageLimit=step>long.MaxValue/cycles?long.MaxValue:step*cycles;
        bool Due(NativeResearchSurveyEvidence? e)=>e is null||at-e.AttemptAt>=ageLimit;
        // Coverage deadlines take precedence. When capacity is available,
        // favour a witnessed open market and supported economic value per
        // occupied margin. Unknown and unaffordable markets remain researchable.
        var selected=eligible.OrderByDescending(x=>Due(x.E))
            .ThenBy(x=>Due(x.E)?x.E?.AttemptAt??0:0)
            .ThenByDescending(x=>Open(x.E)==true)
            .ThenByDescending(x=>Affordable(x.E)&&Payoff(x.E)>0m)
            .ThenByDescending(x=>Affordable(x.E)?Payoff(x.E):null)
            .ThenBy(x=>x.E?.AttemptAt??0)
            .ThenBy(x=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(x.Name))),StringComparer.Ordinal)
            .Take(budget).Select(x=>x.Name).ToArray();
        return new(mandatory,selected,roster.Length,names.Length-eligible.Length,names.Count(seen.ContainsKey),
            names.Count(n=>seen.TryGetValue(n,out var e)&&Known(e.SupportedAt)),
            names.Where(seen.ContainsKey).Select(n=>at-seen[n].AttemptAt).DefaultIfEmpty(0L).Max(),cycles);
    }
}
