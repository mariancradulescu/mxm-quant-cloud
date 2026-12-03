namespace Mxm.Core;

public sealed record NativeInformationResidualQuery(string Domain,string? Context,long At,decimal OriginalLocal,
    decimal OriginalRelational,bool UseInnovation,int LookbackDays=0,int MinimumDays=3,int MinimumLabels=12,
    decimal PriorDays=3m,decimal Ridge=.01m);
public sealed record NativeInformationResidualForecast(decimal Mean,decimal RawLocal,decimal Intercept,
    decimal InnovationWeight,int Labels,int Days,long LatestAvailableAt,bool PriceInformationOnly=true,
    bool ExecutableRewardCertified=false);

// Learn ORIGINAL prequential residuals, not the already corrected residual.
// Rebuild from mature paired observations; never require a saved model object.
public static class NativeInformationResidualCalibration
{
    public static NativeInformationResidualForecast? Predict(IEnumerable<NativeMatchedInformationObservation> history,NativeInformationResidualQuery q)
    {
        if(q.At<=0||q.LookbackDays<0||q.MinimumDays<1||q.MinimumLabels<1||q.PriorDays<0m||q.Ridge<0m||string.IsNullOrWhiteSpace(q.Domain))
            throw new ArgumentException("INFORMATION_RESIDUAL_QUERY");
        long from=q.LookbackDays==0?0:Math.Max(0,q.At-q.LookbackDays*86_400_000L);
        var rows=history.Where(r=>r.Domain==q.Domain&&(q.Context is null||r.Context==q.Context)&&r.At>=from&&r.AvailableAt<q.At)
            .OrderBy(r=>r.At).ThenBy(r=>r.Id,StringComparer.Ordinal).ToArray();
        if(rows.Any(r=>r.At<=0||r.AvailableAt<=r.At||r.Predictions.Count(p=>p.Id=="LOCAL")!=1||r.Predictions.Count(p=>p.Id=="RELATIONAL")!=1)||
            rows.Select(r=>r.Id).Distinct().Count()!=rows.Length)throw new ArgumentException("INFORMATION_RESIDUAL_ORIGIN_IDENTITY");
        var days=rows.GroupBy(r=>r.At/86_400_000L).ToArray();
        if(rows.Length<q.MinimumLabels||days.Length<q.MinimumDays)return null;
        decimal a=days.Length+q.PriorDays,b=0m,c=q.Ridge,y=0m,z=0m;
        foreach(var day in days)foreach(var row in day)
        {
            decimal local=row.Predictions.Single(p=>p.Id=="LOCAL").Mean;
            decimal innovation=row.Predictions.Single(p=>p.Id=="RELATIONAL").Mean-local;
            decimal residual=row.PriceReward-local,weight=1m/day.Count();
            b+=weight*innovation;c+=weight*innovation*innovation;y+=weight*residual;z+=weight*innovation*residual;
        }
        decimal intercept=y/a,slope=0m;
        if(q.UseInnovation)
        {
            decimal determinant=a*c-b*b;
            if(determinant<=0m)return null;
            intercept=(y*c-z*b)/determinant;slope=(a*z-b*y)/determinant;
        }
        return new(q.OriginalLocal+intercept+slope*(q.OriginalRelational-q.OriginalLocal),q.OriginalLocal,
            intercept,slope,rows.Length,days.Length,rows.Max(r=>r.AvailableAt));
    }
}
