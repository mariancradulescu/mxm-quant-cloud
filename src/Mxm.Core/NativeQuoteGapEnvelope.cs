namespace Mxm.Core;

// Preserve both continuously covered quote changes and all observed jumps.
public readonly record struct NativeQuoteGapEnvelope(decimal AllObservedMaximum,decimal FreshCoveredMaximum,
    decimal DiscontinuousMaximum,long FreshCoveredPairs,long DiscontinuousPairs)
{
    public NativeQuoteGapEnvelope Observe(decimal previous,decimal current,long previousAt,long at,long freshnessMs,bool intervalCovered)
    {
        if(previous<=0||current<=0||previousAt<0||at<previousAt||freshnessMs<=0)
            throw new System.ArgumentException("QUOTE_GAP_OPERANDS");
        decimal gap=System.Math.Abs(current-previous);
        bool fresh=at>previousAt&&at-previousAt<=freshnessMs&&intervalCovered;
        return new(System.Math.Max(AllObservedMaximum,gap),
            fresh?System.Math.Max(FreshCoveredMaximum,gap):FreshCoveredMaximum,
            fresh?DiscontinuousMaximum:System.Math.Max(DiscontinuousMaximum,gap),
            FreshCoveredPairs+(fresh?1:0),DiscontinuousPairs+(fresh?0:1));
    }
    public (decimal Trigger,decimal Reserve) Geometry(decimal liquidationSide,int side,decimal structuralDistance)
    {
        if(liquidationSide<=0||side is not (1 or -1)||structuralDistance<0||
           AllObservedMaximum<0||FreshCoveredMaximum<0||DiscontinuousMaximum<0||
           AllObservedMaximum!=System.Math.Max(FreshCoveredMaximum,DiscontinuousMaximum))
            throw new System.ArgumentException("QUOTE_GAP_GEOMETRY");
        // Preserve the original stress reserve. Absence of fresh evidence
        // does not justify tightening the structural trigger.
        decimal triggerGap=FreshCoveredPairs>0?FreshCoveredMaximum:AllObservedMaximum;
        return (liquidationSide-side*(structuralDistance+2*triggerGap),
                liquidationSide-side*(structuralDistance+2*AllObservedMaximum));
    }
}
