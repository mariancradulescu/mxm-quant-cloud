namespace Mxm.Core;

// Research information only. Earlier completed session CFD returns supply a
// distinct regional price input. Target outcomes and future peer rows are never
// inputs to the decision. No implied executable quotes or capital.
public sealed record NativeRegionalSessionFact(string Symbol,long From,long Through,decimal? ReturnBps,decimal ScaleBps);
public sealed record NativeRegionalSessionForecast(decimal NormalizedImpulse,int Side,long LatestSourceAt,string[] Sources);
public static class NativeRegionalSessionTransmission
{
    const long Day=86_400_000;
    public static NativeRegionalSessionForecast? Predict(IEnumerable<NativeRegionalSessionFact> facts,
        string target,long at,string[] peers)
    {
        if(at<=0||string.IsNullOrWhiteSpace(target)||peers.Length<2||peers.Distinct(StringComparer.Ordinal).Count()!=peers.Length||
            peers.Contains(target,StringComparer.Ordinal))throw new ArgumentException("REGIONAL_SESSION_QUERY");
        var chosen=new List<NativeRegionalSessionFact>();
        foreach(string peer in peers)
        {
            // Same UTC day of completed price observation, strictly before
            // target entry; no next-day fill or last-value carry.
            var rows=facts.Where(x=>x.Symbol==peer&&x.Through/Day==at/Day&&x.Through<at).ToArray();
            if(rows.Length>1)throw new ArgumentException("REGIONAL_SESSION_AMBIGUOUS_PEER");
            if(rows.Length!=1||rows[0].ReturnBps is null)return null;
            var row=rows[0];
            if(row.From<=0||row.From>=row.Through||row.ScaleBps<=0m)throw new ArgumentException("REGIONAL_SESSION_FACT");
            chosen.Add(row);
        }
        decimal impulse=chosen.Average(x=>x.ReturnBps!.Value/x.ScaleBps);
        return new(impulse,Math.Sign(impulse),chosen.Max(x=>x.Through),chosen.Select(x=>x.Symbol).ToArray());
    }
}
