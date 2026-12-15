using System.IO.Compression;
using System.Text.Json;
using Mxm.Core;
internal static partial class Program
{
    sealed partial class EnvironmentData
    {
        readonly Dictionary<string,NativeResearchRolloverObservation> fundingFixings=new();
        // Percentage financing requires a causal BID fixing, not an
        // executable two-sided quote. Preserve the same age and BID response
        // coverage checks; a crossed observed pair is still rejected.
        // FX conversion and execution continue to require their own authority.
        public decimal? FundingBidAt(string symbol,long at)
        {
            if(!Points.TryGetValue(symbol,out var p))return null;
            var bid=p[0];var ask=p[1];
            return NativeFundingOperandAuthority.FreshBid(at,Age,bid.Value,bid.At,
                bid.At>=0&&Covered(symbol,0,bid.At,at),ask.Value,ask.At);
        }
        public void ObserveFundingAt(long at)
        {
            foreach(var pair in TermsBy)
            {
                var c=pair.Value.Terms.Contract;
                if(NativeBrokerContractCosts.NextScheduledSwapCharge(c,at-1)!=at)continue;
                string key=pair.Key+":"+at;
                if(fundingFixings.ContainsKey(key))continue;
                // Query the actual as-of prefix at the charge clock. The
                // source tick itself may precede that clock within its age bound.
                fundingFixings.Add(key,new(at,new(FundingBidAt(pair.Key,at),Fx(c.QuoteAsset,at))));
            }
        }
        public decimal? AccruedFinanceAtClock(string symbol,long from,long through,int side,decimal units,long opened)
        {
            if(RobustPolicy)return AccruedFinanceAsOf(symbol,from,through,side,units,opened);
            var c=TermsBy[symbol].Terms;
            return NativeBrokerContractCosts.DeclaredResearchAccruedSwapEur(Scenario(symbol),from,through,side,units,c.AccountSwapFree,
                c.AccountType,c.MoneyDigits,c.PriceDigits,charge=>charge==through?
                    new NativeResearchRolloverObservation(charge,new(FundingBidAt(symbol,charge),Fx(c.Contract.QuoteAsset,charge))):null,opened);
        }
        public decimal? AccruedFinanceAsOf(string symbol,long from,long through,int side,decimal units,long opened)
        {
            var c=TermsBy[symbol].Terms;
            return NativeBrokerContractCosts.DeclaredResearchAccruedSwapEur(Scenario(symbol),from,through,side,units,c.AccountSwapFree,
                c.AccountType,c.MoneyDigits,c.PriceDigits,charge=>fundingFixings.GetValueOrDefault(symbol+":"+charge),opened);
        }
        public void VerifyFundingFixingRestore()
        {
            string text=JsonSerializer.Serialize(fundingFixings,J);
            var restored=JsonSerializer.Deserialize<Dictionary<string,NativeResearchRolloverObservation>>(text,J)!;
            Check(JsonSerializer.Serialize(restored,J)==text,"SUCCESSOR_ASOF_FUNDING_RESTORE");
            fundingFixings.Clear();foreach(var r in restored)fundingFixings.Add(r.Key,r.Value);
        }
        public void SaveFundingFixings(string root,string lane)
        {
            Write(Path.Combine(root,lane+"-funding-fixings.json"),fundingFixings);
        }
    }
    sealed partial class Book
    {
        long economicClock=-1;bool economicClockFinalized;
        readonly List<object> finalizedClocks=new();
        long nativeMarginAt=-1,nativeUnknownMarginMs;decimal? nativeMargin;
        decimal nativeMarginHours;
        void BeforeEconomicEvent(long at)
        {
            if(!env.RobustPolicy)return;
            if(economicClock>=0&&at>economicClock)
            {
                FinalizeEconomicClock();
                if(env.M.NativeAnnualJointOpening)StageAnnualPeakInterval(economicClock,at);
            }
            if(env.M.NativeAnnualJointOpening&&at!=economicClock)env.BeginAnnualPeakInterval(at,name);
            economicClock=at;economicClockFinalized=false;
        }
        void FinalizeEconomicClock()
        {
            if(economicClock<0||economicClockFinalized)return;
            ledger.FinalizeModelClock(economicClock,CurrentFundingKnown,
                contractualScheduleComplete:env.M.NativeAnnualJointOpening?fundingGaps.Count==0:null,
                coveredRecoveryPoint:env.M.NativeAnnualJointOpening?annualCoveredRecoveryPoint:null);
            var s=ledger.Summary(economicClock);
            if(env.NativeComplementaryEconomicStudy)
            {
                if(nativeMarginAt>=0&&economicClock>nativeMarginAt)
                {
                    long dt=economicClock-nativeMarginAt;
                    if(nativeMargin is decimal known)nativeMarginHours+=known*dt/Hour;
                    else nativeUnknownMarginMs+=dt;
                }
                nativeMarginAt=economicClock;nativeMargin=s.UsedMarginEur is decimal heldMargin?heldMargin+PendingMargin():null;
            }
            finalizedClocks.Add(new{At=economicClock,CashEur=s.CashEur,EquityEur=s.LiquidationEquityEur,
                FundingAdjustedEquityEur=CurrentFundingKnown?s.LiquidationEquityEur:null,s.ObservedPeakEur,s.MaximumSampledDrawdown,
                s.OpenPositions,s.PendingIntents,FundingComplete=CurrentFundingKnown,s.EventChainHash,
                ContinuousDrawdownCertified=false});
            economicClockFinalized=true;
        }
        public object NativeComplementaryMoneySummary()
        {
            var s=ledger.Summary();var closed=ledger.ClosedFragments();
            decimal gross=closed.Sum(x=>x.GrossEur),net=s.ClosedNetEur;
            decimal? SumKnown(Func<LedgerClosedFragment,decimal?> select)=>closed.All(x=>select(x).HasValue)?closed.Sum(x=>select(x)!.Value):null;
            return new{Name=name,ModelClosedGrossEur=gross,ModelClosedNetEur=net,ModelFragmentNetEur=closed.Sum(x=>x.NetEur),
                ModelSpreadEur=SumKnown(x=>x.SpreadEur),ModelSlippageEur=SumKnown(x=>x.SlippageEur),
                ModelConversionEur=SumKnown(x=>x.ConversionEur),ModelCommissionEur=closed.Sum(x=>x.CommissionsEur),
                ModelFragmentFinancingEur=closed.Sum(x=>x.FinancingEur),SampledHeldPendingMarginHours=nativeMarginHours,
                UnknownMarginDurationMs=nativeUnknownMarginMs,
                ModelClosedNetPerSampledMarginHour=nativeUnknownMarginMs==0&&nativeMarginHours>0m?(decimal?)(net/nativeMarginHours):null,
                ClosedByDaySymbol=closed.GroupBy(x=>(Day:x.ClosedAt/Day,x.Symbol)).Select(g=>new{g.Key.Day,g.Key.Symbol,
                    Fragments=g.Count(),GrossEur=g.Sum(x=>x.GrossEur),NetEur=g.Sum(x=>x.NetEur)}).ToArray(),
                CapitalTimeContinuousCertified=false,HistoricalSlippageCalibrated=false};
        }
        decimal? RiskPeak(LedgerSummary summary)
            =>env.M.ReconcileFundingCharges?(env.RobustPolicy?
                ledger.ModelRiskBudgetPeak(economicClock,CurrentFundingKnown,requireContinuousUpper:true):
                CurrentFundingKnown&&!summary.HistoryEvidenceIncomplete?summary.ObservedPeakEur:null):
                env.RobustPolicy?ledger.MinimumFundedRiskPeak(economicClock,CurrentFundingKnown):summary.ObservedPeakEur;
        decimal UnitsAfterFullClose(Offer alternative,LedgerPosition position,LedgerSummary now)
        {
            if(now.LiquidationEquityEur is not decimal equity||now.FreeMarginEur is not decimal free||RiskPeak(now) is not decimal peak)return 0m;
            var c=env.TermsBy[alternative.Symbol].Terms.Contract;
            decimal releasedRisk=position.Units*held[position.Id].Source.RiskPerUnit;
            decimal global=.299m*peak-(peak-equity)-ReservedRisk()+releasedRisk;
            decimal available=Math.Min(equity*.10m,global);
            decimal availableMargin=.70m*(free+position.Units*Math.Max(position.MarginPerUnit,env.Quote(position.Symbol,alternative.At)!.MarginPerUnit)-PendingMargin());
            return c.MinimumUnits*alternative.RiskPerUnit<=available&&c.MinimumUnits*alternative.UnitMargin<=availableMargin?
                c.MinimumUnits:0m;
        }
        void TryProtectiveSupersession(long at,LedgerPosition p,string reason)
        {
            if(!pending.TryGetValue(p.Id,out var prior)||!prior.Close)return;
            string kind,authority;
            if(reason=="OBSERVED_TRADE_SIDE_STOP_TRIGGER")
            {kind="MODEL_NATIVE_STOP_TRIGGER";authority=NativeUnifiedPortfolioEngine.NativeStopModelReason;}
            else if(reason=="PROJECTED_GLOBAL_HELD_PENDING_PROTECTION")
            {kind="MODEL_GLOBAL_PROTECTION_SUPERSEDE";authority=NativeSimulatedCloseLifecycle.PersistentPortfolioCloseReason;}
            else if(NativeProtectiveIntentPriority.AuthorityReason(reason) is string monetaryReason)
            {kind=NativeProtectiveIntentPriority.AuthorityKind;authority=monetaryReason;}
            else return;
            if(!NativeProtectiveIntentPriority.CanSupersede(prior.Reason,kind))return;
            Event(at,kind,p.Id,p.Symbol,p.Side,p.Units,reason:authority);
            pending[p.Id]=new(p.Id,held[p.Id].Source,at,p.Units,true,authority);
            // The supersession contract carries no quotes. A separate MARK
            // supplies the actual current valuation before clock finalization.
            Event(at,"MARK");
            management.Add(new{At=at,p.Id,p.Symbol,Action="PROTECTIVE_PREEMPTION_OF_UNTRANSMITTED_ECONOMIC_INTENT",
                PriorUnits=prior.Units,ProtectedUnits=p.Units,OriginalProtectionReason=reason,CapitalReleasedAtRequest=0m,
                BrokerCancellationClaimed=false});
        }
    }
    static long[][] UnionCoverage(IEnumerable<long[]> input)
    {
        var result=new List<long[]>();
        foreach(var r in input.OrderBy(x=>x[0]))
        {
            Check(r.Length==2&&r[0]<=r[1],"SUCCESSOR_COVERAGE_INTERVAL");
            if(result.Count>0&&r[0]<=result[^1][1]+1)result[^1][1]=Math.Max(result[^1][1],r[1]);
            else result.Add(new[]{r[0],r[1]});
        }
        return result.ToArray();
    }
    static void VerifyRobustEconomicUtility()
    {
        var intervals=UnionCoverage(new[]{new long[]{1,10},new long[]{11,20},new long[]{22,30}});
        Check(intervals.Length==2&&intervals[0][0]==1&&intervals[0][1]==20&&intervals[1][0]==22,"COVERAGE_UNION_PRESERVES_REAL_GAP");
        var a=NativeRobustEconomicUtility.Evaluate(new[]{1m,2m,1m,2m,1m,2m},Enumerable.Repeat(1m,6).ToArray(),
            new long[]{1,2,3,4,5,6},300m);
        var b=NativeRobustEconomicUtility.Evaluate(new[]{-1m,-2m,-1m,-2m,-1m,-2m},Enumerable.Repeat(1m,6).ToArray(),
            new long[]{1,2,3,4,5,6},300m);
        Check(a.LowerMeanEur>0&&a.LowerExpectedLog>0&&b.LowerMeanEur<0&&b.LowerExpectedLog<0,"ROBUST_UTILITY_MONETARY_COST_CONTROL");
        var c=NativeRobustEconomicUtility.Evaluate(new[]{-301m,2m,1m,2m,1m,2m},Enumerable.Repeat(1m,6).ToArray(),
            new long[]{1,2,3,4,5,6},300m);
        Check(double.IsNegativeInfinity(c.LowerExpectedLog),"ROBUST_UTILITY_INSOLVENT_TAIL_CANNOT_BE_DROPPED");
        Console.WriteLine("ROBUST_DAY_BALANCED_NET_UTILITY_POSITIVE_NEGATIVE_AND_INSOLVENT_TAIL_PASS");
    }
    static int EvaluateSuccessor(string work,string output)
    {
        Directory.CreateDirectory(output);
        var direct=new EnvironmentData(work,false);var graph=new EnvironmentData(work,true);
        Check(direct.RobustPolicy&&direct.M.Resume is null&&direct.M.From==1727740800000&&direct.M.Until==1733011200000,"SUCCESSOR_MATERIAL_NEW_SCOPE");
        var envs=new[]{direct,graph};
        var books=new[]{new Book("ROBUST_DIRECT",direct,work,output),new Book("ROBUST_GRAPH",graph,work,output),
            new Book("ROBUST_GRAPH_MANAGEMENT",graph,work,output)};
        var clocks=Enumerable.Range(0,(int)((direct.M.Until-direct.M.From)/60000)).Select(i=>direct.M.From+i*60000L)
            .Concat(direct.Forecasts.Values.Where(x=>x.At>=direct.M.From&&x.At<direct.M.Until).Select(x=>x.At)).Distinct().OrderBy(x=>x).ToArray();
        int clock=0;long groups=0;bool complete=false;
        void Clock(long at)
        {
            foreach(var b in books)b.Clock(at);
            var date=DateTimeOffset.FromUnixTimeMilliseconds(at);
            if(at>direct.M.From&&date.Day==1&&at%Day==0)
            {
                foreach(var e in envs)e.VerifyFundingFixingRestore();
                foreach(var b in books)b.MonthlyRestore(at);
            }
        }
        using var raw=File.OpenRead(Path.Combine(work,direct.M.Ticks));
        using var tickStream=new GZipStream(raw,CompressionMode.Decompress,true);
        using var reader=new BinaryReader(tickStream);Tick? next=Next(reader);
        try
        {
            while(next is not null)
            {
                long at=next.At;
                while(clock<clocks.Length&&clocks[clock]<at){Clock(clocks[clock]);clock++;}
                do{foreach(var e in envs)e.Update(next);next=Next(reader);}while(next is not null&&next.At==at);
                if(clock<clocks.Length&&clocks[clock]==at){Clock(at);clock++;}
                foreach(var b in books)b.Tick(at);
                groups++;
            }
            while(clock<clocks.Length){Clock(clocks[clock]);clock++;}
            foreach(var b in books)b.FinalizeNative(direct.M.Until-1);
            var results=books.Select(b=>b.Finish(direct.M.Until-1)).ToArray();
            Write(Path.Combine(output,"summary.json"),new{Study="OWNER_ROBUST_EXECUTABLE_SUCCESSOR_1",direct.M.From,direct.M.Until,Books=results,
                RawTimestampGroups=groups,InitialCapitalEurPerAlternative=300,CapitalResets=0,AlternativeProfitsSummed=false,
                Policy=direct.M.Policy,NoOutcomeDrivenParameterRetuningWithinExecution=true,OriginalForecastsRefitted=0,
                PriorResearchExposureDeclared=true,AnnualQualification=false,HistoricalBrokerAuthorityCertified=false,
                ContinuousDrawdownCertified=false,IndependentConfirmation=false,SourceBrokerRequests=0,Orders=0,CloudActivated=false});
            complete=true;return 0;
        }
        finally
        {
            foreach(var b in books)b.PreservePartial(complete);
            string root=Path.Combine(work,"protected");Directory.CreateDirectory(root);
            direct.SaveFundingFixings(root,"DIRECT");graph.SaveFundingFixings(root,"GRAPH");
        }
    }
}
