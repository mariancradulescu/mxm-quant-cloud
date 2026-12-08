using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// Exact dated volume/margin witnesses, not interpolation or a broker margin
// quote for the future. Unknown sizes never acquire support by linear scaling.
public sealed record NativeAdaptiveVolumeWitness(decimal Units,int Side,decimal ObservedMarginEur,
    decimal ConservativeMarginEur,long KnownAt,string EvidenceIdentity)
{
    public bool HistoricalMarginCertified=>false;
}
public static class NativeAdaptiveVolumeDomain
{
    public static NativeAdaptiveVolumeWitness[] Enumerate(NativeObservedContractTerms contract,
        IEnumerable<NativeObservedVolume> observations,LedgerQuote mark,int side,string evidenceIdentity)
    {
        if(mark.Symbol!=contract.Symbol||mark.At<contract.ObservedAtUtcMs||side is not (1 or -1)||
            mark.MarginPerUnit<=0m||string.IsNullOrWhiteSpace(evidenceIdentity))return Array.Empty<NativeAdaptiveVolumeWitness>();
        var result=new List<NativeAdaptiveVolumeWitness>();
        foreach(var group in observations.GroupBy(x=>x.Units).OrderBy(g=>g.Key))
        {
            // Duplicate or contradictory margin observations are not extra evidence.
            if(group.Count()!=1)continue;
            var x=group.Single();
            try{NativeBrokerContractCosts.Validate(contract,x.Units);}catch(ArgumentException){continue;}
            decimal margin=side>0?x.BuyMargin:x.SellMargin;
            if(margin<=0m)continue;
            decimal envelope=mark.MarginPerUnit*x.Units;
            if(envelope+0.000000000001m<margin)continue;
            result.Add(new(x.Units,side,margin,Math.Max(envelope,margin),contract.ObservedAtUtcMs,evidenceIdentity));
        }
        return result.ToArray();
    }
    public static NativeAdaptiveVolumeWitness? Find(NativeObservedContractTerms contract,
        IEnumerable<NativeObservedVolume> observations,LedgerQuote mark,int side,decimal units,string identity)
        =>Enumerate(contract,observations,mark,side,identity).SingleOrDefault(x=>x.Units==units);
}
