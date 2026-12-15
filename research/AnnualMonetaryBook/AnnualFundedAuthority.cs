using Mxm.Core;
internal static partial class Program
{
    // One observed source envelope for the same normalized streaming book.
    // These are extrema of the covered quote process, not executable prices.
    sealed record AnnualSideEnvelope(long PrefixAt,decimal Minimum,decimal Maximum,bool Invalid);
    sealed record AnnualDecisionAuthority(long At,int Offers,bool FundingKnown,bool EquityKnown,bool ContinuousRiskUpperKnown,
        bool AdmissionAuthority,int Held,int Pending,int UnsettledCharges,int ScheduleWindows,int MatureOwnCycles,int DeferredCycles);
    sealed partial class EnvironmentData
    {
        long annualPeakFrom=-1;
        readonly Dictionary<(string,int),AnnualSideEnvelope> annualPeakSides=new();
        public void BeginAnnualPeakInterval(long at){annualPeakFrom=at;annualPeakSides.Clear();}
        void AccumulateAnnualPeakSide(string symbol,int side,Point prior,decimal? next,long at)
        {
            if(annualPeakFrom<0||at<=annualPeakFrom)return;
            var key=(symbol,side);
            if(!annualPeakSides.TryGetValue(key,out var r))
                r=new(prior.At,prior.Value??0m,prior.Value??0m,prior.Value is not >0m||prior.At>annualPeakFrom);
            annualPeakSides[key]=next is decimal n&&n>0m?
                r with{Minimum=Math.Min(r.Minimum,n),Maximum=Math.Max(r.Maximum,n)}:r with{Invalid=true};
        }
        public (decimal Minimum,decimal Maximum)? AnnualCoveredRange(string symbol,int side,long from,long through)
        {
            if(from!=annualPeakFrom||through<=from||!Points.TryGetValue(symbol,out var points))return null;
            var p=points[side];
            var r=annualPeakSides.GetValueOrDefault((symbol,side))??
                new AnnualSideEnvelope(p.At,p.Value??0m,p.Value??0m,p.Value is not >0m);
            if(r.Invalid||r.PrefixAt<0||r.PrefixAt>from||r.Minimum<=0m||p.At>through||!Covered(symbol,side,r.PrefixAt,through))return null;
            return(r.Minimum,r.Maximum);
        }
        public decimal? AnnualFxUpper(string asset,long from,long through)
        {
            if(asset=="EUR")return 1m;
            // Bound every route the existing Fx consumer could choose, including
            // its direct inverse/forward priority. Never silently omit a route
            // with incomplete covered evidence if it might connect to EUR.
            var edges=CurrencyGraph.Select(c=>(c.Symbol,c.BaseAsset,c.QuoteAsset))
                .Concat(new[]{("EUR"+asset,"EUR",asset),(asset+"EUR",asset,"EUR")})
                .Where(e=>Points.ContainsKey(e.Item1)&&e.Item2!=e.Item3).Distinct().ToArray();
            var routes=new List<(string Symbol,bool Forward)[]>();
            void Walk(string current,HashSet<string> seen,List<(string,bool)> path)
            {
                if(current=="EUR"){routes.Add(path.ToArray());return;}
                if(path.Count==4)return;
                foreach(var e in edges)
                {
                    bool forward=e.Item2==current;
                    string? next=forward?e.Item3:e.Item3==current?e.Item2:null;
                    if(next is null||seen.Contains(next))continue;
                    seen.Add(next);path.Add((e.Item1,forward));Walk(next,seen,path);path.RemoveAt(path.Count-1);seen.Remove(next);
                }
            }
            Walk(asset,new(StringComparer.Ordinal){asset},new());
            if(routes.Count==0)return null;
            decimal max=0m;
            try
            {
                foreach(var route in routes)
                {
                    decimal factor=1m;
                    foreach(var (symbol,forward) in route)
                    {
                        var bid=AnnualCoveredRange(symbol,0,from,through);var ask=AnnualCoveredRange(symbol,1,from,through);
                        if(bid is null||ask is null)return null;
                        factor*=forward?Math.Max(bid.Value.Maximum,ask.Value.Maximum):1m/Math.Min(bid.Value.Minimum,ask.Value.Minimum);
                    }
                    max=Math.Max(max,factor);
                }
            }
            catch(OverflowException){return null;}
            return max>0m?max:null;
        }
    }
    sealed partial class Book
    {
        readonly List<AnnualDecisionAuthority> annualAuthority=new();
        readonly Dictionary<string,long> annualPeakRefusals=new(StringComparer.Ordinal);
        long annualPeakBoundedIntervals;
        decimal? annualMaximumObservedConditionalUpper;
        void PeakRefusal(string reason)=>annualPeakRefusals[reason]=annualPeakRefusals.GetValueOrDefault(reason)+1;
        void StageAnnualPeakInterval(long from,long through)
        {
            var positions=ledger.PositionSnapshot();
            if(positions.Length==0)return;
            bool funded=CurrentFundingKnown,scheduleComplete=fundingGaps.Count==0;
            var witnesses=new List<NativePeakPositionInterval>();
            foreach(var p in positions)
            {
                if(!held.ContainsKey(p.Id)||p.EntryPrice is not decimal entry){PeakRefusal("HELD_IDENTITY");return;}
                var price=env.AnnualCoveredRange(p.Symbol,p.Side>0?0:1,from,through);
                if(price is null){PeakRefusal("HELD_SIDE_COVERAGE/"+p.Symbol);return;}
                var c=env.TermsBy[p.Symbol].Terms;
                var fx=env.AnnualFxUpper(c.Contract.QuoteAsset,from,through);
                if(fx is null){PeakRefusal("FX_ENVELOPE_COVERAGE/"+c.Contract.QuoteAsset);return;}
                var charges=NativeBrokerContractCosts.DeclaredResearchSwapClocks(env.Scenario(p.Symbol),from,through,
                    p.Side,p.Units,c.AccountSwapFree,p.EntryAt);
                if(charges is null){PeakRefusal("FUNDING_SCHEDULE/"+p.Symbol);return;}
                decimal positive=0m;
                foreach(long charge in charges)
                {
                    if(KnownCharge(p.Symbol,charge,p.Side,p.Units,p.EntryAt,through) is not decimal amount)
                    {PeakRefusal("FUNDING_CHARGE_OPERAND/"+p.Symbol);funded=false;continue;}
                    positive+=Math.Max(0m,amount);
                }
                witnesses.Add(new(p.Id,p.Symbol,p.Side,p.Units,entry,p.Side>0?price.Value.Maximum:price.Value.Minimum,
                    fx.Value,positive,SourceDigest(new{env.M.SourceSha256,p.Id,From=from,Through=through,Price=price.Value,
                        FxUpper=fx.Value,PositiveFunding=positive,c.Digest})));
            }
            // Retain covered price evidence during unresolved financing;
            // this is not settlement or an asserted zero funding amount.
            if(!funded)
            {
                if(!ledger.StagePeakRecoverySource(from,through,witnesses.ToArray(),scheduleComplete,env.M.SourceSha256))
                    PeakRefusal("UNSETTLED_FUNDING_SOURCE_OR_SCHEDULE_INCOMPLETE");
                else PeakRefusal("UNSETTLED_FUNDING_PRICE_ENVELOPE_RETAINED");
                return;
            }
            var bound=ledger.StageModelPeakInterval(from,through,witnesses.ToArray(),true,env.M.SourceSha256);
            if(bound is null){PeakRefusal("LEDGER_PRIOR_INTERVAL_OR_RISK_AUTHORITY");return;}
            annualPeakBoundedIntervals++;
            annualMaximumObservedConditionalUpper=Math.Max(annualMaximumObservedConditionalUpper??0m,bound.EquityUpperEur);
        }
        void RecordAnnualDecisionAuthority(long at,int offers)
        {
            var s=ledger.Summary(at);var risk=RiskPeak(s);
            bool equity=s.LiquidationEquityEur.HasValue;
            bool admission=FundingAllowsOpen&&equity&&risk.HasValue&&s.MaximumSampledDrawdown<.30m&&
                risk.Value-s.LiquidationEquityEur!.Value+ReservedRisk()<.30m*risk.Value;
            annualAuthority.Add(new(at,offers,CurrentFundingKnown,equity,risk.HasValue,admission,
                s.OpenPositions,s.PendingIntents,ledger.FundingChargeSnapshot().Count(x=>!x.SignedDeltaEur.HasValue),
                fundingGaps.Count,ownCycles.Count,deferredFundingCycles.Count));
        }
        static long WeekStart(long at)
        {
            var dt=DateTimeOffset.FromUnixTimeMilliseconds(at);
            return at/Day*Day-((int)dt.DayOfWeek+6)%7*Day;
        }
        void SaveAnnualAuthority()
        {
            var closed=ledger.ClosedFragments();var last=ledger.Summary();var charges=ledger.FundingChargeSnapshot();
            var reconciled=closed.Select(x=>x.PositionId).Distinct(StringComparer.Ordinal)
                .SelectMany(id=>ledger.ReconciledFragments(id,economicClock)).ToArray();
            Check(reconciled.Sum(x=>x.NetEur)==last.ClosedNetEur,"ANNUAL_RECONCILED_CLOSED_NET");
            Write(Path.Combine(output,name+"-annual-reconciled-closed.json"),reconciled);
            Write(Path.Combine(output,name+"-annual-decision-authority.json"),annualAuthority);
            string privateRoot=Path.Combine(work,"protected");Directory.CreateDirectory(privateRoot);
            Write(Path.Combine(privateRoot,name+"-peak-recovery-gaps.json"),ledger.UnresolvedPeakRecoveryGaps());
            Write(Path.Combine(privateRoot,name+"-peak-recovery-receipts.json"),ledger.PeakRecoveryHistory());
            var weeks=annualAuthority.GroupBy(x=>WeekStart(x.At)).OrderBy(x=>x.Key).Select(g=>
            {
                long lo=g.Key,hi=lo+7*Day;var part=closed.Where(x=>x.ClosedAt>=lo&&x.ClosedAt<hi).ToArray();
                var money=reconciled.Where(x=>x.Original.ClosedAt>=lo&&x.Original.ClosedAt<hi).ToArray();
                int completed=part.Count(x=>x.CompletesRoundTrip);
                bool full=lo>=env.M.From&&hi<=env.M.Until;
                return new{WeekFrom=lo,WeekUntil=hi,CompleteRegisteredCalendarWeek=full,DecisionClocks=g.Count(),
                    FundingBlocked=g.Count(x=>!x.FundingKnown),EquityUnknown=g.Count(x=>!x.EquityKnown),
                    RiskUpperUnknown=g.Count(x=>!x.ContinuousRiskUpperKnown),AdmissionAuthorityClocks=g.Count(x=>x.AdmissionAuthority),
                    OfferClocks=g.Count(x=>x.Offers>0),CompleteRoundTrips=completed,PartialFragments=part.Length-completed,
                    ConditionalGrossEur=part.Sum(x=>x.GrossEur),ConditionalReconciledNetEur=money.Sum(x=>x.NetEur),
                    Meets21WithoutForcing=completed>=21,ProspectivelyEligibleSystemWeekCertified=false};
            }).ToArray();
            Write(Path.Combine(output,name+"-annual-authority-summary.json"),new{env.M.From,env.M.Until,ObservedDecisionClocks=annualAuthority.Count,
                FundingReconciliationEnabled=env.M.ReconcileFundingCharges,UniqueCharges=charges.Length,
                UnsettledCharges=charges.Count(x=>!x.SignedDeltaEur.HasValue),UnknownHistoricalWitnesses=unknownFunding,
                ScheduleGaps=fundingGaps.Count,DeferredCycles=deferredFundingCycles.Count,MatureOwnCycles=ownCycles.Count,
                SignedSettledChargesEur=charges.Where(x=>x.SignedDeltaEur.HasValue).Sum(x=>x.SignedDeltaEur!.Value),
                ReconciledClosedNetEur=reconciled.Sum(x=>x.NetEur),OriginalFragmentNetEur=closed.Sum(x=>x.NetEur),
                SignedLateClosedFundingEur=reconciled.Sum(x=>x.SignedLateFundingEur),
                FirstAdmissionAuthorityAt=annualAuthority.FirstOrDefault(x=>x.AdmissionAuthority)?.At,
                LastAdmissionAuthorityAt=annualAuthority.LastOrDefault(x=>x.AdmissionAuthority)?.At,
                LastClosedAt=closed.Length==0?(long?)null:closed.Max(x=>x.ClosedAt),
                PeakBoundedIntervals=annualPeakBoundedIntervals,PeakIntervalRefusals=annualPeakRefusals,
                MaximumConditionalObservedUpperEur=annualMaximumObservedConditionalUpper,
                PeakAuthorityAtEnd=RiskPeak(last),UnresolvedPeakRecoveryGaps=ledger.UnresolvedPeakRecoveryGaps().Length,
                ReconstructedPeakReceipts=ledger.PeakRecoveryHistory().Length,
                Weeks=weeks,ProspectiveEligibilityCertified=false,Hard21Qualified=false,
                ContinuousBrokerDrawdownCertified=false,HistoricalBrokerAuthorityCertified=false,CapitalResets=0,Orders=0});
        }
    }
    static void VerifyAnnualPeakIntervalSource()
    {
        string root=Path.Combine(Path.GetTempPath(),"mxm-annual-peak-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            const long from=Day,until=3*Day,at=Day+1000;
            string[] symbols={"S","EURUSD"};
            Write(Path.Combine(root,"manifest.json"),new Manifest(Study,from,until,101*Day,new string('a',64),new string('b',64),
                "h1.json",new string('c',64),symbols,Policy:"DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1",
                NativeAnnualJointOpening:true,ReconcileFundingCharges:true));
            Write(Path.Combine(root,"terms.json"),Array.Empty<Captured>());
            Write(Path.Combine(root,"frozen.json"),Array.Empty<Frozen>());
            Write(Path.Combine(root,"h1.json"),new Input(Array.Empty<NativeSourceSeries>()));
            Write(Path.Combine(root,"coverage.json"),symbols.SelectMany(s=>new[]{"BID","ASK"}.Select(side=>
                new Coverage(s,side,from,new[]{new[]{from,at+50000L}}))).ToArray());
            var env=new EnvironmentData(root);
            env.Update(new(at,0,0,10000000));env.Update(new(at,0,1,10001000));
            env.Update(new(at,1,0,100000));env.Update(new(at,1,1,110000));
            env.BeginAnnualPeakInterval(at);
            env.Update(new(at+10,0,0,10200000));env.Update(new(at+15,0,0,10100000));
            env.Update(new(at+20,1,0,90000));env.Update(new(at+20,1,1,100000));
            Check(env.AnnualCoveredRange("S",0,at,at+20)==(100m,102m)&&
                env.AnnualFxUpper("USD",at,at+20)==1m/.9m,"ANNUAL_COVERED_ACTUAL_RANGE_AND_INVERSE_FX_UPPER");
            Check(env.AnnualCoveredRange("S",0,at,at+40000) is not null&&env.Direct("S",at+40000) is null,
                "ANNUAL_COVERED_ENVELOPE_DOES_NOT_RELAX_EXECUTABLE_AGE");
            Check(env.AnnualCoveredRange("S",0,at,at+50001) is null&&env.AnnualFxUpper("USD",at,at+50001) is null,
                "ANNUAL_SOURCE_GAP_NEVER_BOUNDED");
            Console.WriteLine("ANNUAL_STREAM_COVERED_SIDE_AND_FX_UPPER_WITH_UNCHANGED_EXECUTION_AGE_PASS");
        }
        finally{Directory.Delete(root,true);}
    }
}
