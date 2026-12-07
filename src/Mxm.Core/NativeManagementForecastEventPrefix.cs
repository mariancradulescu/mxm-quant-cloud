namespace Mxm.Core;

// A prediction event is not a periodic mark. Intervening valid marks without
// a prediction do not create a forecast or its delta. A gap, clock ambiguity,
// volume/plan-risk change, or incompatible actual prediction breaks the pair.
public sealed record NativeManagementForecastEvent(NativeManagementDynamicState State,long PreviousForecastAt,long PreviousForecastSequence);
public sealed class NativeManagementForecastEventPrefix
{
    sealed record Cursor(NativeManagementDynamicMark Last,NativeManagementDynamicMark? Forecast);
    readonly Dictionary<(string,string),Cursor> cursors=new();
    public NativeManagementForecastEvent? Observe(NativeManagementDynamicState s)
    {
        var m=s.Mark;var k=(m.Book,m.Episode);
        cursors.TryGetValue(k,out var c);
        if(c is not null&&(m.Sequence<=c.Last.Sequence||m.At<c.Last.At))
            throw new ArgumentException("FORECAST_EVENT_CLOCK");
        bool connected=c is not null&&s.PreviousAt==c.Last.At&&m.At>c.Last.At&&
            m.Units==c.Last.Units&&m.Risk==c.Last.Risk&&m.OpenedAt==c.Last.OpenedAt;
        var old=connected?c!.Forecast:null;
        bool eventPresent=m.Method is not null||m.Target is not null||m.OriginalMean.HasValue||m.OriginalProbability.HasValue;
        bool eligible=m.Method is not null&&m.Target is not null&&m.OriginalMean.HasValue;
        cursors[k]=new(m,eventPresent?(eligible?m:null):old);
        if(!eligible||old is null||old.Method!=m.Method||old.Target!=m.Target||old.Horizon!=m.Horizon||
            s.ChangePerHour is null||s.Giveback is null||s.Favorable is null||s.Adverse is null)return null;
        return new(s with {OriginalMeanChange=m.OriginalMean!.Value-old.OriginalMean!.Value,
            OriginalProbabilityChange=m.OriginalProbability is decimal p&&old.OriginalProbability is decimal q?p-q:null},
            old.At,old.Sequence);
    }
}
