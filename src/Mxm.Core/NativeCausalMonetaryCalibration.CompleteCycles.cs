namespace Mxm.Core;

public sealed record NativeCompleteCycleOutcome(string Id,string Symbol,int Side,int Horizon,long OriginAt,long OpenedAt,
    long ClosedAt,long AvailableAt,decimal Units,decimal InitialRiskEur,decimal GrossEur,decimal SpreadEur,
    decimal SlippageEur,decimal CommissionsEur,decimal ConversionEur,decimal SignedFinancingEur,decimal NetEur,
    string BookDomain,string PolicySource,string EvidenceSha256,bool MonetaryComplete,bool CurrentPolicy);
public sealed record NativeCompleteCycleSample(NativeCompleteCycleOutcome Outcome,decimal Weight,long Day);
public sealed record NativeCompleteCycleContextProjection(NativeCompleteCycleSample[] Samples,int MatchedRows,int CompatibleColumns,decimal EffectiveDays);
public sealed record NativeCompleteCycleProjection(decimal[] Nets,decimal[] Weights,long[] Days,long[] Origins,
    decimal MeanEur,decimal LowerMeanEur,decimal PositiveProbability,decimal DownsideEur,double LowerExpectedLog,
    int MatureOrigins,int MatureDays,string RewardAuthority="REALIZED_COMPLETE_CYCLE_RISK_SCALED_GROSS_CURRENT_COST_MODEL",
    bool HistoricalBrokerAuthorityCertified=false,bool EconomicQualificationCertified=false);

public sealed record NativeCompleteCyclePeerDonor(string Symbol,int Rows,decimal EffectiveWeight,
    int RemainingClocks,int RemainingDays,decimal? RemainingPeerGrossPerRisk)
{
    public bool RemainingSupport=>RemainingClocks>=24&&RemainingDays>=5;
}
public sealed record NativeCompleteCyclePeerInformation(decimal? LocalGrossPerRisk,decimal PeerGrossPerRisk,
    decimal? CombinedGrossPerRisk,int LocalOrigins,int LocalDays,int PeerRows,int PeerClocks,int PeerDays,
    int PeerSymbols,decimal MaximumPeerRowShare,int MinimumClocksAfterRemovingPeer,int MinimumDaysAfterRemovingPeer,
    long LatestAvailableAt,NativeCompleteCyclePeerDonor[] Donors)
{
    public bool LocalSupport=>LocalOrigins>=24&&LocalDays>=5;
    public bool PeerOnly=>LocalOrigins==0;
    public decimal InformationGrossPerRisk=>CombinedGrossPerRisk??PeerGrossPerRisk;
    public decimal MaximumEffectiveDonorWeight=>Donors.Max(x=>x.EffectiveWeight);
    public bool EveryDonorRemovalRetainsSupport=>Donors.All(x=>x.RemainingSupport);
    public bool HistoricalTaxonomyCertified=>false;
    public bool ExecutableAuthority=>false;
}

