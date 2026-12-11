namespace Mxm.Core;

internal sealed record NativeIndependentPriceForecast(NativePriceComponent Target,int ColumnMask,int SupportColumnMask,
    int Samples,int Days,long LatestAvailableAt,decimal Mean,decimal Lower,decimal Median,decimal Upper,decimal PositiveProbability);

// Independent column masks are deliberately distinct from the original paired
// block masks. A known column must not require its absent sibling. The caller
// registers the comparison window and support minima; no universal limit.
internal static class NativeIndependentPriceModel
{
    internal const int AllColumns=511;
    internal static bool Supports(NativePartialPriceState state,int columns)
        =>columns>=0&&columns<=AllColumns&&state.Features.Length==9&&
            Enumerable.Range(0,9).All(i=>(columns&(1<<i))==0||state.Features[i].HasValue);

    internal static NativeIndependentPriceForecast? Estimate(IEnumerable<NativePartialPriceRow> history,
        NativePartialPriceState target,long decisionAt,NativePriceComponent component,
        int columns,int supportColumns,int? maximumMatureRows,int minimumRows,int minimumDays)
    {
        if(columns<0||columns>AllColumns||supportColumns<0||supportColumns>AllColumns||
            (columns&supportColumns)!=columns||target.Origin>=decisionAt||minimumRows<1||minimumDays<1||
            maximumMatureRows is int cap&&cap<minimumRows)
            throw new ArgumentException("INDEPENDENT_PRICE_MODEL_BINDING");
        if(!Supports(target,supportColumns))return null;
        var eligible=history.Where(r=>r.State.Symbol==target.Symbol&&r.State.Origin==r.Label.Origin&&
            r.State.Origin<r.Label.AvailableAt&&r.Label.AvailableAt<decisionAt&&r.State.Origin<target.Origin&&
            Supports(r.State,supportColumns)&&r.Label.Value(component).HasValue).OrderBy(r=>r.State.Origin).ToArray();
        if(eligible.Select(r=>r.State.Origin).Distinct().Count()!=eligible.Length)
            throw new ArgumentException("INDEPENDENT_PRICE_DUPLICATE_ORIGIN");
        var rows=maximumMatureRows is int n?eligible.TakeLast(n).ToArray():eligible;
        var byDay=rows.GroupBy(r=>r.Label.AvailableAt/NativePartialPricePanel.Day).ToDictionary(g=>g.Key,g=>g.Count());
        if(rows.Length<minimumRows||byDay.Count<minimumDays)return null;
        int[] selected=Enumerable.Range(0,9).Where(i=>(columns&(1<<i))!=0).ToArray();
        var scales=selected.Select(i=>
        {
            decimal mean=rows.Average(r=>r.State.Features[i]!.Value);
            return rows.Average(r=>Math.Abs(r.State.Features[i]!.Value-mean));
        }).ToArray();
        var weighted=rows.Select(r=>
        {
            decimal distance=0m;int count=0;
            for(int j=0;j<selected.Length;j++)if(scales[j]>0m)
            {
                distance+=Math.Abs(r.State.Features[selected[j]]!.Value-target.Features[selected[j]]!.Value)/scales[j];
                count++;
            }
            decimal affinity=1m/(1m+(count>0?distance/count:0m));
            return (Value:r.Label.Value(component)!.Value,Weight:affinity/byDay[r.Label.AvailableAt/NativePartialPricePanel.Day]);
        }).OrderBy(r=>r.Value).ToArray();
        decimal mass=weighted.Sum(r=>r.Weight);
        decimal Quantile(decimal p)
        {
            decimal acc=0m;foreach(var row in weighted){acc+=row.Weight;if(acc>=p*mass)return row.Value;}
            return weighted[^1].Value;
        }
        return new(component,columns,supportColumns,rows.Length,byDay.Count,rows.Max(r=>r.Label.AvailableAt),
            weighted.Sum(r=>r.Weight*r.Value)/mass,Quantile(.1m),Quantile(.5m),Quantile(.9m),
            weighted.Where(r=>r.Value>0m).Sum(r=>r.Weight)/mass);
    }
}
