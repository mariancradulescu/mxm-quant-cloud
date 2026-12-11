using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// A supported modeled intention, not a funded trade. A refusal is zero
// execution cash only; missing outcomes and unknown occupancy are not zeros.
public sealed record NativeOpportunityObservation(NativeEconomicAction Action,
    NativeEconomicActionOutcome? Outcome,long AvailableAt,bool SupportedRefusal,decimal OccupiedMarginEurHours)
{
    public bool Valid()
    {
        if(!NativeActionTargets.Valid(Action)||AvailableAt<=Action.DecisionAt||OccupiedMarginEurHours<=0m)return false;
        if(SupportedRefusal)return Outcome is null;
        var y=Outcome;
        return y is not null&&y.Action==Action&&y.Identity==Action.Identity&&y.AvailableAt==AvailableAt&&
            y.OpenedAt>Action.DecisionAt&&y.CloseRequestedAt>=y.OpenedAt&&y.ClosedAt>y.CloseRequestedAt&&
            y.ClosedAt<=AvailableAt&&y.ProtectionPathComplete&&y.FundingComplete&&y.Net.HasValue&&y.SignedFunding.HasValue&&
            y.Spread>=0m&&y.Slippage>=0m&&y.Conversion>=0m&&y.Commission>=0m&&y.MarginEurHours>=0m&&
            Math.Abs(y.Gross-y.Spread-y.Slippage-y.Conversion-y.Commission+y.SignedFunding.Value-y.Net.Value)<=.000000000001m;
    }
}
public sealed record NativePooledOpportunityEstimate(string TargetKey,long At,int Identities,int Origins,int Days,
    int ExecutedOrigins,int ExecutedDays,long LatestAvailableAt,decimal FillProbability,decimal Gross,
    decimal Spread,decimal Slippage,decimal Conversion,decimal Commission,decimal SignedFunding,decimal ConditionalNet,
    decimal IntentionNet,decimal IntentionDayStandardError,decimal OccupiedMarginEurHours,decimal MeanHeldHours,
    decimal MeanLoss,decimal ObservedWorstLoss,decimal WinProbability,decimal? MeanGainGivenWin,
    decimal? MeanLossGivenLoss)
{
    public decimal LowerIntention=>IntentionNet-IntentionDayStandardError;
    public NativeDependenceSensitivityResult? Dependence {get;init;}
    public bool PortfolioProfitCertified=>false;
    public bool CertifiedLossBound=>false;
}
public static class NativePooledOpportunityEconomics
{
    // Match exact source and recipe. Each origin has one mass regardless of
    // family count; every decision day gets equal mass. Fit the full observed
    // intention population, not only positive forecast signs or funded trades.
    public static NativePooledOpportunityEstimate? Estimate(IEnumerable<NativeOpportunityObservation> prefix,
        NativeEconomicAction current,int minimumOrigins=24,int minimumDays=5,int maximumOrigins=168)
        =>EstimateInternal(prefix,current,minimumOrigins,minimumDays,maximumOrigins,false,false);

    // Pool across geometries only; never across source, symbol, direction,
    // units, diagnostic horizon, execution recipe or cost scenario.
    // Identity and settlement remain exact, irrespective of pooling.
    public static string GeometryPoolKey(NativeEconomicAction a)=>NativeActionTargets.Hash(new
    {
        a.Symbol,a.Side,a.Units,HorizonMs=a.DiagnosticHorizonAt-a.DecisionAt,
        a.ExecutionRecipe,a.CostScenario,a.SourceIdentity
    });
    public static NativePooledOpportunityEstimate? EstimateGeometry(IEnumerable<NativeOpportunityObservation> prefix,
        NativeEconomicAction current,bool useKernel,int minimumOrigins=24,int minimumDays=5,int maximumOrigins=168)
        =>EstimateInternal(prefix,current,minimumOrigins,minimumDays,maximumOrigins,true,useKernel);

    // New expanding-history conditional mixture. The regime is constructed
    // from closed bars by the caller, not from outcome values. Both arms use
    // exactly the same mature origins and retain the same worst observed loss.
    public static NativePooledOpportunityEstimate? EstimateContext(IEnumerable<NativeOpportunityObservation> prefix,
        NativeEconomicAction current,Func<NativeEconomicAction,int?> regime,bool conditioned,
        int minimumOrigins=24,int minimumDays=5)
        =>EstimateInternal(prefix,current,minimumOrigins,minimumDays,int.MaxValue,true,false,conditioned?regime:null);

