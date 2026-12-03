namespace Mxm.Core;

public sealed record NativeEconomicSurfacePoint(string Id,Dictionary<string,string> Coordinates,
    Dictionary<string,decimal?> Objectives,string[] MandatoryRejections);
public sealed record NativeEconomicInteraction(decimal? Difference,int ObservedCorners,bool Complete);

// Complementary matrix/Pareto/ablation methodology, not a purported CLI verb.
// Arbitrary dimensionality; missing monetary facts never become zero.
public static class NativeEconomicSurface
{
    public static IEnumerable<Dictionary<string,string>> Grid(IReadOnlyDictionary<string,string[]> axes)
    {
        var dimensions=axes.OrderBy(x=>x.Key,StringComparer.Ordinal).ToArray();
        if(dimensions.Any(x=>string.IsNullOrWhiteSpace(x.Key)||x.Value.Length==0||
            x.Value.Distinct(StringComparer.Ordinal).Count()!=x.Value.Length))throw new ArgumentException("ECONOMIC_GRID_AXES");
        return Expand(0,new(StringComparer.Ordinal));
        IEnumerable<Dictionary<string,string>> Expand(int index,Dictionary<string,string> at)
        {
            if(index==dimensions.Length){yield return new(at,StringComparer.Ordinal);yield break;}
            foreach(var value in dimensions[index].Value)
            {
                at[dimensions[index].Key]=value;
                foreach(var row in Expand(index+1,at))yield return row;
            }
        }
    }
    public static string[] Pareto(NativeEconomicSurfacePoint[] points,IReadOnlyDictionary<string,bool> maximize,
        bool requireMandatoryGates=true)
    {
        if(maximize.Count==0||points.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=points.Length)
            throw new ArgumentException("ECONOMIC_PARETO_DOMAIN");
        var known=points.Where(p=>(!requireMandatoryGates||p.MandatoryRejections.Length==0)&&
            maximize.Keys.All(k=>p.Objectives.TryGetValue(k,out var v)&&v.HasValue)).ToArray();
        bool Dominates(NativeEconomicSurfacePoint a,NativeEconomicSurfacePoint b)
        {
            bool strict=false;
            foreach(var item in maximize)
            {
                decimal av=a.Objectives[item.Key]!.Value,bv=b.Objectives[item.Key]!.Value;
                if(item.Value?av<bv:av>bv)return false;
                strict|=av!=bv;
            }
            return strict;
        }
        return known.Where(b=>!known.Any(a=>a.Id!=b.Id&&Dominates(a,b))).Select(x=>x.Id)
            .OrderBy(x=>x,StringComparer.Ordinal).ToArray();
    }
    public static NativeEconomicInteraction Interaction(decimal? neither,decimal? first,decimal? second,decimal? both)
    {
        int present=new[]{neither,first,second,both}.Count(x=>x.HasValue);
        return new(present==4?both-first-second+neither:null,present,present==4);
    }
}
