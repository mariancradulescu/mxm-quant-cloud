namespace Mxm.Core;

public sealed record NativeOpportunityRewardPrediction(string Id,long At,string Domain,string Cohort,
    int Labels,int DecisionDays,long LatestOutcomeAt,decimal GrossMeanR,decimal CostMeanR,decimal NetMeanR,
    decimal PositiveNetProbability,decimal? PositiveNetAmplitudeR,decimal? NegativeNetAmplitudeR,
    decimal? BreakEvenPositiveProbability,decimal GrossPositiveNetNonpositiveProbability,
    decimal ExceptionalNetProbability,decimal? ExceptionalNetAmplitudeR);

public sealed record NativeGrossRewardDiagnostics(string Id,long At,string Domain,string Cohort,
    int Labels,int DecisionDays,long LatestOutcomeAt,decimal GrossMeanR,
    decimal GrossPositiveProbability,decimal? PositiveGrossAmplitudeR,decimal? NonpositiveGrossAmplitudeR,
    decimal GrossPositiveNetPositiveProbability,decimal GrossPositiveNetNonpositiveProbability,
    decimal GrossNonpositiveNetPositiveProbability);

// Separate probability and economic amplitude heads from the SAME joint gross,
// cost and net outcomes. Opportunity information is never funded cash.
public sealed class NativeOpportunityRewardDistribution
{
    sealed class Cell
    {
        public int Count,Positive,CostDestroyed,Exceptional,GrossPositive,GrossNonpositiveNetPositive;
        public decimal Gross,Net,PositiveNet,NegativeNet,ExceptionalNet,PositiveGross,NonpositiveGross;
        public long Latest;
        public void Add(NativeOpportunitySourceOutcome r)
        {
            decimal g=r.GrossEur/r.RiskEur,n=r.NetEur/r.RiskEur;
            Count++;Gross+=g;Net+=n;Latest=Math.Max(Latest,r.AvailableAt);
            if(n>0m){Positive++;PositiveNet+=n;}else NegativeNet+=n;
            if(g>0m){GrossPositive++;PositiveGross+=g;if(n<=0m)CostDestroyed++;}
            else {NonpositiveGross+=g;if(n>0m)GrossNonpositiveNetPositive++;}
            if(n>1m){Exceptional++;ExceptionalNet+=n;}
        }
    }
    readonly Dictionary<(string Family,int Side),Dictionary<(long Day,string Symbol),Cell>> cells=new();
    readonly HashSet<string> observed=new(StringComparer.Ordinal);
    readonly Dictionary<string,NativeOpportunitySourceQuery> issued=new(StringComparer.Ordinal);
    readonly string domain;
    readonly int minimumLabels,minimumDays;
    long latest=-1;
    public int NewlyIssuedPredictions {get;private set;}
    public int MaturedIssuedPredictions {get;private set;}
    public NativeOpportunityRewardDistribution(string domain,int minimumLabels=8,int minimumDays=3)
    {
        if(string.IsNullOrWhiteSpace(domain)||minimumLabels<1||minimumDays<2)throw new ArgumentException("REWARD_DISTRIBUTION_DOMAIN");
        this.domain=domain;this.minimumLabels=minimumLabels;this.minimumDays=minimumDays;
    }
    public void Observe(NativeOpportunitySourceOutcome r)
    {
        if(r.Domain!=domain||string.IsNullOrWhiteSpace(r.Id)||string.IsNullOrWhiteSpace(r.Symbol)||
            string.IsNullOrWhiteSpace(r.Family)||r.Side is not (-1 or 1)||r.DecisionAt<=0||
            r.DecisionAt>=r.ClosedAt||r.ClosedAt>r.AvailableAt||r.AvailableAt<latest||r.RiskEur<=0m||observed.Contains(r.Id))
            throw new ArgumentException("REWARD_DISTRIBUTION_CAUSAL_DOMAIN");
        if(issued.TryGetValue(r.Id,out var origin))
        {
            if(origin!=new NativeOpportunitySourceQuery(r.Id,r.Symbol,r.Family,r.Side,r.DecisionAt))
                throw new ArgumentException("REWARD_DISTRIBUTION_ORIGIN_IDENTITY");
            issued.Remove(r.Id);MaturedIssuedPredictions++;
        }
        if(!cells.TryGetValue((r.Family,r.Side),out var pool))cells.Add((r.Family,r.Side),pool=new());
        var key=(r.DecisionAt/86_400_000L,r.Symbol);
        if(!pool.TryGetValue(key,out var cell))pool.Add(key,cell=new());
        cell.Add(r);observed.Add(r.Id);latest=r.AvailableAt;
    }
    public NativeOpportunityRewardPrediction? Predict(NativeOpportunitySourceQuery q,bool issue=false)
        =>PredictCore(q,issue,false,out _);

