namespace Mxm.Core;

public sealed record NativeOriginalFeedbackOptions(int LookbackDays=30,int MinimumDays=5,decimal PriorDays=5m,
    bool AdjustGross=true,bool AdjustNet=true,bool AdjustProbability=false,string Context="LOCAL",
    string ErrorBasis="EFFECTIVE_RESIDUAL_V1",string Stages="BOTH")
{
    // Opt-in research epoch only. Do not silently change archived policies.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseReconciledMonetaryWithIncompletePath {get;init;}
    public void Verify()
    {
        if(LookbackDays<0||MinimumDays<1||PriorDays<0m||Context is not ("LOCAL" or "REGIME")||
           !(AdjustGross||AdjustNet||AdjustProbability)||ErrorBasis is not ("EFFECTIVE_RESIDUAL_V1" or "RAW_BASELINE_V2")||
           Stages is not ("BOTH" or "ADMISSION" or "FILL"))throw new ArgumentException("ORIGINAL_FEEDBACK_OPTIONS");
    }
}
public sealed record NativeOriginalFeedbackEvidence(int Episodes,int Days,long LatestAvailableAt,
    decimal RawGrossEur,decimal RawNetEur,decimal RawProbability,decimal GrossShiftEur,decimal NetShiftEur,
    decimal ProbabilityShift,NativeOriginalFeedbackOptions Options,bool OriginalForecasts=true)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeEurPayoff? RawPayoff { get; init; }
}

