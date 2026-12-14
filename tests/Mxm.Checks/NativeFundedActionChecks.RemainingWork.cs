using System.Text.Json;
using Mxm.Core;

internal static partial class NativeFundedActionChecks
{
    static void CheckIncrementalRemaining(string checkpoint,NativeFundedActionOffer offer,Ucp1Frame[] frames,
        IReadOnlyDictionary<string,NativeObservedContractTerms> contracts,
        NativeFundedActionResearch.RemainingBatch reference,Ucp1Frame[] seedFrames,Action<bool,string> check)
    {
        var initial=NativeFundedActionResearch.BeginRemainingWork(checkpoint,offer,frames,0,frames[^1].At+1,2,8);
        check(initial.Status=="PENDING_EXACT_CONTINUATION"&&initial.ContractAlternatives==3m&&
            initial.Chunks.Length==2&&initial.Chunks.All(c=>c.Checkpoints is null)&&initial.AdvancedFrames==0,
            "remaining generation conserves the complete inherited seed before executing any branch");
        foreach(int budget in new[]{1,2,20})
        {
            var state=initial;int calls=0;
            while(!state.Complete&&calls++<100)
            {
                long before=state.AdvancedFrames;
                state=NativeFundedActionResearch.AdvanceRemainingWork(state,frames,contracts,budget);
                check(state.AdvancedFrames-before<=budget,"branch frame budget bounds work without truncating the contract domain");
                state=JsonSerializer.Deserialize<NativeFundedActionResearch.RemainingWork>(JsonSerializer.Serialize(state))!;
            }
            check(state.Complete&&state.Status==reference.Status&&state.AvailableAt==reference.AvailableAt&&
                JsonSerializer.Serialize(state.Branches)==JsonSerializer.Serialize(reference.Branches),
                "serialized branch continuation preserves common maturity, all REDUCE/HOLD/CLOSE money, risk and event hashes");
            check(state.Chunks.All(c=>c.Flat)&&state.Chunks.Select(c=>c.LastIndex).Distinct().Count()==1&&
                state.Branches.Length==state.ContractAlternatives,
                "every branch is flat at the same clock before a matched economic label is available");
        }
        // New capture is opt-in and may not alter any settled money, clock or
        // order of the inherited counterfactuals. It must survive slice restore.
        var traced=NativeFundedActionResearch.BeginRemainingWork(checkpoint,offer,frames,0,frames[^1].At+1,2,8,true);
        for(int i=0;!traced.Complete&&i<100;i++)
            traced=JsonSerializer.Deserialize<NativeFundedActionResearch.RemainingWork>(JsonSerializer.Serialize(
                NativeFundedActionResearch.AdvanceRemainingWork(traced,frames,contracts,1)))!;
        check(traced.Complete&&traced.Status==reference.Status&&
            JsonSerializer.Serialize(traced.Branches)==JsonSerializer.Serialize(reference.Branches)&&
            traced.Chunks.All(c=>c.ObservedPath is {Length:>0}),"capturing native common-book samples does not change policy or settlement");
        foreach(var c in traced.Chunks)
        foreach(var volume in c.Volumes)
        {
            var samples=c.ObservedPath!.Where(x=>x.ResidualUnits==volume).ToArray();
            check(samples.Length>1&&samples.Zip(samples.Skip(1)).All(p=>p.First.At<p.Second.At)&&
                samples.All(x=>x.Book.OpenPositions==x.Held.Length&&x.Book.PendingIntents==x.Pending.Length&&
                    !x.ContinuousIntervalCertified&&!x.CurrentDecisionAuthorityTransferQualified),
                "common-book samples retain exact held and pending roster without continuous or transfer certification");
            check(samples.Skip(1).All(x=>x.IntraframeEventRosterObserved&&x.IntervalExposureSymbols is not null),
                "native interval roster observes ledger facts even in research-fork mode");
            foreach(var pair in samples.Zip(samples.Skip(1)))
                check(pair.First.Held.Select(x=>x.Symbol).Concat(pair.First.Pending.Select(x=>x.Symbol))
                    .Concat(pair.Second.Held.Select(x=>x.Symbol)).Concat(pair.Second.Pending.Select(x=>x.Symbol))
                    .Concat(pair.Second.NewSettlements.Select(x=>x.Symbol))
                    .All(symbol=>pair.Second.IntervalExposureSymbols!.Contains(symbol,StringComparer.Ordinal)),
                    "interval roster retains symbols settled before the final snapshot");
            check(samples[^1].Book.EventChainHash==traced.Branches.Single(x=>x.ResidualUnits==volume).EventChainHash,
                "sampled path terminates in the exact settled branch event chain");
        }
        var closedInsideMissingPath=new Ucp1Frame(frames[0].At,Array.Empty<Ucp1MarketFrame>());
        check(!NativeFundedActionResearch.RemainingIntervalSourcePathsKnown(new[]{offer.Symbol},closedInsideMissingPath)&&
            !NativeFundedActionResearch.RemainingIntervalSourcePathsKnown(Array.Empty<string>(),closedInsideMissingPath),
            "closed intraframe exposure with missing source and empty terminal roster never become complete by vacuous All");
        check(NativeFundedActionResearch.MissingRemainingIntervalPaths(new[]{offer.Symbol},Array.Empty<string>(),
            closedInsideMissingPath).SequenceEqual(new[]{offer.Symbol})&&
            NativeFundedActionResearch.MissingRemainingIntervalPaths(Array.Empty<string>(),Array.Empty<string>(),
            closedInsideMissingPath).Length==0&&
            NativeFundedActionResearch.MissingRemainingIntervalPaths(Array.Empty<string>(),new[]{offer.Symbol},
            closedInsideMissingPath).SequenceEqual(new[]{offer.Symbol}),
            "effective gap distinguishes closed intraframe exposure and terminal plans from a truly flat interval");
        // Exercise the same native fork with a later missing path and both
        // capture modes. No future branch or genuine market outcome asserted.
        var missingFrames=frames.ToArray();
        missingFrames[1]=new Ucp1Frame(frames[1].At,Array.Empty<Ucp1MarketFrame>());
        NativeFundedActionResearch.RemainingWork RunMissing(bool capture)
        {
            var work=NativeFundedActionResearch.BeginRemainingWork(checkpoint,offer,missingFrames,0,frames[^1].At+1,2,8,capture);
            for(int i=0;!work.Complete&&i<100;i++)
                work=NativeFundedActionResearch.AdvanceRemainingWork(work,missingFrames,contracts,1);
            return work;
        }
        var missingTrace=RunMissing(true);var missingPlain=RunMissing(false);
        check(missingTrace.Complete&&missingPlain.Complete&&missingTrace.Status==missingPlain.Status&&
            missingTrace.AdvancedFrames==missingPlain.AdvancedFrames&&
            JsonSerializer.Serialize(missingTrace.Branches)==JsonSerializer.Serialize(missingPlain.Branches)&&
            JsonSerializer.Serialize(missingTrace.Chunks.Select(x=>x.FirstGapWitness))==
                JsonSerializer.Serialize(missingPlain.Chunks.Select(x=>x.FirstGapWitness)),
            "capture flag cannot affect native feasibility or first gap witness");
        // Absolute oracle, not simply two mutually agreeing executions.
        foreach(var missingPathResult in new[]{missingTrace,missingPlain})
        {
            var witness=missingPathResult.Chunks[0].FirstGapWitness;
            check(missingPathResult.Complete&&missingPathResult.Status=="REMAINING_FORK_EARLY_PATH_UNSUPPORTED"&&
                missingPathResult.AvailableAt is null&&missingPathResult.Branches.Length==0&&missingPathResult.AdvancedFrames==2&&
                missingPathResult.Chunks[0].Gap&&!missingPathResult.Chunks[0].Risk&&witness is not null&&
                witness.At==frames[1].At&&witness.ResidualUnits==0m&&
                witness.IntervalExposureSymbols.Contains(offer.Symbol,StringComparer.Ordinal)&&
                witness.MissingIntegratedPaths.SequenceEqual(new[]{offer.Symbol}),
                "missing second frame refuses absolute fork label at first missing clock and exact residual");
        }
        // An already observed irreversible witness must not restore or advance
        // the domain again. Inject the sticky flags in a serialized synthetic
        // prefix with genuine native checkpoints; this is not broker evidence.
        var prefix=NativeFundedActionResearch.AdvanceRemainingWork(initial,frames,contracts,1);
        check(!prefix.Complete&&prefix.Chunks[0].Checkpoints is not null,
            "one valid chunk-frame produces a resumable prefix");
        foreach(bool breach in new[]{false,true})
        {
            var chunks=prefix.Chunks.ToArray();
            chunks[0]=chunks[0] with{Gap=true,Risk=breach};
            var witness=prefix with{Chunks=chunks};
            witness=JsonSerializer.Deserialize<NativeFundedActionResearch.RemainingWork>(JsonSerializer.Serialize(witness))!;
            var stopped=NativeFundedActionResearch.AdvanceRemainingWork(witness,frames,contracts,20);
            check(stopped.Complete&&stopped.Status==(breach?"REMAINING_FORK_EARLY_SAMPLED_RISK_BREACH":
                "REMAINING_FORK_EARLY_PATH_UNSUPPORTED")&&stopped.AvailableAt is null&&stopped.Branches.Length==0&&
                stopped.AdvancedFrames==witness.AdvancedFrames&&
                stopped.ContractAlternatives==witness.ContractAlternatives&&
                JsonSerializer.Serialize(stopped.Chunks)==JsonSerializer.Serialize(witness.Chunks),
                "irreversible observed evidence stops label-only work without erasing any volume, checkpoint, or risk witness");
            check(JsonSerializer.Serialize(NativeFundedActionResearch.AdvanceRemainingWork(stopped,frames,contracts,1))==
                JsonSerializer.Serialize(stopped),"terminal research refusals are idempotent");
        }
        var refused=NativeFundedActionResearch.BeginRemainingWork(checkpoint,offer,frames,0,frames[^1].At+1,2,2);
        check(refused.Complete&&refused.Status=="EXPLICIT_RESOURCE_LIMIT_FULL_VOLUME_DOMAIN_NOT_RUN"&&refused.Branches.Length==0,
            "uncomputed full-volume domains remain explicit refusals with no invented zero outcome");
        var censored=NativeFundedActionResearch.BeginRemainingWork(checkpoint,offer,frames,0,frames[1].At+1,2,8);
        for(int i=0;!censored.Complete&&i<100;i++)
            censored=NativeFundedActionResearch.AdvanceRemainingWork(censored,frames,contracts,1);
        check(censored.Status=="RIGHT_CENSORED"&&censored.AvailableAt is null&&censored.Branches.Length==0,
            "an interrupted horizon is not converted into an artificial exit or mature management label");

        long start=seedFrames[0].At-NativeIntegratedEconomicPolicy.ClockOffsetMs;
        long end=seedFrames[^1].At+NativeIntegratedLifecycle.IntervalMs-NativeIntegratedEconomicPolicy.ClockOffsetMs;
        foreach(string cost in new[]{"CENTRAL","ADVERSE"})
        {
            var whole=NativeFundedActionResearch.GenerateRemainingSeeds(seedFrames,start,end,cost,seedFrames.Length);
            var first=NativeFundedActionResearch.GenerateRemainingSeeds(seedFrames,start,end,cost,2);
            first=JsonSerializer.Deserialize<NativeFundedActionResearch.RemainingSeedSlice>(JsonSerializer.Serialize(first))!;
            var last=NativeFundedActionResearch.GenerateRemainingSeeds(seedFrames,start,end,cost,2,first);
            check(last.Complete&&last.PilotCheckpoint==whole.PilotCheckpoint&&last.HeldOfferAppearances==whole.HeldOfferAppearances&&
                last.ObservationClocks==whole.ObservationClocks&&last.PilotBook==whole.PilotBook&&
                JsonSerializer.Serialize(first.EventsInSlice.Concat(last.EventsInSlice))==JsonSerializer.Serialize(whole.EventsInSlice)&&
                JsonSerializer.Serialize(first.CurveInSlice.Concat(last.CurveInSlice))==JsonSerializer.Serialize(whole.CurveInSlice),
                "pilot slices carry one continuous EUR300 financial and causal state exactly in both cost scenarios");
            bool rejected=false;
            try{NativeFundedActionResearch.GenerateRemainingSeeds(seedFrames,start,end,cost,2,first with{NextFrameIndex=1});}
            catch(ArgumentException){rejected=true;}
            check(rejected,"a pilot checkpoint cannot skip or replay a previously processed financial clock");
        }
    }
}
