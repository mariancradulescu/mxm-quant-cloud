namespace Mxm.Core;

public sealed record NativeOpportunitySourceOutcome(string Domain,string Id,string Symbol,string Family,int Side,
    long DecisionAt,long ClosedAt,long AvailableAt,decimal GrossEur,decimal NetEur,decimal RiskEur);
public sealed record NativeOpportunitySourceQuery(string Id,string Symbol,string Family,int Side,long At);
public sealed record NativeOpportunitySourceOptions(int MinimumEpisodes=8,int MinimumDays=3,
    decimal PriorDays=3m,decimal SelectionPenalty=1m,decimal PayoffPenalty=1m,
    string Objective="MAGNITUDE_REGRET");
public sealed record NativeOpportunitySourceEstimate(string Source,NativeEurPayoff Payoff,
    int PairedLabels,int PairedDays,decimal? DailyLossDifference,long? LatestFeedbackAt);
public sealed record NativeOpportunitySourcePrediction(NativeOpportunitySourceQuery Query,
    NativeOpportunitySourceEstimate Baseline,NativeOpportunitySourceEstimate Adaptive);

// Monetary forecasts from original, strictly earlier mature outcomes. Selection
// learns errors of the forecasts issued by THIS deterministic model, not refits
// assigned to older original decisions. Each instance has one provenance/cost
// domain. Overlapping opportunities are never credited to a funded cash book.
public sealed class NativePrequentialOpportunitySources
{
    const long Day=86_400_000L;
    public static readonly IReadOnlyList<string> Sources=Array.AsReadOnly(new[]{"FAMILY_ALL","FAMILY_RECENT7","FAMILY_RECENT28","SYMBOL_ALL"});
    sealed class Totals
    {
        public int Count,Positive;
        public decimal Gross,Net,Worst=decimal.MaxValue,Best=decimal.MinValue;
        public long Latest;
        public void Add(NativeOpportunitySourceOutcome row)
        {
            decimal g=row.GrossEur/row.RiskEur,n=row.NetEur/row.RiskEur;
            Count++;Gross+=g;Net+=n;if(n>0m)Positive++;
            Worst=Math.Min(Worst,n);Best=Math.Max(Best,n);Latest=Math.Max(Latest,row.AvailableAt);
        }
    }
    sealed class FeedbackCell
    {
        public readonly int[] Counts=new int[4];
        public readonly decimal[] Sum=new decimal[4];
        public void Add(decimal?[] values)
        {
            for(int i=0;i<4;i++)if(values[i] is decimal loss){Counts[i]++;Sum[i]+=loss;}
        }
    }
    sealed class FeedbackPool
    {
        readonly int[] counts=new int[4];
        readonly long[] latest=new long[4];
        public int Count=>counts[0];
        public int CountFor(int source)=>counts[source];
        public long? LatestFor(int source)=>counts[source]>0?latest[source]:null;
        public readonly Dictionary<long,Dictionary<string,FeedbackCell>> Days=new();
        readonly Dictionary<int,decimal[]> cached=new();
        public void Add(long day,string symbol,long available,decimal?[] values)
        {
            if(!Days.TryGetValue(day,out var symbols))Days.Add(day,symbols=new(StringComparer.Ordinal));
            if(!symbols.TryGetValue(symbol,out var cell))symbols.Add(symbol,cell=new());
            cell.Add(values);
            for(int i=0;i<4;i++)if(values[i].HasValue){counts[i]++;latest[i]=Math.Max(latest[i],available);}
            cached.Clear();
        }
        public decimal[] Daily(int source)
        {
            if(!cached.TryGetValue(source,out var result))
            {
                result=Days.Values.Select(symbols=>symbols.Values.Where(cell=>cell.Counts[source]>0).ToArray())
                    .Where(cells=>cells.Length>0).Select(cells=>cells.Average(cell=>cell.Sum[source]/cell.Counts[source])).ToArray();
                cached.Add(source,result);
            }
            return result;
        }
    }
    sealed record Issued(NativeOpportunitySourceQuery Query,NativeEurPayoff?[] Forecasts);
    readonly NativeOpportunitySourceOptions options;
    readonly Dictionary<(string Family,int Side),Dictionary<(long Day,string Symbol),Totals>> history=new();
    readonly Dictionary<(string Family,int Side),FeedbackPool> feedback=new();
    readonly Dictionary<string,Issued> pending=new(StringComparer.Ordinal);
    readonly HashSet<string> observed=new(StringComparer.Ordinal);
    long latest=-1;
    public string Domain {get;}
    public NativePrequentialOpportunitySources(string domain,NativeOpportunitySourceOptions? options=null)
    {
        if(string.IsNullOrWhiteSpace(domain))throw new ArgumentException("OPPORTUNITY_SOURCE_DOMAIN");
        Domain=domain;this.options=options??new();
        if(this.options.MinimumEpisodes<1||this.options.MinimumDays<2||this.options.PriorDays<0m||
            this.options.SelectionPenalty<0m||this.options.PayoffPenalty<0m||
            this.options.Objective is not ("MAGNITUDE_REGRET" or "ECONOMIC_REGRET"))
            throw new ArgumentException("OPPORTUNITY_SOURCE_OPTIONS");
    }
    static void Check(NativeOpportunitySourceQuery q)
    {
        if(string.IsNullOrWhiteSpace(q.Id)||string.IsNullOrWhiteSpace(q.Symbol)||
            string.IsNullOrWhiteSpace(q.Family)||q.Side is not (-1 or 1)||q.At<=0)
            throw new ArgumentException("OPPORTUNITY_SOURCE_QUERY");
    }
    public void Observe(NativeOpportunitySourceOutcome row)
    {
        Check(new(row.Id,row.Symbol,row.Family,row.Side,row.DecisionAt));
        if(row.Domain!=Domain||row.DecisionAt>=row.ClosedAt||row.ClosedAt>row.AvailableAt||row.AvailableAt<latest||row.RiskEur<=0m||
            observed.Contains(row.Id))throw new ArgumentException("OPPORTUNITY_SOURCE_IDENTITY_OR_MATURITY");
        if(pending.TryGetValue(row.Id,out var issued))
        {
            if(issued.Query!=new NativeOpportunitySourceQuery(row.Id,row.Symbol,row.Family,row.Side,row.DecisionAt))
                throw new ArgumentException("OPPORTUNITY_SOURCE_FORECAST_OUTCOME_BINDING");
            decimal g=row.GrossEur/row.RiskEur,n=row.NetEur/row.RiskEur;
            decimal LossOf(NativeEurPayoff p)
            {
                bool active=p.GrossMeanEur>0m&&p.NetMeanEur>0m;
                decimal regret=active?Math.Max(0m,-n):Math.Max(0m,n);
                return options.Objective=="ECONOMIC_REGRET"?regret:
                    (Math.Abs(p.GrossMeanEur-g)+Math.Abs(p.NetMeanEur-n))/2m+regret;
            }
            decimal baseline=LossOf(issued.Forecasts[0]!);
            if(!feedback.TryGetValue((row.Family,row.Side),out var pool))
                feedback.Add((row.Family,row.Side),pool=new());
            pool.Add(row.DecisionAt/Day,row.Symbol,row.AvailableAt,
                issued.Forecasts.Select(p=>p is null?(decimal?)null:LossOf(p)-baseline).ToArray());
            pending.Remove(row.Id);
        }
        observed.Add(row.Id);
        if(!history.TryGetValue((row.Family,row.Side),out var cells))
            history.Add((row.Family,row.Side),cells=new());
        var key=(row.AvailableAt/Day,row.Symbol);
        if(!cells.TryGetValue(key,out var totals))cells.Add(key,totals=new());
        totals.Add(row);latest=row.AvailableAt;
    }
    NativeEurPayoff? Estimate(NativeOpportunitySourceQuery q,int source)
    {
        if(!history.TryGetValue((q.Family,q.Side),out var cells))return null;
        long from=source==1?q.At/Day-6:source==2?q.At/Day-27:long.MinValue;
        var rows=cells.Where(x=>x.Key.Day>=from&&(source!=3||x.Key.Symbol==q.Symbol)).ToArray();
        int labels=rows.Sum(x=>x.Value.Count);
        var daily=rows.GroupBy(x=>x.Key.Day).Select(day=>(
            Gross:day.Average(x=>x.Value.Gross/x.Value.Count),
            Net:day.Average(x=>x.Value.Net/x.Value.Count),
            Positive:day.Average(x=>(decimal)x.Value.Positive/x.Value.Count))).ToArray();
        if(labels<options.MinimumEpisodes||daily.Length<options.MinimumDays)return null;
        decimal Lower(decimal[] values)
        {
            decimal mean=values.Average();
            return mean-options.PayoffPenalty*(decimal)Math.Sqrt((double)(
                values.Sum(x=>(x-mean)*(x-mean))/(values.Length*(values.Length-1m))));
        }
        return new(labels,daily.Length,daily.Average(x=>x.Gross),Lower(daily.Select(x=>x.Gross).ToArray()),
            daily.Average(x=>x.Net),Lower(daily.Select(x=>x.Net).ToArray()),daily.Average(x=>x.Positive),
            rows.Min(x=>x.Value.Worst),rows.Max(x=>x.Value.Best))
            {Cohort="PREQUENTIAL_MONETARY/"+Sources[source],LatestEligibleObservationAt=rows.Max(x=>x.Value.Latest)};
    }
    public NativeOpportunitySourcePrediction? Predict(NativeOpportunitySourceQuery q,bool issue=false)
    {
        Check(q);
        if(q.At<=latest)throw new ArgumentException("OPPORTUNITY_SOURCE_EQUAL_OR_FUTURE_MATURITY");
        var baseline=Estimate(q,0);if(baseline is null)return null;
        // A missing cohort is not a forecast with zero comparative error.
        var estimates=Enumerable.Range(0,4).Select(i=>i==0?baseline:Estimate(q,i)).ToArray();
        feedback.TryGetValue((q.Family,q.Side),out var pool);
        // First equalize each symbol inside a decision day, then equalize days.
        // Hundreds of overlapping labels cannot become hundreds of daily votes.
        // All observed maturities are strictly earlier (checked above). Exact
        // day/symbol sums replace rescanning individual errors. No truncation.
        int winner=0;decimal best=0m;decimal? difference=null;
        if(pool is not null)
            for(int i=1;i<4;i++)
            {
                if(estimates[i] is null||pool.CountFor(i)<options.MinimumEpisodes)continue;
                var days=pool.Daily(i);
                if(days.Length<options.MinimumDays)continue;
                decimal mass=days.Length+options.PriorDays,mean=days.Sum()/mass;
                decimal sem=(decimal)Math.Sqrt((double)((days.Sum(x=>(x-mean)*(x-mean))+
                    options.PriorDays*mean*mean)/(mass*(mass-1m))));
                decimal upper=mean+options.SelectionPenalty*sem;
                // Only genuinely paired baseline/source forecasts contribute.
                // Each source must still be supported at this decision.
                if(upper<best){best=upper;winner=i;difference=mean;}
            }
        if(issue)
        {
            if(observed.Contains(q.Id)||!pending.TryAdd(q.Id,new(q,estimates)))
                throw new ArgumentException("OPPORTUNITY_SOURCE_DUPLICATE_ORIGIN");
        }
        var baseEstimate=new NativeOpportunitySourceEstimate(Sources[0],baseline,pool?.CountFor(0)??0,
            pool?.Daily(0).Length??0,0m,pool?.LatestFor(0));
        return new(q,baseEstimate,new(Sources[winner],estimates[winner]!,pool?.CountFor(winner)??0,
            pool?.Daily(winner).Length??0,difference,pool?.LatestFor(winner)));
    }
    public object Footprint()=>new {ObservedOutcomes=observed.Count,PendingPredictions=pending.Count,
        FeedbackLabels=feedback.Values.Sum(x=>x.Count),
        FeedbackCohortCells=feedback.Values.Sum(x=>x.Days.Values.Sum(y=>y.Count)),
        MonetaryHistoryCells=history.Values.Sum(x=>x.Count),IndividualErrorRowsRetained=0,
        IndividualErrorRowsScannedPerPrediction=0,HistoryTruncated=false};
    public static NativePrequentialOpportunitySources Rebuild(string domain,
        IEnumerable<NativeOpportunitySourceOutcome> source,long through,NativeOpportunitySourceOptions? options=null)
    {
        var rows=source.Where(x=>x.AvailableAt<=through).ToArray();
        if(rows.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=rows.Length)
            throw new ArgumentException("OPPORTUNITY_SOURCE_REBUILD_DUPLICATE");
        var mature=rows.OrderBy(x=>x.AvailableAt).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        var model=new NativePrequentialOpportunitySources(domain,options);int cursor=0;
        foreach(var row in rows.OrderBy(x=>x.DecisionAt).ThenBy(x=>x.Id,StringComparer.Ordinal))
        {
            while(cursor<mature.Length&&mature[cursor].AvailableAt<row.DecisionAt)model.Observe(mature[cursor++]);
            model.Predict(new(row.Id,row.Symbol,row.Family,row.Side,row.DecisionAt),issue:true);
        }
        while(cursor<mature.Length)model.Observe(mature[cursor++]);
        return model;
    }
}
