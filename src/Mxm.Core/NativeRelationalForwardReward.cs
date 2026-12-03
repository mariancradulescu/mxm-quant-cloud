namespace Mxm.Core;

// Price-information forecast, not an executable or funded reward. Its sufficient
// model can be rebuilt from canonical CLOSED source bars and mature targets.
public sealed record NativeRelationalRewardLabel(string Id,string Domain,long At,long AvailableAt,
    long HorizonMs,int EntryDelayBars,decimal LocalImpulse,decimal LeaderImpulse,decimal Reward);
public sealed record NativeRelationalRewardQuery(string Domain,long At,long HorizonMs,int EntryDelayBars,
    decimal LocalImpulse,decimal LeaderImpulse,bool UseLeader,int MinimumDays=3,int MinimumLabels=12,decimal Ridge=.01m);
public sealed record NativeRelationalRewardForecast(decimal Mean,int Labels,int Days,long LatestAvailableAt,
    decimal[] Coefficients,bool PriceInformationOnly=true,bool ExecutableRewardCertified=false);

public static class NativeRelationalForwardReward
{
    public static NativeRelationalRewardForecast WithFeatures(NativeRelationalRewardForecast model,decimal local,decimal leader)
    {
        var beta=model.Coefficients;
        if(beta.Length is not (2 or 3))throw new ArgumentException("RELATIONAL_FORWARD_COEFFICIENTS");
        return model with {Mean=beta[0]+beta[1]*local+(beta.Length==3?beta[2]*leader:0m)};
    }
    public static NativeRelationalRewardForecast? Predict(IEnumerable<NativeRelationalRewardLabel> history,
        NativeRelationalRewardQuery q)
    {
        if(q.At<=0||q.HorizonMs<=0||q.EntryDelayBars<0||q.MinimumDays<1||q.MinimumLabels<1||q.Ridge<0m||
            string.IsNullOrWhiteSpace(q.Domain))throw new ArgumentException("RELATIONAL_FORWARD_QUERY");
        var rows=history.Where(x=>x.Domain==q.Domain&&x.HorizonMs==q.HorizonMs&&x.EntryDelayBars==q.EntryDelayBars&&
            x.AvailableAt<q.At).OrderBy(x=>x.AvailableAt).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        if(rows.Any(x=>x.At<=0||x.AvailableAt<x.At+q.HorizonMs)||rows.Select(x=>x.Id).Distinct().Count()!=rows.Length)
            throw new ArgumentException("RELATIONAL_FORWARD_IDENTITY_OR_MATURITY");
        var daily=rows.GroupBy(x=>x.At/86_400_000L).ToArray();
        if(rows.Length<q.MinimumLabels||daily.Length<q.MinimumDays)return null;
        int n=q.UseLeader?3:2;var matrix=new decimal[n,n+1];
        foreach(var day in daily)foreach(var row in day)
        {
            decimal[] x=q.UseLeader?new[]{1m,row.LocalImpulse,row.LeaderImpulse}:new[]{1m,row.LocalImpulse};
            decimal weight=1m/day.Count();
            for(int i=0;i<n;i++)
            {
                for(int j=0;j<n;j++)matrix[i,j]+=weight*x[i]*x[j];
                matrix[i,n]+=weight*x[i]*row.Reward;
            }
        }
        for(int i=1;i<n;i++)matrix[i,i]+=q.Ridge;
        for(int column=0;column<n;column++)
        {
            int pivot=Enumerable.Range(column,n-column).OrderByDescending(i=>Math.Abs(matrix[i,column])).First();
            if(Math.Abs(matrix[pivot,column])<.000000000000000001m)return null;
            if(pivot!=column)for(int j=column;j<=n;j++)(matrix[column,j],matrix[pivot,j])=(matrix[pivot,j],matrix[column,j]);
            decimal divisor=matrix[column,column];for(int j=column;j<=n;j++)matrix[column,j]/=divisor;
            for(int i=0;i<n;i++)if(i!=column)
            {decimal multiple=matrix[i,column];for(int j=column;j<=n;j++)matrix[i,j]-=multiple*matrix[column,j];}
        }
        var beta=Enumerable.Range(0,n).Select(i=>matrix[i,n]).ToArray();
        return WithFeatures(new(0m,rows.Length,daily.Length,rows.Max(x=>x.AvailableAt),beta),q.LocalImpulse,q.LeaderImpulse);
    }
}
