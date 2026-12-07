using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

public sealed record NativeExecutableClockObservation(long At,bool FreshBidAskSupported);
public sealed class NativeCausalExecutabilityProfile
{
    const long Week=604800000L;
    readonly long cadence;
    readonly Dictionary<long,NativeExecutableClockObservation[]> phases;
    readonly string symbol,sourceIdentity;
    public NativeCausalExecutabilityProfile(string symbol,long cadenceMs,
        IEnumerable<NativeExecutableClockObservation> observations,string sourceIdentity)
    {
        if(cadenceMs<=0||Week%cadenceMs!=0||string.IsNullOrWhiteSpace(symbol)||string.IsNullOrWhiteSpace(sourceIdentity))
            throw new ArgumentException("EXECUTABILITY_PROFILE_IDENTITY");
        this.symbol=symbol;cadence=cadenceMs;this.sourceIdentity=sourceIdentity;
        var rows=observations.OrderBy(x=>x.At).ToArray();
        if(rows.Any(x=>x.At<=0)||rows.GroupBy(x=>x.At).Any(g=>g.Count()!=1))throw new ArgumentException("EXECUTABILITY_CLOCK_DUPLICATE");
        phases=rows.GroupBy(x=>(x.At%Week)/cadence).ToDictionary(g=>g.Key,g=>g.ToArray());
    }
    public NativeExecutabilityEvidence At(long decisionAt,long commitmentUntil,bool freshNow)
    {
        if(commitmentUntil<=decisionAt)throw new ArgumentException("EXECUTABILITY_COMMITMENT_CLOCK");
        long? interruption=null;long latest=0;int repeated=0;bool complete=true;
        // Only earlier observations of the same recurring grid phase are read.
        // Missing raw support is labeled support loss, never a proven holiday.
        for(long future=decisionAt+cadence;future<=commitmentUntil+2*cadence;future+=cadence)
        {
            var past=(phases.GetValueOrDefault((future%Week)/cadence)??Array.Empty<NativeExecutableClockObservation>())
                .Where(x=>x.At<decisionAt).TakeLast(2).ToArray();
            if(past.Length!=2){complete=false;continue;}
            latest=Math.Max(latest,past[^1].At);
            if(past.All(x=>!x.FreshBidAskSupported)){interruption=future;repeated=2;break;}
        }
        // A far boundary expresses no anticipated break inside this action's
        // evaluated horizon. It is not proof of continuous future executability.
        long close=interruption??checked(commitmentUntil+3*cadence);
        return new(symbol,latest==0?decisionAt:latest,decisionAt,freshNow,close,cadence,cadence,
            sourceIdentity+"/PAST_SUPPORT/"+repeated,false,complete){EvidenceKind="CAUSAL_OBSERVED_SUPPORT_MODEL"};
    }
}
