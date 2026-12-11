using Mxm.Core;
internal static class NativePartialPriceComponentsChecks
{
    internal static void Run(Action<bool,string> check)
    {
        long h=NativePartialPricePanel.Hour;
        var bars=Enumerable.Range(1,110).Where(i=>i!=106).Select(i=>new NativeClosedMarketBar(i*h,(i+1)*h,100m+i,102m+i,99m+i,101m+i,100+i)).ToArray();
        var panel=new NativePartialPricePanel(new[]{new NativeSourceSeries("X","A",bars)});
        var state=panel.State("X",106*h,106*h+1)!;
        check(NativePartialPriceModel.Supports(state,3)&&!NativePartialPriceModel.Supports(state,7),
            "local state remains supported with no relational panel");
        var label=panel.Label(state,2,108*h);
        check(label.Endpoint.HasValue&&label.Favorable is null&&label.Adverse is null&&label.ObservedBarExtremaOrder is null,
            "exact endpoint retained when intervening path bar is missing");
        var rows=Enumerable.Range(1,40).Select(i=>
        {
            long origin=i*3*h;decimal value=i%2==0?1m:-1m;
            var s=new NativePartialPriceState("T",origin,100m,1m,new decimal?[]{value,0m,0m,0m,0m,null,null,null,null});
            return new NativePartialPriceRow(s,new(origin,origin+h,value,i%3==0?null:value>0m?4m:1m,
                i%3==0?null:value>0m?1m:4m,null));
        }).ToArray();
        var target=new NativePartialPriceState("T",130*h,100m,1m,new decimal?[]{1m,0m,0m,0m,0m,null,null,null,null});
        var ep=NativePartialPriceModel.Estimate(rows,target,130*h+1,NativePriceComponent.Endpoint,3,3);
        var up=NativePartialPriceModel.Estimate(rows,target,130*h+1,NativePriceComponent.Favorable,3,3);
        var down=NativePartialPriceModel.Estimate(rows,target,130*h+1,NativePriceComponent.Adverse,3,3);
        check(ep is {Samples:40,EndpointWithoutPathSamples:13}&&up is {Samples:27}&&down is {Samples:27}&&up.Mean>down.Mean,
            "target-specific training populations and conditional excursion values differ without imputation");
        var baseUp=NativePartialPriceModel.Estimate(rows,target,130*h+1,NativePriceComponent.Favorable,-1,3);
        check(baseUp is not null&&up!.Mean!=baseUp.Mean,"conditional excursion forecast differs from matched unconditional baseline");
        var future=rows.Append(new NativePartialPriceRow(target with {Origin=129*h},new(129*h,130*h+1,999m,999m,999m,null))).ToArray();
        check(NativePartialPriceModel.Estimate(future,target,130*h+1,NativePriceComponent.Endpoint,3,3)==ep,
            "equal-clock future label cannot influence a forecast");
        // More than 72 recent rows cannot starve the older compatible mature
        // labels. Both missing features and target labels are independent causes.
        var eligible=Enumerable.Range(1,80).Select(i=>{
            long o=i*3*h;
            var t=target with {Origin=o};
            return new NativePartialPriceRow(t,new(o,o+h,1m,2m,3m,null));
        }).ToArray();
        var incompatible=Enumerable.Range(241,80).Select(i=>{
            long o=i*h;
            var t=target with {Origin=o,Features=new decimal?[]{1m,null,null,0m,0m,null,null,null,null}};
            return new NativePartialPriceRow(t,new(o,o+h,999m,999m,999m,null));
        }).ToArray();
        var missing=Enumerable.Range(321,80).Select(i=>{
            long o=i*h;
            return new NativePartialPriceRow(target with {Origin=o},new(o,o+h,999m,null,null,null));
        }).ToArray();
        var now=target with {Origin=500*h};long decision=now.Origin+1;
        var futureRow=new NativePartialPriceRow(target with {Origin=499*h},new(499*h,decision,999m,999m,999m,null));
        var wrongSymbol=new NativePartialPriceRow(target with {Origin=498*h,Symbol="OTHER"},new(498*h,499*h,999m,999m,999m,null));
        var all=eligible.Concat(incompatible).Concat(missing).Append(futureRow).Append(wrongSymbol).Reverse().ToArray();
        var corrected=NativePartialPriceModel.Estimate(all,now,decision,NativePriceComponent.Favorable,3,3);
        var matched=NativePartialPriceModel.Estimate(all,now,decision,NativePriceComponent.Favorable,-1,3);
        var historical=NativePartialPriceModel.Estimate(all,now,decision,NativePriceComponent.Favorable,3,3,
            NativePartialHistorySelection.HistoricalRaw72);
        check(corrected is {Samples:72}&&corrected.LatestAvailableAt==241*h,
            "compatible selection restores 72 eligible mature observations");
        check(corrected is not null&&Math.Abs(corrected.Mean-2m)<.000000000000000000000001m&&
            corrected==NativePartialPriceModel.Estimate(eligible,now,decision,NativePriceComponent.Favorable,3,3),
            "incompatible and future observations cannot change the eligible distribution");
        check(matched is {Samples:72}&&Math.Abs(matched.Mean-2m)<.000000000000000000000001m&&
            matched.LatestAvailableAt==corrected!.LatestAvailableAt&&historical is null,
            "matched prior and contextual support preserved; historical raw-window reference explicitly retained");
        bool duplicateRejected=false;
        try{NativePartialPriceModel.Estimate(all.Append(eligible[0]),now,decision,NativePriceComponent.Favorable,3,3);}
        catch(ArgumentException){duplicateRejected=true;}
        check(duplicateRejected,"duplicate eligible origin before cap rejected");
        // Independent formula witnesses: no volume denominator is needed for
        // range; no historical price range is needed for relative tick count.
        NativeClosedMarketBar Flat(int i,long volume)=>new(i*h,(i+1)*h,100m,100m,100m,100m,volume);
        var noVolume=Enumerable.Range(1,8).Select(i=>new NativeClosedMarketBar(i*h,(i+1)*h,
            100m,i==8?105m:102m,99m,i==8?104m:101m,0)).ToArray();
        var noRange=Enumerable.Range(1,8).Select(i=>i==8?
            new NativeClosedMarketBar(i*h,(i+1)*h,100m,105m,99m,104m,100):Flat(i,100)).ToArray();
        NativePartialPriceState State(NativeClosedMarketBar[] source,
            NativePriceFeatureAvailability policy=NativePriceFeatureAvailability.IndependentV2)
            =>new NativePartialPricePanel(new[]{new NativeSourceSeries("X","A",source)},policy).State("X",9*h,9*h+1)!;
        var zeroVolume=State(noVolume);var zeroRange=State(noRange);
        check(zeroVolume.Features[3] is null&&zeroVolume.Features[4]==1m&&
            State(noVolume,NativePriceFeatureAvailability.HistoricalCoupledV1).Features[4] is null,
            "six-over-three relative range survives unknown relative volume without imputing volume");
        check(zeroRange.Features[3]==0m&&zeroRange.Features[4] is null,
            "relative tick count survives zero historical range without imputing range");
        var positiveVolume=noVolume.Select(b=>b with{TickVolume=100}).ToArray();
        check(state.Features.SequenceEqual(new NativePartialPricePanel(new[]{new NativeSourceSeries("X","A",bars)},
            NativePriceFeatureAvailability.HistoricalCoupledV1).State("X",106*h,106*h+1)!.Features),
            "complete inputs preserve all historical feature values exactly");
        var missingOldest=State(positiveVolume.Skip(1).ToArray());
        check(missingOldest.Features[1].HasValue&&missingOldest.Features[2] is null&&
            missingOldest.Features[3]==0m&&missingOldest.Features[4] is null,
            "four-hour movement and six-bar activity use their own lookbacks");
        var ownPeers=new NativePartialPricePanel(new[]{new NativeSourceSeries("X","A",positiveVolume),
            new NativeSourceSeries("Y","A",positiveVolume),new NativeSourceSeries("Z","A",positiveVolume)}).State("X",9*h,9*h+1)!;
        var otherPeers=new NativePartialPricePanel(new[]{new NativeSourceSeries("X","A",positiveVolume),
            new NativeSourceSeries("Y","B",positiveVolume),new NativeSourceSeries("Z","C",positiveVolume)}).State("X",9*h,9*h+1)!;
        var independent=NativeIndependentPriceModel.Estimate(rows,target,130*h+1,NativePriceComponent.Endpoint,31,31,72,16,3);
        check(independent is not null&&ep is not null&&independent.Samples==ep.Samples&&
            independent.Mean==ep.Mean&&independent.PositiveProbability==ep.PositiveProbability&&
            independent.Lower==ep.Lower&&independent.Upper==ep.Upper,
            "independent column semantics preserve the original numeric method on identical support");
        check(NativeIndependentPriceModel.Supports(missingOldest,3)&&!NativePartialPriceModel.Supports(missingOldest,1),
            "one recovered column is usable without its unavailable paired column");
        var splitRows=rows.Select(r=>r with{State=r.State with{Features=new decimal?[]{0m,r.Label.Endpoint,null,null,null,null,null,null,null}}}).ToArray();
        var splitTarget=target with{Features=new decimal?[]{0m,1m,null,null,null,null,null,null,null}};
        var splitBase=NativeIndependentPriceModel.Estimate(splitRows,splitTarget,130*h+1,NativePriceComponent.Endpoint,1,3,72,16,3);
        var splitCandidate=NativeIndependentPriceModel.Estimate(splitRows,splitTarget,130*h+1,NativePriceComponent.Endpoint,3,3,72,16,3);
        check(splitBase is not null&&splitCandidate is not null&&splitBase.Samples==splitCandidate.Samples&&
            splitCandidate.Mean>splitBase.Mean,"independent feature affects matched conditional distribution without filling missing features");
        var equalClock=new NativePartialPriceRow(splitTarget with{Origin=129*h},new(129*h,130*h+1,999m,999m,999m,null));
        check(splitCandidate==NativeIndependentPriceModel.Estimate(splitRows.Append(equalClock),splitTarget,130*h+1,
            NativePriceComponent.Endpoint,3,3,72,16,3),"new independent feature estimator rejects equal-clock immature label");
        check(ownPeers.Features[5].HasValue&&ownPeers.Features[6] is null&&
            otherPeers.Features[5] is null&&otherPeers.Features[6].HasValue,
            "within-class and between-class peer blocks have independent observed support");
    }
}
