using System.Text;
using System.Text.Json;

// PR-5 / MAI-3 B4+B5 (code-only) adversarial witnesses. Lane provenance is
// classified per clock from actual tick records and coverage, never from file
// existence; no state is provider unavailability; the persisted gap Reason is
// never rewritten. Synthetic temporary files only; no broker collection.
internal static partial class IntegratedEconomicReplay
{
    public static int RunProtectionLaneProvenanceCheck()
    {
        string root=Path.Combine(Path.GetTempPath(),"mxm-lane-provenance-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        static void Require(bool ok,string name){if(!ok)throw new InvalidDataException(name);}
        void Lane(string symbol,bool bid,string lane,(long A,long B)[] ticks,(long A,long B)[] coverage)
        {
            string prefix=Path.Combine(root,GeneralSha(Encoding.UTF8.GetBytes(symbol))+(bid?"-bid-":"-ask-")+lane);
            using(var w=new BinaryWriter(File.Create(prefix+".ticks")))foreach(var t in ticks){w.Write(t.A);w.Write(t.B);}
            using(var w=new BinaryWriter(File.Create(prefix+".coverage")))foreach(var c in coverage){w.Write(c.A);w.Write(c.B);}
        }
        var tick=new[]{(1_000_000L,100_000L)};var cover=new[]{(1_000_000L,1_100_000L)};
        const long In=1_050_000L,Out=2_000_000L;
        const string Uncollected=EerProtectionTape.UncollectedLaneState,Empty=EerProtectionTape.EmptyLaneFileState,
            OutCov=EerProtectionTape.OutOfCoverageState,OneSide=EerProtectionTape.OneSideMissingState,
            Partial=EerProtectionTape.PartialUncollectedLaneState,Covered=EerProtectionTape.CollectedCoveredState;
        try
        {
            foreach(bool bid in new[]{true,false})
            {
                foreach(string lane in new[]{"full-session","eer1"})Lane("FULL",bid,lane,tick,cover);
                Lane("PARTIAL",bid,"eer1",tick,cover);                                   // JPN225-F shape: full-session never collected
                Lane("EMPTY",bid,"eer1",Array.Empty<(long,long)>(),Array.Empty<(long,long)>()); // files, zero records
                Lane("COVERAGE_ONLY",bid,"eer1",Array.Empty<(long,long)>(),cover);       // coverage spans, zero ticks
            }
            foreach(string lane in new[]{"full-session","eer1"})Lane("BID_ONLY",true,lane,tick,cover);
            using var tape=new EerProtectionTape(root);
            var never=tape.ProvenanceAt("NEVER_COLLECTED",In);
            Require(never.State==Uncollected&&never.Bid.State==Uncollected&&never.Ask.State==Uncollected&&
                never.Bid.UncollectedLanes.SequenceEqual(new[]{"full-session","eer1"})&&!never.ProviderUnavailabilityProven&&
                tape.QuoteAt("NEVER_COLLECTED",In) is null,"B4_NO_FILES_IS_UNCOLLECTED_LANE_NOT_PROVIDER_ABSENCE");
            var empty=tape.ProvenanceAt("EMPTY",In);
            Require(empty.State==Empty&&empty.Bid.SourceTicks==0&&empty.Bid.CollectedLanes.SequenceEqual(new[]{"eer1"}),"B4_EMPTY_LANE_FILE");
            var coverageOnly=tape.ProvenanceAt("COVERAGE_ONLY",In);
            Require(coverageOnly.State==Empty&&coverageOnly.Bid.CoverageSpans==1&&coverageOnly.Bid.CoveredAtClock&&
                tape.QuoteAt("COVERAGE_ONLY",In) is null,"B4_COVERAGE_ONLY_ZERO_TICKS_IS_EMPTY_NOT_PRESENT");
            Require(tape.ProvenanceAt("FULL",In).State==Covered&&tape.ProvenanceAt("FULL",Out).State==OutCov&&
                !tape.ProvenanceAt("FULL",Out).Bid.CoveredAtClock,"B4_SAME_SYMBOL_CLASSIFIED_PER_CLOCK_COVERED_VS_OUT_OF_COVERAGE");
            var partial=tape.ProvenanceAt("PARTIAL",In);
            Require(partial.State==Partial&&partial.Bid.UncollectedLanes.SequenceEqual(new[]{"full-session"})&&
                tape.ProvenanceAt("PARTIAL",Out).State==OutCov&&tape.QuoteAt("PARTIAL",1_000_000L) is not null,"B4_PARTIAL_UNCOLLECTED_LANE");
            var bidOnly=tape.ProvenanceAt("BID_ONLY",In);
            Require(bidOnly.State==OneSide&&bidOnly.Bid.State==Covered&&bidOnly.Ask.State==Uncollected,"B4_ONE_SIDE_MISSING");
            Require(tape.ProvenanceAt("BID_ONLY",Out).State==Uncollected,"B4_BOTH_UNCOVERED_TAKES_MOST_SEVERE_SIDE");
            // Cache invalidation: files collected after the first query are seen only after an explicit refresh.
            Require(tape.ProvenanceAt("LATE",In).State==Uncollected,"B4_LATE_BEFORE_COLLECTION");
            foreach(bool bid in new[]{true,false})foreach(string lane in new[]{"full-session","eer1"})Lane("LATE",bid,lane,tick,cover);
            Require(tape.ProvenanceAt("LATE",In).State==Uncollected,"B4_LATE_CACHED_UNTIL_INVALIDATED");
            tape.InvalidateLanes("LATE");
            Require(tape.ProvenanceAt("LATE",In).State==Covered&&tape.QuoteAt("LATE",1_000_000L) is not null,"B4_LATE_REFRESHED_AFTER_INVALIDATION");
            // Gap report rows: no row may claim all-files-present; non-tape reasons are not tape-classified.
            var gaps=new List<(string Symbol,long At,string Reason)>
            {
                ("EMPTY",In,EerEvidence.HoldingGapReason(false,"NO_EXECUTABLE_FRAME_AND_NOT_VERIFIED_CLOSED")),
                ("COVERAGE_ONLY",In,EerEvidence.HoldingGapReason(false,"MISSING_CLOSED_BID_WITNESS")),
                ("FULL",Out,EerEvidence.HoldingGapReason(true,"NO_EXECUTABLE_FRAME_AND_NOT_VERIFIED_CLOSED")),
                ("FULL",In,EerEvidence.HoldingGapReason(false,"MISSING_CLOSED_ASK_WITNESS")),
                ("NEVER_COLLECTED",In,EerEvidence.HoldingGapReason(false,"NO_EXECUTABLE_FRAME_AND_NOT_VERIFIED_CLOSED")),
                ("NEVER_COLLECTED",In,EerEvidence.HoldingGapReason(false,"MISSING_QUOTE_CONVERSION:USD")),
                ("NEVER_COLLECTED",Out,EerEvidence.HoldingGapReason(true,"MISSING_QUOTE_CONVERSION:USD")),
                ("BID_ONLY",In,EerEvidence.HoldingGapReason(false,"MISSING_CLOSED_ASK_WITNESS")),
            };
            var rows=EerEvidence.HoldingValuationLaneProvenanceRows(tape,gaps);
            string State(string s,long at,string r)=>rows.Single(x=>x.Symbol==s&&x.At==at&&x.Reason==r).LaneProvenanceState;
            Require(rows.Length==gaps.Count&&rows.All(x=>x.LaneProvenanceState!="ALL_LANE_FILES_PRESENT"),"B4_NO_ALL_LANE_FILES_PRESENT_ROW");
            Require(State("EMPTY",In,"NO_EXECUTABLE_FRAME_AND_NOT_VERIFIED_CLOSED")==Empty&&
                State("COVERAGE_ONLY",In,"MISSING_CLOSED_BID_WITNESS")==Empty&&
                State("FULL",Out,"BETWEEN_DECISIONS/NO_EXECUTABLE_FRAME_AND_NOT_VERIFIED_CLOSED")==OutCov&&
                State("FULL",In,"MISSING_CLOSED_ASK_WITNESS")==Covered&&
                State("NEVER_COLLECTED",In,"NO_EXECUTABLE_FRAME_AND_NOT_VERIFIED_CLOSED")==Uncollected&&
                State("NEVER_COLLECTED",In,"MISSING_QUOTE_CONVERSION:USD")==EerEvidence.ConversionRouteNotClassifiedState&&
                State("BID_ONLY",In,"MISSING_CLOSED_ASK_WITNESS")==OneSide,"B4_GAP_ROWS_CLASSIFIED_PER_CLOCK");
            Require(EerEvidence.HoldingValuationLaneProvenanceRows(null,gaps).Where(x=>x.Reason.Contains("WITNESS")||x.Reason.Contains("FRAME"))
                .All(x=>x.LaneProvenanceState==EerEvidence.NoValuationTapeState),"B4_NO_TAPE_BOUND_IS_EXPLICIT");
            // MAI-4 B4: MISSING_QUOTE_CONVERSION:* is tape-related (route symbol tape).
            var routes=new Dictionary<string,EerHop[]>(StringComparer.Ordinal){["USD"]=new[]{new EerHop("EURUSD","EUR","USD")}};
            foreach(bool bid in new[]{true,false})foreach(string lane in new[]{"full-session","eer1"})Lane("EURUSD",bid,lane,tick,cover);
            var convGaps=new List<(string Symbol,long At,string Reason)>
            {
                ("JPN225",In,EerEvidence.HoldingGapReason(false,"MISSING_QUOTE_CONVERSION:USD")),
                ("JPN225",Out,EerEvidence.HoldingGapReason(true,"MISSING_QUOTE_CONVERSION:USD")),
                ("JPN225",In,EerEvidence.HoldingGapReason(false,"MISSING_QUOTE_CONVERSION:JPY")),
                ("JPN225",In,EerEvidence.HoldingGapReason(false,"MISSING_MARGIN")),
            };
            const string NotApplicable=EerEvidence.NotTapeRelatedState,NotClassified=EerEvidence.ConversionRouteNotClassifiedState;
            var noRoute=EerEvidence.HoldingValuationLaneProvenanceRows(tape,convGaps);
            var withRoute=EerEvidence.HoldingValuationLaneProvenanceRows(tape,convGaps,routes);
            var conv=convGaps.Where(g=>g.Reason.Contains("MISSING_QUOTE_CONVERSION")).ToArray();
            Require(conv.All(g=>noRoute.Single(r=>r.Symbol==g.Symbol&&r.At==g.At&&r.Reason==g.Reason).LaneProvenanceState==NotClassified),
                "MAI4_B4_CONVERSION_WITHOUT_RESOLVABLE_ROUTE_IS_CONVERSION_ROUTE_LANES_NOT_CLASSIFIED");
            string RS(long at,string r)=>withRoute.Single(x=>x.At==at&&x.Reason==r).LaneProvenanceState;
            Require(RS(In,"MISSING_QUOTE_CONVERSION:USD")==Covered&&RS(Out,"BETWEEN_DECISIONS/MISSING_QUOTE_CONVERSION:USD")==OutCov&&
                RS(In,"MISSING_QUOTE_CONVERSION:JPY")==NotClassified&&RS(In,"MISSING_MARGIN")==NotApplicable,
                "MAI4_B4_CONVERSION_ROUTE_SYMBOL_LANES_CLASSIFIED_PER_CLOCK");
            tape.InvalidateLanes("EURUSD");
            foreach(string suffix in new[]{"-bid-full-session","-bid-eer1","-ask-full-session","-ask-eer1"})
                foreach(string ext in new[]{".ticks",".coverage"})File.Delete(Path.Combine(root,GeneralSha(Encoding.UTF8.GetBytes("EURUSD"))+suffix+ext));
            var routeUncollected=EerEvidence.HoldingValuationLaneProvenanceRows(tape,convGaps,routes);
            Require(routeUncollected.Where(x=>x.Reason.Contains("MISSING_QUOTE_CONVERSION:USD")).All(x=>x.LaneProvenanceState==Uncollected),
                "MAI4_B4_UNCOLLECTED_ROUTE_SYMBOL_IS_REPORTED_UNCOLLECTED_LANE");
            Require(noRoute.Concat(withRoute).Concat(routeUncollected).Concat(rows).Where(x=>x.Reason.Contains("MISSING_QUOTE_CONVERSION"))
                .All(x=>x.LaneProvenanceState!=NotApplicable)&&
                EerEvidence.HoldingValuationLaneProvenanceRows(null,convGaps,routes).Where(x=>x.Reason.Contains("MISSING_QUOTE_CONVERSION"))
                .All(x=>x.LaneProvenanceState==NotClassified),
                "MAI4_B4_MISSING_QUOTE_CONVERSION_NEVER_NOT_APPLICABLE_REASON_NOT_PROTECTION_TAPE");
            Console.WriteLine("MXM_CONVERSION_ROUTE_PROVENANCE="+JsonSerializer.Serialize(routeUncollected.Select(x=>new{x.Symbol,x.At,x.Reason,x.LaneProvenanceState})));
            // B5: persisted Reason is the legacy vocabulary byte for byte, even for an uncollected symbol.
            Require(gaps.All(g=>rows.Any(r=>r.Reason==g.Reason))&&rows.All(r=>!r.Reason.Contains(Uncollected)),"B5_PROVENANCE_ROWS_CARRY_UNCHANGED_REASON");
            Require(EerEvidence.HoldingGapReason(false,"MISSING_QUOTE_CONVERSION:USD")=="MISSING_QUOTE_CONVERSION:USD"&&
                EerEvidence.HoldingGapReason(true,"MISSING_QUOTE_CONVERSION:USD")=="BETWEEN_DECISIONS/MISSING_QUOTE_CONVERSION:USD"&&
                EerEvidence.HoldingGapReason(false,"NO_EXECUTABLE_FRAME_AND_NOT_VERIFIED_CLOSED")=="NO_EXECUTABLE_FRAME_AND_NOT_VERIFIED_CLOSED",
                "B5_GAP_REASON_FORMULA_IS_PRE_PR5");
            string report=JsonSerializer.Serialize(EerEvidence.HoldingValuationGapReport(gaps.Concat(convGaps)));
            Console.WriteLine("MXM_GAP_REASON_COMPAT_ROWS="+report);
            using(var doc=JsonDocument.Parse(report))
            {
                var reasons=doc.RootElement.EnumerateArray().Select(x=>x.GetProperty("Reason").GetString()!).ToArray();
                // owner_common_valuation_recovery.py:33 startswith, owner_ordinal_readback_repair.py:124 ==,
                // reusable_valuation_evidence.py:30 (source,Symbol,at,Reason) keys.
                Require(reasons.Count(r=>r.StartsWith("MISSING_QUOTE_CONVERSION:USD",StringComparison.Ordinal))==2&&
                    reasons.Count(r=>r=="MISSING_QUOTE_CONVERSION:USD")==2&&reasons.Contains("BETWEEN_DECISIONS/MISSING_QUOTE_CONVERSION:USD")&&reasons.All(r=>!r.StartsWith(Uncollected,StringComparison.Ordinal)),
                    "B5_DOWNSTREAM_PYTHON_PREDICATES_HOLD");
            }
            Console.WriteLine("MXM_PROTECTION_LANE_PROVENANCE_MAI3_B4_PER_CLOCK_B5_REASON_UNCHANGED_PASS");
            return 0;
        }
        finally{Directory.Delete(root,true);}
    }
}
