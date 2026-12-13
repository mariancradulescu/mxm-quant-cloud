namespace Mxm.Core;

public sealed record NativeCycleGrossQuery(string Symbol,int Side,int Horizon,long OriginAt,long DecisionAt,
    decimal InitialRiskEur,string BookDomain);
public sealed record NativeCycleGrossCalibration(string Id,long OriginAt,long AvailableAt,
    decimal LocalNormalizedGross,decimal PooledNormalizedGross,decimal ActualNormalizedGross,decimal InitialRiskEur=1m);
public sealed record NativeCycleGrossForecast(decimal MeanGrossEur,decimal PositiveGrossProbability,
    decimal? LocalMeanGrossEur,decimal? LocalPositiveGrossProbability,decimal PooledMeanGrossEur,
    decimal LocalMixtureWeight,int PoolOrigins,int PoolOriginDays,int LocalOrigins,int LocalOriginDays,
    int TransferredInstruments,long LatestAvailableAt,int CalibrationOrigins,NativeDependenceSensitivityResult? Dependence)
{
    public string Target=>"COMPLETE_POLICY_CYCLE_GROSS_NOT_ENDPOINT_OR_NET";
    public bool TransferAssumptionCertified=>false;
    public bool EconomicQualificationCertified=>false;
}
public static class NativePrequentialCycleTransfer
{
    const long Day=86400000L;
    // The economic day and causal release clock have different meanings.
    // Origin clusters determine sampling mass; AvailableAt gates knowledge.
    static (NativeCompleteCycleOutcome Row,decimal Weight)[] Balance(NativeCompleteCycleOutcome[] rows)
        =>rows.GroupBy(x=>x.OriginAt/Day).SelectMany(d=>d.GroupBy(x=>x.OriginAt).SelectMany(o=>
            o.Select(x=>(x,1m/rows.Select(r=>r.OriginAt/Day).Distinct().Count()/d.Select(r=>r.OriginAt).Distinct().Count()/o.Count())))).ToArray();
    public static NativeCycleGrossForecast? Forecast(IEnumerable<NativeCompleteCycleOutcome> source,
        NativeCycleGrossQuery query,IEnumerable<NativeCycleGrossCalibration> calibration,
        int minimumOrigins,int minimumDays,bool monetaryCalibration=false)
    {
        if(query.Side is not (1 or -1)||query.Horizon<=0||query.OriginAt<=0||query.DecisionAt<query.OriginAt||
            query.InitialRiskEur<=0m||minimumOrigins<2||minimumDays<2)throw new ArgumentException("CYCLE_TRANSFER_QUERY");
        var mature=source.Where(x=>x.BookDomain==query.BookDomain&&x.Side==query.Side&&x.Horizon==query.Horizon&&
            x.OriginAt<query.OriginAt&&x.AvailableAt<query.DecisionAt&&x.MonetaryComplete).ToArray();
        if(mature.Any(x=>x.Units<=0||x.InitialRiskEur<=0||x.OriginAt>x.OpenedAt||x.OpenedAt>=x.ClosedAt||
            x.AvailableAt<x.ClosedAt||x.EvidenceSha256.Length!=64||!x.EvidenceSha256.All(Uri.IsHexDigit))||
            mature.GroupBy(x=>x.Id,StringComparer.Ordinal).Any(g=>g.Distinct().Count()!=1))
            throw new ArgumentException("CYCLE_TRANSFER_SOURCE_IDENTITY");
        // Preserve distinct instruments at an origin without calling them
        // independent origins. Duplicate policy visits never add support.
        var pool=mature.Distinct().GroupBy(x=>(x.Symbol,x.OriginAt)).Select(g=>g.OrderByDescending(x=>x.CurrentPolicy)
            .ThenBy(x=>x.PolicySource,StringComparer.Ordinal).ThenBy(x=>x.Id,StringComparer.Ordinal).First()).ToArray();
        int Origins(NativeCompleteCycleOutcome[] a)=>a.Select(x=>x.OriginAt).Distinct().Count();
        int Days(NativeCompleteCycleOutcome[] a)=>a.Select(x=>x.OriginAt/Day).Distinct().Count();
        if(Origins(pool)<minimumOrigins||Days(pool)<minimumDays)return null;
        var local=pool.Where(x=>x.Symbol==query.Symbol).ToArray();
        bool localSupported=Origins(local)>=minimumOrigins&&Days(local)>=minimumDays;
        var p=Balance(pool);var l=localSupported?Balance(local):Array.Empty<(NativeCompleteCycleOutcome Row,decimal Weight)>();
        decimal Mean((NativeCompleteCycleOutcome Row,decimal Weight)[] a)=>a.Sum(x=>x.Weight*x.Row.GrossEur/x.Row.InitialRiskEur)/a.Sum(x=>x.Weight);
        decimal Probability((NativeCompleteCycleOutcome Row,decimal Weight)[] a)=>a.Sum(x=>x.Weight*(x.Row.GrossEur>0m?1m:0m))/a.Sum(x=>x.Weight);
        decimal pooled=Mean(p);decimal? own=localSupported?Mean(l):null;decimal alpha=0m;
        var paired=calibration.Where(x=>x.OriginAt<query.OriginAt&&x.AvailableAt<query.DecisionAt&&x.AvailableAt>x.OriginAt&&x.InitialRiskEur>0m).ToArray();
        if(paired.GroupBy(x=>x.Id,StringComparer.Ordinal).Any(g=>g.Distinct().Count()!=1))
            throw new ArgumentException("CYCLE_TRANSFER_CALIBRATION_CONFLICT");
        paired=paired.Distinct().ToArray();
        int pairedOrigins=paired.Select(x=>x.OriginAt).Distinct().Count();
        if(localSupported&&pairedOrigins>=minimumOrigins&&paired.Select(x=>x.OriginAt/Day).Distinct().Count()>=minimumDays)
        {
            var days=paired.GroupBy(x=>x.OriginAt/Day).ToArray();decimal numerator=0,denominator=0;
            foreach(var d in days)foreach(var o in d.GroupBy(x=>x.OriginAt))foreach(var r in o)
            {
                decimal w=1m/days.Length/d.Select(x=>x.OriginAt).Distinct().Count()/o.Count();
                // EUR squared errors equal normalized squared errors times initial risk squared.
                if(monetaryCalibration)w*=r.InitialRiskEur*r.InitialRiskEur;
                decimal difference=r.LocalNormalizedGross-r.PooledNormalizedGross;
                numerator+=w*difference*(r.ActualNormalizedGross-r.PooledNormalizedGross);
                denominator+=w*difference*difference;
            }
            if(denominator>0m)alpha=Math.Clamp(numerator/denominator,0m,1m);
        }
        decimal mean=(1m-alpha)*pooled+alpha*own.GetValueOrDefault();
        decimal positive=(1m-alpha)*Probability(p)+alpha*(localSupported?Probability(l):0m);
        var dependence=NativeDependenceSensitivity.Assess(p.Select(x=>new NativeDependenceObservation(x.Row.OriginAt,
            x.Row.AvailableAt,x.Weight,x.Row.GrossEur/x.Row.InitialRiskEur,x.Row.Symbol)),query.DecisionAt);
        return new(mean*query.InitialRiskEur,positive,own*query.InitialRiskEur,localSupported?Probability(l):null,
            pooled*query.InitialRiskEur,alpha,Origins(pool),Days(pool),Origins(local),Days(local),
            pool.Select(x=>x.Symbol).Distinct().Count(),pool.Max(x=>x.AvailableAt),pairedOrigins,dependence);
    }
}
