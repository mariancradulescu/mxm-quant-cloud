namespace Mxm.Core;

// A single closed episode can carry two forecast receipts. Each residual
// history is stage-specific; the two are NEVER pooled as independent labels.
// This component is a shadow learner; it does not change order admission.
internal static class NativeStageMonetaryLearning
{
    internal enum Stage { Admission, Fill }
    internal sealed record Forecast(long At,decimal Units,decimal Risk,decimal Cost,decimal FundingCeiling,
        long FittedThrough,decimal Gross,decimal Net,decimal Positive,decimal OriginalAdjustedNet);
    internal sealed record Episode(string Id,string Symbol,string Family,int Side,long DecisionAt,long FillAt,long CloseAt,long AvailableAt,
        decimal FilledUnits,decimal AdmissionRisk,decimal FillRisk,decimal Gross,decimal Net,decimal ExecutionCosts,decimal Financing,
        Forecast Admission,Forecast Fill);
    internal sealed record Estimate(int Observations,int Days,long? LatestAvailableAt,decimal Gross,decimal Net,decimal Positive,
        decimal GrossResidualR,decimal NetResidualR,decimal PositiveResidual,decimal ResidualDaySemR);
    internal static bool Valid(Episode e)
    {
        bool ForecastValid(Forecast f)=>f.Units>0m&&f.Risk>0m&&f.Cost>=0m&&f.FundingCeiling>=0m&&
            f.FittedThrough<f.At&&f.Positive is >=0m and <=1m;
        return !string.IsNullOrWhiteSpace(e.Id)&&!string.IsNullOrWhiteSpace(e.Symbol)&&!string.IsNullOrWhiteSpace(e.Family)&&
            e.Side is -1 or 1&&e.DecisionAt<e.FillAt&&e.FillAt<=e.CloseAt&&e.CloseAt<=e.AvailableAt&&
            e.Admission.At==e.DecisionAt&&e.Fill.At==e.FillAt&&e.Admission.Units>=e.FilledUnits&&e.Fill.Units==e.FilledUnits&&
            e.Admission.Risk==e.AdmissionRisk&&e.Fill.Risk==e.FillRisk&&e.ExecutionCosts>=0m&&
            Math.Abs(e.Gross-e.ExecutionCosts+e.Financing-e.Net)<=.00000001m&&ForecastValid(e.Admission)&&ForecastValid(e.Fill);
    }
    internal static Forecast? Receipt(Episode e,Stage stage)=>stage==Stage.Fill?e.Fill:
        e.Admission.Units==e.FilledUnits?e.Admission:null;

    internal sealed class Learner
    {
        const long Day=86_400_000L;
        readonly List<Episode> matured=new();
        readonly HashSet<string> ids=new(StringComparer.Ordinal);
        long latest=-1;
        internal void Observe(Episode e)
        {
            if(!Valid(e)||e.AvailableAt<latest||!ids.Add(e.Id))throw new ArgumentException("STAGE_LABEL_IDENTITY_OR_MATURITY");
            matured.Add(e);latest=e.AvailableAt;
        }
        internal Estimate Predict(string symbol,string family,int side,Stage stage,Forecast f)
        {
            if(f.At<=latest||f.FittedThrough>=f.At||f.Risk<=0m)throw new ArgumentException("STAGE_FORECAST_CAUSALITY");
            var pool=matured.Where(e=>e.Symbol==symbol&&e.Family==family&&e.Side==side)
                .Select(e=>(Episode:e,Receipt:Receipt(e,stage))).Where(x=>x.Receipt is not null).ToArray();
            var days=pool.GroupBy(x=>x.Episode.AvailableAt/Day).Select(g=>
                (Gross:g.Average(x=>(x.Episode.Gross-x.Receipt!.Gross)/x.Receipt.Risk),
                 Net:g.Average(x=>(x.Episode.Net-x.Receipt!.Net)/x.Receipt.Risk),
                 Sign:g.Average(x=>(x.Episode.Net>0m?1m:0m)-x.Receipt!.Positive))).ToArray();
            // The same fixed regularization scale as the historical comparator.
            // No cross-symbol transfer without evidence and no hard day gate.
            decimal mass=days.Length+3m,gross=days.Sum(x=>x.Gross)/mass,net=days.Sum(x=>x.Net)/mass,sign=days.Sum(x=>x.Sign)/mass;
            decimal sem=days.Length==0?0m:(decimal)Math.Sqrt((double)((days.Sum(x=>(x.Net-net)*(x.Net-net))+3m*net*net)/(mass*(mass-1m))));
            return new(pool.Length,days.Length,pool.Length==0?null:pool.Max(x=>x.Episode.AvailableAt),
                f.Gross+gross*f.Risk,f.Net+net*f.Risk,Math.Clamp(f.Positive+sign,0m,1m),gross,net,sign,sem);
        }
    }
}
