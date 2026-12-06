namespace Mxm.Core;

// Candidate estimator for the explicitly qualified realized-policy monetary
// target. It is not a HOLD counterfactual, order authority or exit rule.
// One alternative book is one population. Receipt overlap is not sample size.
public sealed record NativeManagementMonetaryState(string BookDomain,string EpisodeId,string Family,
    long At,long OpenedAt,decimal RiskEur,decimal LiquidateNowCashEur);
public sealed record NativeManagementMonetarySample(NativeManagementMonetaryState State,
    long DecisionSequence,long AvailableAt,decimal RemainingNetEur,string Target,string FundingScope);
public sealed record NativeManagementMonetaryEstimate(string Mode,decimal MeanEur,int DistinctEpisodes,
    int DistinctEntryDays,long LatestAvailableAt);

public sealed class NativeOriginalManagementEstimator
{
    const long Day=86400000L,Hour=3600000L;
    public const string QualifiedFundingScope="EXACT_POST_DECISION_WINDOW_DELTAS";
    public static readonly string[] Modes={"GLOBAL_EPISODE_BALANCED","SIGN_AGE_EPISODE_BALANCED","FAMILY_SIGN_AGE_EPISODE_BALANCED"};
    sealed record Aggregate(decimal NormalizedMean,int Episodes,int Days,long Latest);
    readonly string book;
    readonly long cutoff;
    readonly Dictionary<(string Mode,string Key),Aggregate> groups;
    NativeOriginalManagementEstimator(string book,long cutoff,Dictionary<(string,string),Aggregate> groups)
    {this.book=book;this.cutoff=cutoff;this.groups=groups;}
    static string Key(NativeManagementMonetaryState s,string mode)
    {
        if(mode==Modes[0])return "ALL";
        string state=(s.LiquidateNowCashEur>0m?"POSITIVE":s.LiquidateNowCashEur<0m?"NEGATIVE":"ZERO")+
            (s.At-s.OpenedAt<Hour?"/AGE_LT_H1":"/AGE_GE_H1");
        return mode==Modes[1]?state:s.Family+"|"+state;
    }
    static bool Valid(NativeManagementMonetaryState s)=>!string.IsNullOrWhiteSpace(s.BookDomain)&&
        !string.IsNullOrWhiteSpace(s.EpisodeId)&&!string.IsNullOrWhiteSpace(s.Family)&&
        s.OpenedAt>=0&&s.At>=s.OpenedAt&&s.RiskEur>0m;
    public static NativeOriginalManagementEstimator Fit(string book,long cutoff,IEnumerable<NativeManagementMonetarySample> source)
    {
        var all=source.ToArray();
        if(string.IsNullOrWhiteSpace(book)||cutoff<0||all.Any(x=>!Valid(x.State)||x.State.BookDomain!=book||
            x.AvailableAt<x.State.At||x.DecisionSequence<=0||x.Target!=NativeOriginalManagementLearning.Target||
            x.FundingScope!=QualifiedFundingScope)||all.Select(x=>x.DecisionSequence).Distinct().Count()!=all.Length)
            throw new ArgumentException("MANAGEMENT_ESTIMATOR_SAMPLE_DOMAIN");
        // Even a receipt ending at the prediction clock is not eligible.
        var matured=all.Where(x=>x.AvailableAt<cutoff).ToArray();
        var result=new Dictionary<(string,string),Aggregate>();
        foreach(string mode in Modes)
        foreach(var g in matured.GroupBy(x=>Key(x.State,mode),StringComparer.Ordinal))
        {
            var episodes=g.GroupBy(x=>x.State.EpisodeId,StringComparer.Ordinal).ToArray();
            if(episodes.Any(e=>e.Select(x=>x.State.OpenedAt).Distinct().Count()!=1))
                throw new ArgumentException("MANAGEMENT_ESTIMATOR_EPISODE_CLOCK");
            int days=episodes.Select(e=>e.First().State.OpenedAt/Day).Distinct().Count();
            // The five-day minimum is retained. Equal weight per episode,
            // not per repeated management receipt; no fallback across modes.
            if(episodes.Length<5||days<5)continue;
            decimal mean=episodes.Average(e=>e.Average(x=>x.RemainingNetEur/x.State.RiskEur));
            result.Add((mode,g.Key),new(mean,episodes.Length,days,g.Max(x=>x.AvailableAt)));
        }
        return new(book,cutoff,result);
    }
    public NativeManagementMonetaryEstimate? Estimate(NativeManagementMonetaryState state,string mode)
    {
        if(!Valid(state)||state.BookDomain!=book||state.At<cutoff||!Modes.Contains(mode,StringComparer.Ordinal))
            throw new ArgumentException("MANAGEMENT_ESTIMATOR_QUERY_DOMAIN");
        if(!groups.TryGetValue((mode,Key(state,mode)),out var g))return null;
        return new(mode,g.NormalizedMean*state.RiskEur,g.Episodes,g.Days,g.Latest);
    }
}
