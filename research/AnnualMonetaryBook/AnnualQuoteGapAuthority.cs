using Mxm.Core;
internal static partial class Program
{
    // This witness collector is enabled only in the new observer. It never
    // feeds the geometry, risk budget, volume gate or decision selection.
    sealed record GapAuthorityWitness(long PriorAt,long At,decimal PriorPrice,decimal Price,
        long PriorOppositeAt,decimal? PriorOpposite,long OppositeAt,decimal? Opposite,bool IntervalCovered,
        string Classification,int QuoteSide)
    {
        public decimal Absolute=>Math.Abs(Price-PriorPrice);
        public decimal Adverse=>QuoteSide==0?Math.Max(0m,PriorPrice-Price):Math.Max(0m,Price-PriorPrice);
        public decimal Favorable=>Absolute-Adverse;
        public string OppositeEvidence
        {
            get
            {
                if(PriorOpposite is not decimal a||Opposite is not decimal b||PriorOppositeAt<0||OppositeAt<0||
                    PriorAt-PriorOppositeAt<0||PriorAt-PriorOppositeAt>Age||At-OppositeAt<0||At-OppositeAt>Age)
                    return "OPPOSITE_FRESHNESS_UNAVAILABLE";
                if(QuoteSide==0?(PriorPrice>a||Price>b):(PriorPrice<a||Price<b))return "CROSSED_ENDPOINT_PREFIX";
                int move=Math.Sign(Price-PriorPrice),other=Math.Sign(b-a);
                return other==0?"OPPOSITE_UNCHANGED":move==other?"SAME_DIRECTION_PREFIX":"OPPOSITE_DIRECTION_PREFIX";
            }
        }
        public decimal? PrefixSpreadChange=>OppositeEvidence is "OPPOSITE_FRESHNESS_UNAVAILABLE" or "CROSSED_ENDPOINT_PREFIX"?null:
            QuoteSide==0?(Opposite!.Value-Price)-(PriorOpposite!.Value-PriorPrice):
            (Price-Opposite!.Value)-(PriorPrice-PriorOpposite!.Value);
    }
    sealed class GapAuthorityBucket
    {
        public long Pairs;
        public GapAuthorityWitness? Absolute,Adverse,Favorable;
        public void Add(long priorAt,long at,decimal previous,decimal current,long priorOppositeAt,decimal? priorOpposite,
            Point opposite,bool covered,string classification,int side)
        {
            Pairs++;
            decimal delta=Math.Abs(current-previous),adverse=side==0?Math.Max(0m,previous-current):Math.Max(0m,current-previous);
            decimal favorable=delta-adverse;
            bool a=Absolute is null||delta>Absolute.Absolute,b=Adverse is null||adverse>Adverse.Adverse,
                c=Favorable is null||favorable>Favorable.Favorable;
            if(!(a||b||c))return;
            var witness=new GapAuthorityWitness(priorAt,at,previous,current,priorOppositeAt,priorOpposite,
                opposite.At,opposite.Value,covered,classification,side);
            if(a)Absolute=witness;if(b)Adverse=witness;if(c)Favorable=witness;
        }
    }
    sealed class GapAuthoritySide
    {
        public long PriorOppositeAt=-1;public decimal? PriorOpposite;
        public readonly GapAuthorityBucket[] Buckets=Enumerable.Range(0,5).Select(_=>new GapAuthorityBucket()).ToArray();
    }
    sealed partial class EnvironmentData
    {
        GapAuthoritySide[]? gapAuthority;
        static readonly string[] GapAuthorityClasses={"FRESH_COVERED","SAME_CLOCK","FRESH_UNCOVERED","STALE_COVERED","STALE_UNCOVERED"};
        void RecordGapAuthority(Tick t,Point prior,decimal? next,bool fresh)
        {
            gapAuthority??=Enumerable.Range(0,M.Symbols.Length*2).Select(_=>new GapAuthoritySide()).ToArray();
            string symbol=M.Symbols[t.Symbol];int side=t.Side;var state=gapAuthority[2*t.Symbol+side];var opposite=Points[symbol][1-side];
            if(prior.Value is decimal a&&next is decimal b)
            {
                long elapsed=t.At-prior.At;Check(elapsed>=0,"GAP_AUTHORITY_CLOCK_ORDER");
                bool covered=fresh||elapsed>Age&&CoveredPair(symbol,side,prior.At,t.At);
                int type=fresh?0:elapsed==0?1:elapsed<=Age?2:covered?3:4;
                state.Buckets[type].Add(prior.At,t.At,a,b,state.PriorOppositeAt,state.PriorOpposite,opposite,covered,GapAuthorityClasses[type],side);
            }
            state.PriorOppositeAt=opposite.At;state.PriorOpposite=opposite.Value;
        }
        public void WriteGapAuthority(string work,string output)
        {
            var states=gapAuthority??throw new InvalidDataException("GAP_AUTHORITY_EMPTY");
            var summary=new List<object>();var exact=new List<object>();
            for(int i=0;i<M.Symbols.Length;i++)
            {
                string symbol=M.Symbols[i];var envelope=ClassifiedGaps.GetValueOrDefault(symbol);
                var sides=new[]{states[2*i],states[2*i+1]};
                long fresh=sides.Sum(s=>s.Buckets[0].Pairs),discontinuous=sides.Sum(s=>s.Buckets.Skip(1).Sum(b=>b.Pairs));
                decimal absolute=sides.SelectMany(s=>s.Buckets).Max(b=>b.Absolute?.Absolute??0m);
                decimal freshMaximum=sides.Max(s=>s.Buckets[0].Absolute?.Absolute??0m);
                decimal discontinuousMaximum=sides.SelectMany(s=>s.Buckets.Skip(1)).Max(b=>b.Absolute?.Absolute??0m);
                Check(fresh==envelope.FreshCoveredPairs&&discontinuous==envelope.DiscontinuousPairs&&
                    absolute==envelope.AllObservedMaximum&&freshMaximum==envelope.FreshCoveredMaximum&&
                    discontinuousMaximum==envelope.DiscontinuousMaximum&&absolute==Gap.GetValueOrDefault(symbol),"GAP_AUTHORITY_ORIGINAL_ENVELOPE_PARITY");
                for(int side=0;side<2;side++)
                {
                    var buckets=sides[side].Buckets;
                    var worst=buckets.Select(b=>b.Adverse).OfType<GapAuthorityWitness>().OrderByDescending(x=>x.Adverse).ThenBy(x=>x.At).FirstOrDefault();
                    summary.Add(new{Symbol=symbol,QuoteSide=side==0?"BID":"ASK",AdverseDirection=side==0?"DOWN":"UP",
                        Pairs=buckets.Sum(b=>b.Pairs),Fresh=buckets[0].Pairs,Discontinuous=buckets.Skip(1).Sum(b=>b.Pairs),
                        ObservedAdverseToCommonAbsoluteMaximum=absolute>0m&&worst is not null?(decimal?)(worst.Adverse/absolute):null,
                        AdverseMaximumClass=worst?.Classification,AdverseMaximumOppositeEvidence=worst?.OppositeEvidence,
                        Categories=buckets.Select((b,j)=>new{Class=GapAuthorityClasses[j],b.Pairs,
                            AbsoluteMaximumOppositeEvidence=b.Absolute?.OppositeEvidence,
                            AdverseMaximumOppositeEvidence=b.Adverse?.OppositeEvidence}).ToArray()});
                    exact.Add(new{Symbol=symbol,QuoteSide=side,CommonAbsoluteMaximum=absolute,
                        ContractObservedAt=TermsBy[symbol].Terms.Contract.ObservedAtUtcMs,
                        Categories=buckets.Select((b,j)=>new{Class=GapAuthorityClasses[j],b.Pairs,b.Absolute,b.Adverse,b.Favorable}).ToArray()});
                }
            }
            Write(Path.Combine(output,"gap-authority.json"),new{Study="OBSERVED_EXECUTABLE_SIDE_GAP_WITNESS",
                Rows=summary,OriginalEnvelopeExact=true,HistoricalSessionContinuityCertified=false,HistoricalContractContinuityCertified=false,
                OppositeEvidenceIsStreamPrefixNotSynchronousExecution=true,AdverseDirectionOnlyIsNotTailReserveAuthority=true,
                ReserveUnchanged=true,Orders=0});
            Write(Path.Combine(work,"gap-authority-private.json"),exact);
        }
    }
}