// Recalibration from errors of predictions that this exact book actually made.
// Admission/fill, alternative books and cost scenarios never share labels.
public sealed class NativeOriginalForecastFeedback
{
    const long Day=86_400_000L;
    sealed record Row(NativeRegimeTransitionState? Regime,NativeOriginalDecisionError Error);
    readonly List<Row> rows=new();
    readonly Dictionary<(string Book,string Symbol,string Family,int Side,string Stage),List<Row>> cohorts=new();
    readonly HashSet<(string Book,string Episode,string Stage)> seen=new();
    public bool Observe(NativeOriginalDecisionReceipt receipt,NativeOriginalFundedOutcome outcome)
    {
        var d=NativeOriginalDecisionMemory.Read(receipt);
        var e=NativeOriginalDecisionMemory.Score(receipt,outcome);
        if(e.Status!="RECONCILED"||e.RiskEur<=0m||e.GrossErrorEur is null||e.NetErrorEur is null||e.ProbabilityError is null)return false;
        if(!seen.Add((e.BookDomain,e.EpisodeId,e.Stage)))throw new ArgumentException("ORIGINAL_FEEDBACK_DUPLICATE_EPISODE_STAGE");
        var row=new Row(d.Context?.RegimeTransition,e);rows.Add(row);
        var key=(e.BookDomain,e.Symbol,e.Family,e.Side,e.Stage);
        if(!cohorts.TryGetValue(key,out var cohort))cohorts.Add(key,cohort=new());
        cohort.Add(row);return true;
    }
    public NativeEurPayoff Adjust(NativeEurPayoff raw,string book,string symbol,string family,int side,string stage,
        long at,decimal risk,decimal cost,NativeEurDecisionContext? context,NativeOriginalFeedbackOptions options)
    {
        options.Verify();
        if(stage is not ("ADMISSION" or "FILL")||risk<=0m||cost<0m||raw.OriginalFeedback is not null)
            throw new ArgumentException("ORIGINAL_FEEDBACK_QUERY");
        if(options.Stages!="BOTH"&&options.Stages!=stage)return raw;
        if(NativeOriginalPrediction.TargetOf(raw)!="WHOLE_EPISODE")return raw;
        var query=options.ErrorBasis=="RAW_BASELINE_V2"?
            cohorts.GetValueOrDefault((book,symbol,family,side,stage))??Enumerable.Empty<Row>():rows;
        var pool=query.Where(r=>r.Error.BookDomain==book&&r.Error.Symbol==symbol&&r.Error.Family==family&&
            r.Error.Side==side&&r.Error.Stage==stage&&r.Error.AvailableAt<at&&
            (options.LookbackDays==0||r.Error.AvailableAt>=at-(long)options.LookbackDays*Day)&&
            (options.Context=="LOCAL"||context?.RegimeTransition is not null&&
                r.Regime==context.RegimeTransition)).ToArray();
        var ordered=options.ErrorBasis=="RAW_BASELINE_V2"?pool.OrderBy(r=>r.Error.AvailableAt)
            .ThenBy(r=>r.Error.EpisodeId,StringComparer.Ordinal).ToArray():pool;
        var daily=ordered.GroupBy(r=>r.Error.AvailableAt/Day).Select(g=>(
            Gross:g.Average(r=>(options.ErrorBasis=="RAW_BASELINE_V2"?r.Error.Decomposition!.RawGrossErrorEur:r.Error.GrossErrorEur)/r.Error.RiskEur),
            Net:g.Average(r=>(options.ErrorBasis=="RAW_BASELINE_V2"?r.Error.Decomposition!.RawNetErrorEur:r.Error.NetErrorEur)/r.Error.RiskEur),
            Probability:g.Average(r=>options.ErrorBasis=="RAW_BASELINE_V2"?r.Error.Decomposition!.RawProbabilityError:r.Error.ProbabilityError))).ToArray();
        // Unsupported information keeps the raw forecast. No payoff-based
        // fallback to another context, family, symbol, stage or cost scenario.
        if(daily.Length<options.MinimumDays)return raw;
        decimal mass=daily.Length+options.PriorDays;
        decimal Shift(IEnumerable<decimal?> values)=>values.Sum(x=>x??0m)/mass;
        decimal grossR=options.AdjustGross?Shift(daily.Select(d=>d.Gross)):0m;
        decimal netR=options.AdjustNet?Shift(daily.Select(d=>d.Net)):0m;
        decimal probability=options.AdjustProbability?Shift(daily.Select(d=>d.Probability)):0m;
        decimal Sem(IEnumerable<decimal?> values,decimal shift)
        {
            if(mass<=1m)return 0m;
            return (decimal)Math.Sqrt((double)((values.Sum(v=>((v??0m)-shift)*((v??0m)-shift))+
                options.PriorDays*shift*shift)/(mass*(mass-1m))))*risk;
        }
        decimal gs=options.AdjustGross?Sem(daily.Select(d=>d.Gross),grossR):0m;
        decimal ns=options.AdjustNet?Sem(daily.Select(d=>d.Net),netR):0m;
        decimal gross=raw.GrossMeanEur+grossR*risk;
        decimal net=Math.Min(raw.NetMeanEur+netR*risk,gross-cost);
        decimal glower=Math.Min(gross,raw.GrossLowerEur+grossR*risk-gs);
        decimal nlower=Math.Min(net,Math.Min(glower-cost,raw.NetLowerEur+netR*risk-ns));
        decimal p=Math.Clamp(raw.ObservedPositiveNetFraction+probability,0m,1m);
        return raw with {GrossMeanEur=gross,NetMeanEur=net,GrossLowerEur=glower,NetLowerEur=nlower,
            ExpectedShortfallEur=raw.ExpectedShortfallEur is decimal tail?Math.Min(tail,tail+netR*risk-ns):null,
            GrossExpectedShortfallEur=raw.GrossExpectedShortfallEur is decimal grossTail?Math.Min(grossTail,grossTail+grossR*risk-gs):null,
            LatestEligibleObservationAt=raw.LatestEligibleObservationAt is long through?Math.Max(through,pool.Max(r=>r.Error.AvailableAt)):null,
            ObservedPositiveNetFraction=p,OriginalFeedback=new(pool.Length,daily.Length,pool.Max(r=>r.Error.AvailableAt),
                raw.GrossMeanEur,raw.NetMeanEur,raw.ObservedPositiveNetFraction,gross-raw.GrossMeanEur,
                net-raw.NetMeanEur,p-raw.ObservedPositiveNetFraction,options)
                {RawPayoff=options.ErrorBasis=="RAW_BASELINE_V2"?raw:null}};
    }
}