public sealed partial class NativeCausalMonetaryCalibration
{
    // Information only: observed captured taxonomy is not historical contract authority.
    // Balance peer economic days, then distinct origin clocks, then donors at each clock.
    // The local strict monetary support gate and executable distribution remain unchanged.
    public static NativeCompleteCyclePeerInformation? EstimateCompleteCyclePeerInformation(
        IEnumerable<NativeCompleteCycleOutcome> source,string symbol,int side,int horizon,long origin,string domain)
    {
        if(NativeOfficialAssetClasses.ResolveCaptured(symbol) is not string assetClass)return null;
        var rows=source.ToArray();
        var local=SelectCompleteCycles(rows,symbol,side,horizon,origin,origin,domain,1,1);
        var donors=rows.Where(x=>x.Symbol!=symbol&&NativeOfficialAssetClasses.ResolveCaptured(x.Symbol)==assetClass)
            .Select(x=>x.Symbol).Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal)
            .Select(s=>SelectCompleteCycles(rows,s,side,horizon,origin,origin,domain,1,1))
            .Where(s=>s.Length>0).ToArray();
        var peers=donors.SelectMany(x=>x).Select(x=>x.Outcome).ToArray();
        int Clocks(IEnumerable<NativeCompleteCycleOutcome> x)=>x.Select(v=>v.OriginAt).Distinct().Count();
        int Days(IEnumerable<NativeCompleteCycleOutcome> x)=>x.Select(v=>v.OriginAt/86_400_000L).Distinct().Count();
        decimal Gross(NativeCompleteCycleOutcome x)=>x.GrossEur/x.InitialRiskEur;
        decimal Balance(IEnumerable<NativeCompleteCycleOutcome> x)=>x.GroupBy(v=>v.OriginAt/86_400_000L)
            .Average(d=>d.GroupBy(v=>v.OriginAt).Average(c=>c.Average(Gross)));
        int clocks=Clocks(peers),days=Days(peers);
        if(clocks<24||days<5)return null;
        var localRows=local.Select(x=>x.Outcome).ToArray();
        int localDays=Days(localRows);
        decimal? own=localRows.Length==0?null:Balance(localRows);
        decimal peer=Balance(peers);
        var masses=new Dictionary<string,decimal>(StringComparer.Ordinal);
        foreach(var d in peers.GroupBy(v=>v.OriginAt/86_400_000L))
        {
            var byClock=d.GroupBy(v=>v.OriginAt).ToArray();
            foreach(var c in byClock)
                foreach(var row in c)
                    masses[row.Symbol]=masses.GetValueOrDefault(row.Symbol)+1m/days/byClock.Length/c.Count();
        }
        var donorDetails=donors.Select(d=>{
            string s=d[0].Outcome.Symbol;
            var remaining=peers.Where(p=>p.Symbol!=s).ToArray();
            int rc=Clocks(remaining),rd=Days(remaining);
            return new NativeCompleteCyclePeerDonor(s,d.Length,masses[s],rc,rd,
                rc>=24&&rd>=5?Balance(remaining):null);
        }).ToArray();
        return new(own,peer,own.HasValue?(localDays*own.Value+3m*peer)/(localDays+3m):null,localRows.Length,localDays,
            peers.Length,clocks,days,donors.Length,(decimal)donors.Max(d=>d.Length)/peers.Length,
            donorDetails.Min(x=>x.RemainingClocks),donorDetails.Min(x=>x.RemainingDays),
            localRows.Concat(peers).Max(x=>x.AvailableAt),donorDetails);
    }

    // One origin contributes once, including when both reference and current
    // policy traversed it. Preference for current policy never depends on payoff.
    public static NativeCompleteCycleSample[] SelectCompleteCycles(IEnumerable<NativeCompleteCycleOutcome> source,
        string symbol,int side,int horizon,long origin,long decisionAt,string domain,int minimumOrigins,int minimumDays,bool useReleaseDayForLegacyComparison=false)
    {
        if(side is not (1 or -1)||horizon<=0||origin<=0||decisionAt<origin||minimumOrigins<1||minimumDays<1)
            throw new ArgumentException("COMPLETE_CYCLE_QUERY");
        var mature=source.Where(x=>x.BookDomain==domain&&x.Symbol==symbol&&x.Side==side&&x.Horizon==horizon&&
            x.OriginAt<origin&&x.AvailableAt<decisionAt&&x.MonetaryComplete).ToArray();
        if(mature.Any(x=>x.Units<=0||x.InitialRiskEur<=0||x.OriginAt>x.OpenedAt||x.OpenedAt>=x.ClosedAt||
            x.ClosedAt>x.AvailableAt||x.EvidenceSha256.Length!=64||!x.EvidenceSha256.All(Uri.IsHexDigit)||
            Math.Abs(x.GrossEur-x.SpreadEur-x.SlippageEur-x.CommissionsEur-x.ConversionEur+
                x.SignedFinancingEur-x.NetEur)>.00000000000000000001m))
            throw new ArgumentException("COMPLETE_CYCLE_MONETARY_IDENTITY");
        if(mature.GroupBy(x=>x.Id,StringComparer.Ordinal).Any(g=>g.Distinct().Count()!=1))
            throw new ArgumentException("COMPLETE_CYCLE_CONFLICTING_IDENTITY");
        var rows=mature.Distinct().GroupBy(x=>x.OriginAt).Select(g=>g.OrderByDescending(x=>x.CurrentPolicy)
            .ThenBy(x=>x.PolicySource,StringComparer.Ordinal).ThenBy(x=>x.Id,StringComparer.Ordinal).First())
            .OrderBy(x=>x.AvailableAt).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        // Delayed settlement is an information gate, not a new economic day.
        // Retain every mature outcome, including losses, but balance actual origins.
        var days=rows.GroupBy(x=>(useReleaseDayForLegacyComparison?x.AvailableAt:x.OriginAt)/86_400_000L).ToArray();
        if(rows.Length<minimumOrigins||days.Length<minimumDays)return Array.Empty<NativeCompleteCycleSample>();
        return days.SelectMany(g=>g.Select(x=>new NativeCompleteCycleSample(x,1m/days.Length/g.Count(),g.Key))).ToArray();
    }

    // Context changes only probability mass on already selected mature outcomes.
    // No outcome sign, payoff or future observation participates in weighting.
    public static NativeCompleteCycleContextProjection ContextualizeCompleteCycles(NativeCompleteCycleSample[] sample,
        decimal?[] current,Func<NativeCompleteCycleOutcome,decimal?[]> historical)
    {
        if(sample.Length==0)return new(sample,0,0,0);
        if(sample.Any(x=>x.Weight<=0)||current.Length==0)throw new ArgumentException("CYCLE_CONTEXT_INPUT");
        var values=sample.Select(x=>historical(x.Outcome)).ToArray();
        if(values.Any(x=>x.Length!=current.Length))throw new ArgumentException("CYCLE_CONTEXT_FEATURE_WIDTH");
        decimal[] scale=new decimal[current.Length];
        for(int j=0;j<current.Length;j++)
        {
            if(!current[j].HasValue)continue;
            var col=values.Select(x=>x[j]).OfType<decimal>().ToArray();
            if(col.Length<2)continue;
            decimal mean=col.Average();
            scale[j]=col.Average(v=>Math.Abs(v-mean));
        }
        decimal?[] affinity=values.Select(row=>
        {
            int n=0;decimal distance=0m;
            for(int j=0;j<scale.Length;j++)
                if(scale[j]>0m&&current[j] is decimal a&&row[j] is decimal b)
                {distance+=Math.Abs(a-b)/scale[j];n++;}
            return n>0?(decimal?)(1m/(1m+distance/n)):null;
        }).ToArray();
        var supported=Enumerable.Range(0,sample.Length).Where(i=>affinity[i].HasValue).ToArray();
        // Missing optional features never erase a positive or negative outcome.
        // Assign the supported average affinity, not perfect similarity.
        decimal neutral=supported.Length==0?1m:supported.Sum(i=>sample[i].Weight*affinity[i]!.Value)/supported.Sum(i=>sample[i].Weight);
        var mass=sample.Select((x,i)=>x.Weight*(affinity[i]??neutral)).ToArray();
        decimal total=mass.Sum();
        var result=sample.Select((x,i)=>x with{Weight=mass[i]/total}).ToArray();
        decimal concentration=result.GroupBy(x=>x.Day).Sum(g=>{decimal w=g.Sum(x=>x.Weight);return w*w;});
        return new(result,supported.Length,scale.Count(x=>x>0m),1m/concentration);
    }
    public static decimal[]? RepriceCompleteCycleNet(NativeCompleteCycleSample[] sample,
        decimal currentRiskEur,decimal currentRoundTripCostNet,Func<NativeCompleteCycleOutcome,decimal?> projectedSignedFunding)
    {
        if(sample.Length==0)return null;
        if(currentRiskEur<=0||currentRoundTripCostNet>0)throw new ArgumentException("COMPLETE_CYCLE_REPRICE_OPERANDS");
        var nets=new decimal[sample.Length];
        for(int i=0;i<sample.Length;i++)
        {
            var r=sample[i].Outcome;decimal? finance=projectedSignedFunding(r);
            if(finance is null)return null; // never discard an unavailable path
            nets[i]=r.GrossEur/r.InitialRiskEur*currentRiskEur+currentRoundTripCostNet+finance.Value;
        }
        return nets;
    }
    // Historical NET is NOT scaled by volume. Reprice the actual risk-normalized
    // gross distribution with current nonlinear fees, spread and projected funding.
    public static NativeCompleteCycleProjection? ProjectCompleteCycles(NativeCompleteCycleSample[] sample,
        decimal equity,decimal currentRiskEur,decimal currentRoundTripCostNet,
        Func<NativeCompleteCycleOutcome,decimal?> projectedSignedFunding)
    {
        if(sample.Length==0)return null;
        if(equity<=0||currentRiskEur<=0||currentRoundTripCostNet>0)throw new ArgumentException("COMPLETE_CYCLE_PROJECTION");
        var nets=RepriceCompleteCycleNet(sample,currentRiskEur,currentRoundTripCostNet,projectedSignedFunding);
        if(nets is null)return null;
        var weights=sample.Select(x=>x.Weight).ToArray();var days=sample.Select(x=>x.Day).ToArray();
        var u=NativeRobustEconomicUtility.Evaluate(nets,weights,days,equity,calendarDistances:true);
        return new(nets,weights,days,sample.Select(x=>x.Outcome.OriginAt).ToArray(),u.MeanEur,u.LowerMeanEur,
            u.PositiveProbability,u.DownsideEur,u.LowerExpectedLog,sample.Length,days.Distinct().Count());
    }
}