    // Observer-only diagnostic forecast from the identical causal support; no
    // change to admission, funded capital, or the original prediction schema.
    public NativeOpportunityRewardPrediction? PredictWithGross(NativeOpportunitySourceQuery q,
        out NativeGrossRewardDiagnostics? diagnostics,bool issue=false)
        =>PredictCore(q,issue,true,out diagnostics);

    NativeOpportunityRewardPrediction? PredictCore(NativeOpportunitySourceQuery q,bool issue,bool includeGross,
        out NativeGrossRewardDiagnostics? diagnostics)
    {
        diagnostics=null;
        if(q.At<=0||q.At<=latest||string.IsNullOrWhiteSpace(q.Id)||string.IsNullOrWhiteSpace(q.Symbol)||
            string.IsNullOrWhiteSpace(q.Family)||q.Side is not (-1 or 1))throw new ArgumentException("REWARD_DISTRIBUTION_QUERY");
        if(!cells.TryGetValue((q.Family,q.Side),out var pool))return null;
        var local=pool.Where(x=>x.Key.Symbol==q.Symbol).ToArray();
        bool Enough(KeyValuePair<(long Day,string Symbol),Cell>[] rows)=>rows.Sum(x=>x.Value.Count)>=minimumLabels&&
            rows.Select(x=>x.Key.Day).Distinct().Count()>=minimumDays;
        bool symbol=Enough(local);var selected=symbol?local:pool.ToArray();
        if(!Enough(selected))return null;
        var days=selected.GroupBy(x=>x.Key.Day).Select(day=>day.Select(x=>x.Value).ToArray()).ToArray();
        decimal Mean(Func<Cell,decimal> value)=>days.Average(day=>day.Average(c=>value(c)/c.Count));
        decimal probability=Mean(c=>c.Positive),positive=Mean(c=>c.PositiveNet),negative=Mean(c=>c.NegativeNet);
        decimal exceptional=Mean(c=>c.Exceptional),exceptionalNet=Mean(c=>c.ExceptionalNet);
        decimal? win=probability>0m?positive/probability:null,loss=probability<1m?negative/(1m-probability):null;
        decimal? breakeven=win is >0m&&loss is <0m?-loss/(win-loss):null;
        if(issue)
        {
            if(observed.Contains(q.Id)||!issued.TryAdd(q.Id,q))throw new ArgumentException("REWARD_DISTRIBUTION_DUPLICATE_ORIGIN");
            NewlyIssuedPredictions++;
        }
        decimal gross=Mean(c=>c.Gross),net=Mean(c=>c.Net);
        if(includeGross)
        {
            decimal gp=Mean(c=>c.GrossPositive),cd=Mean(c=>c.CostDestroyed);
            diagnostics=new(q.Id,q.At,domain,symbol?"SYMBOL_MECHANISM_SIDE":"MECHANISM_SIDE",
                selected.Sum(x=>x.Value.Count),days.Length,selected.Max(x=>x.Value.Latest),gross,gp,
                gp>0m?Mean(c=>c.PositiveGross)/gp:null,
                gp<1m?Mean(c=>c.NonpositiveGross)/(1m-gp):null,
                Mean(c=>c.GrossPositive-c.CostDestroyed),cd,Mean(c=>c.GrossNonpositiveNetPositive));
        }
        return new(q.Id,q.At,domain,symbol?"SYMBOL_MECHANISM_SIDE":"MECHANISM_SIDE",selected.Sum(x=>x.Value.Count),
            days.Length,selected.Max(x=>x.Value.Latest),gross,gross-net,net,probability,win,loss,breakeven,
            Mean(c=>c.CostDestroyed),exceptional,exceptional>0m?exceptionalNet/exceptional:null);
    }
}