    // Predeclared bounded, continuous geometry kernel. The flat control uses
    // precisely the same identities, cutoff, origin cap and day support.
    static double Unit(double x)=>x/(1d+x);
    static (double Risk,double Target,double Scale) Geometry(NativeEconomicAction a)=>
        (Unit((double)(a.Side*(a.Anchor-a.Stop))/(double)a.Scale),
         Unit((double)(a.Side*(a.Target-a.Anchor))/(double)a.Scale),
         Unit(10000d*(double)a.Scale/(double)a.Anchor));
    static decimal Kernel(NativeEconomicAction a,NativeEconomicAction b)
    {
        var x=Geometry(a);var y=Geometry(b);
        double r=x.Risk-y.Risk,t=x.Target-y.Target,s=x.Scale-y.Scale;
        return (decimal)(1d/(1d+16d*(r*r+t*t+s*s)));
    }
    static NativePooledOpportunityEstimate? EstimateInternal(IEnumerable<NativeOpportunityObservation> prefix,
        NativeEconomicAction current,int minimumOrigins,int minimumDays,int maximumOrigins,bool poolGeometry,bool useKernel,
        Func<NativeEconomicAction,int?>? context=null)
    {
        if(minimumOrigins<2||minimumDays<2||maximumOrigins<minimumOrigins)throw new ArgumentException("POOLED_OPPORTUNITY_MINIMA");
        if(!NativeActionTargets.Valid(current))return null;
        const long day=86400000L;
        long cutoff=poolGeometry?current.DecisionAt/day*day:current.DecisionAt;
        string key=poolGeometry?GeometryPoolKey(current):current.ComparableTargetKey;
        var eligible=prefix.Where(x=>x.Action.SourceIdentity==current.SourceIdentity&&
            (poolGeometry?GeometryPoolKey(x.Action):x.Action.ComparableTargetKey)==key&&
            x.Action.Origin<current.Origin&&x.AvailableAt<cutoff&&x.Valid()).ToArray();
        if(eligible.Select(x=>x.Action.Identity).Distinct(StringComparer.Ordinal).Count()!=eligible.Length)
            throw new ArgumentException("POOLED_OPPORTUNITY_DUPLICATE_IDENTITY");
        var origins=eligible.GroupBy(x=>x.Action.Origin).OrderBy(g=>g.Key).TakeLast(maximumOrigins).ToArray();
        var days=origins.GroupBy(x=>x.Key/86400000L).ToArray();
        var rows=origins.SelectMany(g=>g).ToArray();
        var filled=rows.Where(x=>x.Outcome is not null).ToArray();
        int fillOrigins=filled.Select(x=>x.Action.Origin).Distinct().Count();
        int fillDays=filled.Select(x=>x.Action.Origin/86400000L).Distinct().Count();
        if(origins.Length<minimumOrigins||days.Length<minimumDays||fillOrigins<minimumOrigins||fillDays<minimumDays)return null;
        // Each origin's total base mass is one, regardless of how many
        // physical geometries it contains. The kernel redistributes that
        // mass within each day, whose total mass remains one.
        int? currentRegime=context?.Invoke(current);
        var weighted=days.SelectMany(d=>
        {
            if(context is not null&&currentRegime.HasValue)
            {
                // A daily hierarchical empirical distribution: flat prior
                // plus matched-regime empirical law, with one prior-origin
                // pseudocount. Every origin has equal base mass, and each
                // day still has total mass one. Missing context is not imputed.
                var matched=d.Where(g=>g.All(x=>context(x.Action)==currentRegime)).ToArray();
                var keys=matched.Select(g=>g.Key).ToHashSet();
                decimal lambda=matched.Length/(matched.Length+1m);
                return d.SelectMany(g=>g.Select(x=>(Row:x,W:(1m-lambda)/d.Count()/g.Count()+
                    (keys.Contains(g.Key)?lambda/matched.Length/g.Count():0m))));
            }
            if(!useKernel)return d.SelectMany(g=>g.Select(x=>(Row:x,W:1m/d.Count()/g.Count())));
            var raw=d.SelectMany(g=>g.Select(x=>(Row:x,W:Kernel(x.Action,current)/g.Count()))).ToArray();
            decimal total=raw.Sum(x=>x.W);
            return raw.Select(x=>(x.Row,W:x.W/total));
        }).ToArray();
        decimal mass=weighted.Sum(x=>x.W),fillMass=weighted.Where(x=>x.Row.Outcome is not null).Sum(x=>x.W);
        decimal Conditional(Func<NativeEconomicActionOutcome,decimal> f)=>weighted.Where(x=>x.Row.Outcome is not null)
            .Sum(x=>x.W*f(x.Row.Outcome!))/fillMass;
        decimal net=Conditional(x=>x.Net!.Value),p=fillMass/mass;
        decimal[] dayNet=useKernel||context is not null?weighted.GroupBy(x=>x.Row.Action.Origin/day)
            .Select(g=>g.Sum(x=>x.W*(x.Row.Outcome?.Net??0m))/g.Sum(x=>x.W)).ToArray():
            days.Select(d=>d.Average(g=>g.Average(x=>x.Outcome?.Net??0m))).ToArray();
        decimal mean=dayNet.Average();
        decimal se=(decimal)Math.Sqrt((double)(dayNet.Sum(x=>(x-mean)*(x-mean))/(days.Length*(days.Length-1m))));
        decimal gainMass=weighted.Where(x=>x.Row.Outcome?.Net>0m).Sum(x=>x.W);
        decimal lossMass=weighted.Where(x=>x.Row.Outcome?.Net<0m).Sum(x=>x.W);
        decimal gain=Conditional(x=>Math.Max(0m,x.Net!.Value)),loss=Conditional(x=>Math.Max(0m,-x.Net!.Value));
        return new(current.ComparableTargetKey,current.DecisionAt,rows.Length,origins.Length,days.Length,fillOrigins,fillDays,
            rows.Max(x=>x.AvailableAt),p,Conditional(x=>x.Gross),Conditional(x=>x.Spread),Conditional(x=>x.Slippage),
            Conditional(x=>x.Conversion),Conditional(x=>x.Commission),Conditional(x=>x.SignedFunding!.Value),net,p*net,se,
            weighted.Sum(x=>x.W*x.Row.OccupiedMarginEurHours)/mass,Conditional(x=>x.HeldHours),loss,
            filled.Max(x=>Math.Max(0m,-x.Outcome!.Net!.Value)),gainMass/fillMass,
            gainMass>0m?gain*fillMass/gainMass:null,lossMass>0m?loss*fillMass/lossMass:null)
        {Dependence=NativeDependenceSensitivity.Assess(weighted.Select(x=>new NativeDependenceObservation(
            x.Row.Action.Origin,x.Row.AvailableAt,x.W,x.Row.Outcome?.Net??0m,x.Row.Action.Symbol)),current.DecisionAt)};
    }
}
