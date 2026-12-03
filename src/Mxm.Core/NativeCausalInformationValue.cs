namespace Mxm.Core;

// Paired, original-origin PRICE observations. No fill or funded NET is implied.
public sealed record NativeInformationPrediction(string Id,decimal Mean);
public sealed record NativeMatchedInformationObservation(string Id,string Domain,string Context,long At,long AvailableAt,
    NativeInformationPrediction[] Predictions,decimal PriceReward);
public sealed record NativeInformationValueQuery(string Domain,string? Context,long At,string[] Candidates,
    string Baseline="LOCAL",string Objective="PRICE_REWARD",int LookbackDays=0,int MinimumDays=3,int MinimumLabels=12);
public sealed record NativeInformationCandidateValue(string Id,decimal DailyMeanPriceReward,decimal DailyMeanAbsoluteError);
public sealed record NativeInformationValueChoice(string Selected,int Labels,int Days,long? LatestAvailableAt,
    NativeInformationCandidateValue[] Values,bool PriceInformationOnly=true,bool ExecutableRewardCertified=false);

public static class NativeCausalInformationValue
{
    public static NativeInformationValueChoice Select(IEnumerable<NativeMatchedInformationObservation> history,NativeInformationValueQuery q)
    {
        if(q.At<=0||q.LookbackDays<0||q.MinimumDays<1||q.MinimumLabels<1||q.Candidates.Length==0||
            q.Candidates.Distinct(StringComparer.Ordinal).Count()!=q.Candidates.Length||!q.Candidates.Contains(q.Baseline)||
            q.Objective is not ("PRICE_REWARD" or "ABSOLUTE_ERROR")||string.IsNullOrWhiteSpace(q.Domain))
            throw new ArgumentException("INFORMATION_VALUE_QUERY");
        long from=q.LookbackDays==0?0:Math.Max(0,q.At-q.LookbackDays*86_400_000L);
        var rows=history.Where(r=>r.Domain==q.Domain&&(q.Context is null||r.Context==q.Context)&&
            r.AvailableAt<q.At&&r.At>=from).OrderBy(r=>r.At).ThenBy(r=>r.Id,StringComparer.Ordinal).ToArray();
        if(rows.Any(r=>r.At<=0||r.AvailableAt<=r.At||r.Predictions.Select(p=>p.Id).Distinct().Count()!=r.Predictions.Length||
            !q.Candidates.All(id=>r.Predictions.Any(p=>p.Id==id)))||rows.Select(r=>r.Id).Distinct().Count()!=rows.Length)
            throw new ArgumentException("INFORMATION_MATCHED_ORIGIN_IDENTITY");
        var days=rows.GroupBy(r=>r.At/86_400_000L).ToArray();
        if(rows.Length<q.MinimumLabels||days.Length<q.MinimumDays)
            return new(q.Baseline,rows.Length,days.Length,rows.Length==0?null:rows.Max(r=>r.AvailableAt),Array.Empty<NativeInformationCandidateValue>());
        var values=q.Candidates.Select(id=>new NativeInformationCandidateValue(id,
            days.Average(day=>day.Average(r=>Math.Sign(r.Predictions.Single(p=>p.Id==id).Mean)*r.PriceReward)),
            days.Average(day=>day.Average(r=>Math.Abs(r.Predictions.Single(p=>p.Id==id).Mean-r.PriceReward))))).ToArray();
        // A tie preserves the baseline, so redundant information cannot win
        // simply because its name sorts first or it was added later.
        var ranked=q.Objective=="PRICE_REWARD"?values.OrderByDescending(v=>v.DailyMeanPriceReward):
            values.OrderBy(v=>v.DailyMeanAbsoluteError);
        string selected=ranked.ThenBy(v=>v.Id==q.Baseline?0:1).ThenBy(v=>v.Id,StringComparer.Ordinal).First().Id;
        return new(selected,rows.Length,days.Length,rows.Max(r=>r.AvailableAt),values);
    }
}
