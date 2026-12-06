namespace Mxm.Core;

public sealed record NativeOriginalFeedbackOptions(int LookbackDays=30,int MinimumDays=5,decimal PriorDays=5m,
    bool AdjustGross=true,bool AdjustNet=true,bool AdjustProbability=false,string Context="LOCAL",
    string ErrorBasis="EFFECTIVE_RESIDUAL_V1",string Stages="BOTH")
{
    // Opt-in research epoch only. Do not silently change archived policies.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseReconciledMonetaryWithIncompletePath {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseIndependentComponents {get;init;}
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
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeComponentFeedbackSupport? ComponentSupport {get;init;}
}

public sealed record NativeFeedbackAxisSupport(int Episodes,int Days,long? LatestAvailableAt,decimal? Shift,decimal? StandardError);
public sealed record NativeComponentFeedbackSupport(NativeFeedbackAxisSupport Gross,NativeFeedbackAxisSupport Net,NativeFeedbackAxisSupport Probability);

// Recalibration from errors of predictions that this exact book actually made.
// Admission/fill, alternative books and cost scenarios never share labels.
public sealed class NativeOriginalForecastFeedback
{
    const long Day=86_400_000L;
    sealed record Row(NativeRegimeTransitionState? Regime,NativeOriginalDecisionError Error);
    readonly List<Row> rows=new();
    readonly Dictionary<(string Book,string Symbol,string Family,int Side,string Stage),List<Row>> cohorts=new();
    readonly HashSet<(string Book,string Episode,string Stage)> seen=new();
    readonly Dictionary<(string Book,string Episode,string Stage),(string Receipt,int Mask)> componentSeen=new();
    public bool Observe(NativeOriginalDecisionReceipt receipt,NativeOriginalFundedOutcome outcome,NativeOriginalFeedbackOptions? options=null)
    {
        var d=NativeOriginalDecisionMemory.Read(receipt);
        bool independent=options?.UseIndependentComponents==true;
        var e=NativeOriginalDecisionMemory.Score(receipt,outcome,independent);
        if(e.Status!="RECONCILED"||e.RiskEur<=0m)return false;
        if(independent)
        {
            if(options!.Stages!="BOTH"&&options.Stages!=e.Stage)return false;
            int mask=(options.AdjustGross&&e.GrossErrorEur.HasValue?1:0)|
                (options.AdjustNet&&e.NetErrorEur.HasValue?2:0)|(options.AdjustProbability&&e.ProbabilityError.HasValue?4:0);
            if(mask==0)return false;
            var identity=(e.BookDomain,e.EpisodeId,e.Stage);
            var prior=componentSeen.GetValueOrDefault(identity);
            if(prior.Mask!=0&&prior.Receipt!=e.ReceiptHash)throw new ArgumentException("ORIGINAL_COMPONENT_RECEIPT_CONFLICT");
            int fresh=mask&~prior.Mask;
            if(fresh==0)throw new ArgumentException("ORIGINAL_FEEDBACK_DUPLICATE_EPISODE_STAGE");
            componentSeen[identity]=(e.ReceiptHash,prior.Mask|fresh);
            // A later settlement can add NET and probability without
            // re-counting the already matured GROSS label.
            e=e with {GrossErrorEur=(fresh&1)!=0?e.GrossErrorEur:null,NetErrorEur=(fresh&2)!=0?e.NetErrorEur:null,
                ProbabilityError=(fresh&4)!=0?e.ProbabilityError:null,Brier=(fresh&4)!=0?e.Brier:null,
                Decomposition=e.Decomposition is { } d0?d0 with {
                    RawGrossErrorEur=(fresh&1)!=0?d0.RawGrossErrorEur:null,
                    RawNetErrorEur=(fresh&2)!=0?d0.RawNetErrorEur:null,
                    RawProbabilityError=(fresh&4)!=0?d0.RawProbabilityError:null,
                    RawBrier=(fresh&4)!=0?d0.RawBrier:null}:null};
        }
        else
        {
            if(e.GrossErrorEur is null||e.NetErrorEur is null||e.ProbabilityError is null)return false;
            if(!seen.Add((e.BookDomain,e.EpisodeId,e.Stage)))throw new ArgumentException("ORIGINAL_FEEDBACK_DUPLICATE_EPISODE_STAGE");
        }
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
        if(NativeOriginalPrediction.TargetOf(raw,options.UseIndependentComponents)!="WHOLE_EPISODE")return raw;
        var query=options.ErrorBasis=="RAW_BASELINE_V2"?
            cohorts.GetValueOrDefault((book,symbol,family,side,stage))??Enumerable.Empty<Row>():rows;
        var pool=query.Where(r=>r.Error.BookDomain==book&&r.Error.Symbol==symbol&&r.Error.Family==family&&
            r.Error.Side==side&&r.Error.Stage==stage&&r.Error.AvailableAt<at&&
            (options.LookbackDays==0||r.Error.AvailableAt>=at-(long)options.LookbackDays*Day)&&
            (options.Context=="LOCAL"||context?.RegimeTransition is not null&&
                r.Regime==context.RegimeTransition)).ToArray();
        var ordered=options.ErrorBasis=="RAW_BASELINE_V2"?pool.OrderBy(r=>r.Error.AvailableAt)
            .ThenBy(r=>r.Error.EpisodeId,StringComparer.Ordinal).ToArray():pool;
        if(options.UseIndependentComponents)return AdjustComponents(raw,ordered,risk,cost,options);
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
    // Each axis owns its own observed sample and maturity support. A missing
    // residual never enters a denominator or becomes a zero observation.
    static NativeEurPayoff AdjustComponents(NativeEurPayoff raw,Row[] pool,decimal risk,decimal cost,NativeOriginalFeedbackOptions options)
    {
        bool baseline=options.ErrorBasis=="RAW_BASELINE_V2";
        NativeFeedbackAxisSupport Axis(bool enabled,Func<NativeOriginalDecisionError,decimal?> select)
        {
            if(!enabled)return new(0,0,null,null,null);
            var valid=pool.Select(r=>(r.Error.AvailableAt,Value:select(r.Error))).Where(x=>x.Value.HasValue).ToArray();
            var daily=valid.GroupBy(x=>x.AvailableAt/Day).Select(g=>g.Average(x=>x.Value!.Value)).ToArray();
            long? latest=valid.Length==0?null:valid.Max(x=>x.AvailableAt);
            if(daily.Length<options.MinimumDays)return new(valid.Length,daily.Length,latest,null,null);
            decimal mass=daily.Length+options.PriorDays,shift=daily.Sum()/mass;
            decimal sem=mass<=1m?0m:(decimal)Math.Sqrt((double)((daily.Sum(x=>(x-shift)*(x-shift))+
                options.PriorDays*shift*shift)/(mass*(mass-1m))));
            return new(valid.Length,daily.Length,latest,shift,sem);
        }
        var g=Axis(options.AdjustGross,e=>(baseline?e.Decomposition?.RawGrossErrorEur:e.GrossErrorEur)/e.RiskEur);
        var n=Axis(options.AdjustNet,e=>(baseline?e.Decomposition?.RawNetErrorEur:e.NetErrorEur)/e.RiskEur);
        var p=Axis(options.AdjustProbability,e=>baseline?e.Decomposition?.RawProbabilityError:e.ProbabilityError);
        var axes=new[]{g,n,p};var active=axes.Where(x=>x.Shift.HasValue).ToArray();
        if(active.Length==0)return raw;
        // A missing component retains its forecast. The existing monetary
        // gross-minus-cost cap still applies when another monetary axis changes.
        decimal gross=raw.GrossMeanEur+(g.Shift??0m)*risk;
        decimal glower=Math.Min(gross,raw.GrossLowerEur+((g.Shift??0m)-(g.StandardError??0m))*risk);
        decimal net=raw.NetMeanEur+(n.Shift??0m)*risk;
        decimal nlower=raw.NetLowerEur+((n.Shift??0m)-(n.StandardError??0m))*risk;
        if(g.Shift.HasValue||n.Shift.HasValue)
        {net=Math.Min(net,gross-cost);nlower=Math.Min(net,Math.Min(glower-cost,nlower));}
        decimal probability=Math.Clamp(raw.ObservedPositiveNetFraction+(p.Shift??0m),0m,1m);
        long latest=active.Max(x=>x.LatestAvailableAt!.Value);
        // Episodes/Days are union-of-eligible rows, not sum of correlated axes.
        var used=pool.Where(r=>g.Shift.HasValue&&(baseline?r.Error.Decomposition?.RawGrossErrorEur:r.Error.GrossErrorEur).HasValue||
            n.Shift.HasValue&&(baseline?r.Error.Decomposition?.RawNetErrorEur:r.Error.NetErrorEur).HasValue||
            p.Shift.HasValue&&(baseline?r.Error.Decomposition?.RawProbabilityError:r.Error.ProbabilityError).HasValue).ToArray();
        return raw with {GrossMeanEur=gross,GrossLowerEur=glower,NetMeanEur=net,NetLowerEur=nlower,
            ExpectedShortfallEur=raw.ExpectedShortfallEur is decimal tail&&n.Shift.HasValue?Math.Min(tail,tail+(n.Shift.Value-n.StandardError!.Value)*risk):raw.ExpectedShortfallEur,
            GrossExpectedShortfallEur=raw.GrossExpectedShortfallEur is decimal grossTail&&g.Shift.HasValue?Math.Min(grossTail,grossTail+(g.Shift.Value-g.StandardError!.Value)*risk):raw.GrossExpectedShortfallEur,
            LatestEligibleObservationAt=raw.LatestEligibleObservationAt is long through?Math.Max(through,latest):latest,
            ObservedPositiveNetFraction=probability,
            OriginalFeedback=new(used.Select(r=>r.Error.EpisodeId).Distinct(StringComparer.Ordinal).Count(),used.Select(r=>r.Error.AvailableAt/Day).Distinct().Count(),latest,
                raw.GrossMeanEur,raw.NetMeanEur,raw.ObservedPositiveNetFraction,gross-raw.GrossMeanEur,
                net-raw.NetMeanEur,probability-raw.ObservedPositiveNetFraction,options)
                {RawPayoff=baseline?raw:null,ComponentSupport=new(g,n,p)}};
    }
}
