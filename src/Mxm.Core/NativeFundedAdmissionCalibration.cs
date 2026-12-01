namespace Mxm.Core;

// Selection-only causal feedback on reconciled funded admissions. This is
// an experimental correction of means, lower scores and sign frequency,
// not a calibrated joint distribution or portfolio confidence bound.
public sealed record NativeFundedFeedbackEvidence(int Count,int Days,string Scope,
    decimal RawGrossMeanEur,decimal RawNetMeanEur,decimal RawGrossLowerEur,decimal RawNetLowerEur,
    decimal RawPositiveFraction,decimal GrossAdjustmentEur,decimal NetAdjustmentEur,
    decimal PositiveAdjustment,decimal GrossResidualSemEur,decimal NetResidualSemEur,long? LatestAvailableAt);
public sealed record NativeFundedFillForecast(long At,decimal RequestedUnits,decimal FilledUnits,decimal ReservedRiskEur,
    decimal KnownRoundTripCostEur,decimal FundingCeilingEur,NativeEurPayoff Payoff);
internal static class NativeFundedAdmissionCalibration
{
    internal sealed record Error(string Symbol,string Family,int Side,long AvailableAt,
        decimal GrossR,decimal NetR,decimal PositiveError);
    const long Day=86_400_000L;
    // Register the original unadjusted prediction, not the adjusted estimate.
    // Never equate a requested volume forecast with a resized execution.
    internal static Error? Observe(NativeEurOpportunity admission,string symbol,string family,int side,
        long decisionAt,long openedAt,long closedAt,long availableAt,decimal filledUnits,
        decimal admissionRisk,decimal gross,decimal net)
    {
        if(admission.At!=decisionAt||admission.Symbol!=symbol||admission.Family!=family||admission.Side!=side||
            admission.Decision!=(side>0?"LONG_PENDING":"SHORT_PENDING")||admission.Units!=filledUnits||
            admission.ReservedRiskEur!=admissionRisk||admissionRisk<=0m||filledUnits<=0m||
            !(decisionAt<openedAt&&openedAt<=closedAt&&closedAt<=availableAt)||
            admission.Payoff is not {LatestEligibleObservationAt:long fitted,FundedFeedback:{ } raw}||fitted>=decisionAt)
            return null;
        return new(symbol,family,side,availableAt,(gross-raw.RawGrossMeanEur)/admissionRisk,
            (net-raw.RawNetMeanEur)/admissionRisk,(net>0m?1m:0m)-raw.RawPositiveFraction);
    }
    internal static NativeEurPayoff Adjust(NativeEurPayoff raw,IEnumerable<Error> errors,string symbol,string family,
        int side,long at,decimal risk,decimal cost)
    {
        if(risk<=0m||cost<0m||raw.FundedFeedback is not null)throw new ArgumentException("FUNDED_FEEDBACK_INPUT");
        var prior=errors.Where(e=>e.AvailableAt<at&&e.Family==family&&e.Side==side).ToArray();
        var local=prior.Where(e=>e.Symbol==symbol).ToArray();
        var pool=local.Select(e=>e.AvailableAt/Day).Distinct().Take(3).Count()==3?local:prior;
        string scope=pool.Length==0?"NO_MATURED_FEEDBACK":ReferenceEquals(pool,local)?"SYMBOL_FAMILY_SIDE":"FAMILY_SIDE";
        var daily=pool.GroupBy(e=>e.AvailableAt/Day).Select(g=>(Gross:g.Average(e=>e.GrossR),
            Net:g.Average(e=>e.NetR),Positive:g.Average(e=>e.PositiveError))).ToArray();
        // Three zero-error day units regularize both signed corrections.
        // No optimization of a score cut-off or universal entry probability.
        decimal mass=daily.Length+3m;
        decimal gmean=daily.Sum(x=>x.Gross)/mass,nmean=daily.Sum(x=>x.Net)/mass,pmean=daily.Sum(x=>x.Positive)/mass;
        decimal Sem(Func<(decimal Gross,decimal Net,decimal Positive),decimal> get,decimal mean)
        {
            if(daily.Length==0)return 0m;
            decimal ss=daily.Sum(x=>(get(x)-mean)*(get(x)-mean))+3m*mean*mean;
            return (decimal)Math.Sqrt((double)(ss/(mass*(mass-1m))))*risk;
        }
        decimal gshift=gmean*risk,nshift=nmean*risk;
        decimal gs=Sem(x=>x.Gross,gmean),ns=Sem(x=>x.Net,nmean);
        decimal gross=raw.GrossMeanEur+gshift;
        decimal net=Math.Min(raw.NetMeanEur+nshift,gross-cost);
        decimal glower=Math.Min(gross,raw.GrossLowerEur+gshift-gs);
        decimal nlower=Math.Min(net,Math.Min(glower-cost,raw.NetLowerEur+nshift-ns));
        decimal probability=Math.Clamp(raw.ObservedPositiveNetFraction+pmean,0m,1m);
        return raw with {GrossMeanEur=gross,NetMeanEur=net,GrossLowerEur=glower,NetLowerEur=nlower,
            ObservedPositiveNetFraction=probability,
            ExpectedShortfallEur=raw.ExpectedShortfallEur is decimal tail?Math.Min(tail,tail+nshift):null,
            // Raw quantiles and extrema retain their original semantics. The
            // corrected lower score does not certify a predictive quantile.
            FundedFeedback=new(pool.Length,daily.Length,scope,raw.GrossMeanEur,raw.NetMeanEur,
                raw.GrossLowerEur,raw.NetLowerEur,raw.ObservedPositiveNetFraction,gross-raw.GrossMeanEur,
                net-raw.NetMeanEur,probability-raw.ObservedPositiveNetFraction,gs,ns,
                pool.Length==0?null:pool.Max(e=>e.AvailableAt))};
    }
}
