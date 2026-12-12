using Mxm.Core;
internal static partial class Program
{
    record MonetaryScenario(decimal ProjectedBid,decimal Weight,long Day,long Origin,long Mature,int CompatibleColumns);
    record ResidualCell(NativePartialPriceState State,NativePartialPriceLabel Label,decimal Error);
    sealed partial class EnvironmentData
    {
        readonly Dictionary<(string,int,long),ResidualCell[]> residualCells=new();
        public bool RobustPolicy=>M.Policy=="DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1";
        ResidualCell[] History(string symbol,int h,long at)
        {
            long cutoff=at/Day*Day;var key=(symbol,h,cutoff);
            if(residualCells.TryGetValue(key,out var rows))return rows;
            rows=endpoints.GetValueOrDefault((symbol,h),Array.Empty<Frozen>()).Where(f=>f.At+h*Hour<cutoff)
                .Select(f=>
                {
                    var s=Panel.State(symbol,f.At-15000,f.At);
                    if(s is null)return null;
                    Check(f.Adaptive!.LatestTrainingAt<f.At&&f.LatestFeedbackAt<f.At,"ROBUST_PAST_FORECAST_CAUSALITY");
                    var label=Panel.Label(s,h,s.Origin+h*Hour);
                    return label.Endpoint is decimal actual?new ResidualCell(s,label,actual-f.Adaptive!.Mean):null;
                }).OfType<ResidualCell>().OrderBy(x=>x.State.Origin).ToArray();
            Check(rows.Select(x=>x.State.Origin).Distinct().Count()==rows.Length,"ROBUST_DISTINCT_ORIGINS");
            residualCells[key]=rows;return rows;
        }
        public Offer? Build(string symbol,int h,long at,int? heldSide=null)
            =>RobustPolicy?BuildDistribution(symbol,h,at,heldSide):LegacyBuild(symbol,h,at,heldSide);
        Offer? BuildDistribution(string symbol,int h,long at,int? heldSide)
        {
            if(!TermsBy.TryGetValue(symbol,out var captured)||Quote(symbol,at) is not {} q||
                !Forecasts.TryGetValue((symbol,h,at,"Endpoint"),out var f)||f.Adaptive is not {} model||
                model.LatestTrainingAt>=at||f.LatestFeedbackAt>=at||at+h*Hour>=M.Until||
                Panel.State(symbol,at-15000,at) is not {} state)return null;
            var rows=History(symbol,h,at);
            int days=rows.Select(x=>x.Label.AvailableAt/Day).Distinct().Count();
            if(rows.Length<24||days<5)return null;
            var scales=Enumerable.Range(0,9).Select(i=>
            {
                var values=rows.Select(x=>x.State.Features[i]).OfType<decimal>().ToArray();
                if(values.Length<2)return 0m;
                decimal mean=values.Average();return values.Average(x=>Math.Abs(x-mean));
            }).ToArray();
            var pathRows=rows.Where(x=>x.Label.Adverse.HasValue&&x.Label.Favorable.HasValue).ToArray();
            if(pathRows.Length<24||pathRows.Select(x=>x.Label.AvailableAt/Day).Distinct().Count()<5)return null;
            var weighted=rows.Select(r=>
            {
                int count=0;decimal distance=0m;
                for(int i=0;i<9;i++)if(scales[i]>0&&state.Features[i] is decimal a&&r.State.Features[i] is decimal b)
                {distance+=Math.Abs(a-b)/scales[i];count++;}
                return new{Row=r,Affinity=1m/(1m+(count>0?distance/count:0m)),Columns=count,Day=r.Label.AvailableAt/Day};
            }).ToArray();
            var byDay=weighted.GroupBy(x=>x.Day).ToDictionary(g=>g.Key,g=>g.Sum(x=>x.Affinity));
            var distribution=weighted.Select(x=>new MonetaryScenario(state.Anchor+state.Scale*(model.Mean+x.Row.Error),
                x.Affinity/byDay[x.Day]/days,x.Day,x.Row.State.Origin,x.Row.Label.AvailableAt,x.Columns)).ToArray();
            // An invalid lower tail invalidates this forecast; it is never
            // deleted to make the remaining distribution look favorable.
            if(distribution.Any(x=>x.ProjectedBid<=0))return null;
            decimal min=captured.Terms.Contract.MinimumUnits;
            Offer? best=null;
            foreach(int side in heldSide is int fixedSide?new[]{fixedSide}:new[]{1,-1})
            {
                if(side<0&&!captured.Terms.ShortAllowed)continue;
                decimal? funding=ProjectedFinance(symbol,at,at+h*Hour,side,min,at,q);
                if(funding is null)continue;
                var nets=distribution.Select(x=>
                {
                    var future=ProjectBid(q,x.ProjectedBid);
                    return NativeExecutableEconomics.EstimateNet(q,future,side,min,NativeExecutableEconomics.EntryPrice(q,side,0),
                        side>0?future.Bid:future.Ask,0)+funding.Value;
                }).ToArray();
                var utility=NativeRobustEconomicUtility.Evaluate(nets,distribution.Select(x=>x.Weight).ToArray(),
                    distribution.Select(x=>x.Day).ToArray(),300m);
                // Minimum-size fee floors cannot veto a larger volume that
                // is legal under the common-book risk/margin constraints.
                // The actual volume gate recomputes every scenario and cost.

                decimal targetBid=distribution.Sum(x=>x.ProjectedBid*x.Weight)/distribution.Sum(x=>x.Weight);
                decimal move=pathRows.GroupBy(x=>x.Label.AvailableAt/Day).Average(g=>g.Select(x=>(side>0?x.Label.Adverse:x.Label.Favorable)!.Value)
                    .OrderBy(x=>x).ElementAt((int)Math.Floor((g.Count()-1)*.9m)));
                decimal width=rows.GroupBy(x=>x.Label.AvailableAt/Day).Average(g=>g.Select(x=>Math.Abs(x.Error))
                    .OrderBy(x=>x).ElementAt((int)Math.Floor((g.Count()-1)*.9m)));
                decimal stop=(side>0?q.Bid:q.Ask)-side*(state.Scale*(move+width)+2*Gap.GetValueOrDefault(symbol));
                decimal target=side>0?targetBid:targetBid+q.Ask-q.Bid;
                if(stop<=0||heldSide is null&&side*(target-(side>0?q.Bid:q.Ask))<=0)continue;
                decimal risk=-NativeExecutableEconomics.EstimateNet(q,q,side,min,NativeExecutableEconomics.EntryPrice(q,side,0),stop,0)-
                    Math.Min(0,funding.Value);
                if(risk<=0)continue;
                var offer=new Offer(symbol,h,at,at+h*Hour,side,state.Anchor,state.Scale,(targetBid-state.Anchor)/state.Scale,
                    stop,target,utility.LowerMeanEur/min,risk/min,q.MarginPerUnit,rows.Length,days,rows.Max(x=>x.Label.AvailableAt),distribution);
                if(best is null||offer.NetPerUnit>best.NetPerUnit)best=offer;
            }
            return best;
        }
        public (decimal[] Nets,decimal[] Weights,long[] Days)? MonetaryDistribution(Offer offer,LedgerQuote q,decimal units,long at,
            LedgerPosition? position=null)
        {
            if(offer.Distribution is not {} distribution||at>=offer.End)return null;
            decimal? funding=ProjectedFinance(offer.Symbol,at,offer.End,offer.Side,units,position?.EntryAt??at,q);
            if(funding is null)return null;
            decimal current=position is null?0:NativeExecutableEconomics.LiquidationIncremental(q,position.Side,units,position.EntryPrice!.Value);
            var net=distribution.Select(x=>
            {
                var future=ProjectBid(q,x.ProjectedBid);
                return position is null?NativeExecutableEconomics.EstimateNet(q,future,offer.Side,units,
                    NativeExecutableEconomics.EntryPrice(q,offer.Side,0),offer.Side>0?future.Bid:future.Ask,0)+funding.Value:
                    NativeExecutableEconomics.LiquidationIncremental(future,position.Side,units,position.EntryPrice!.Value)+funding.Value-current;
            }).ToArray();
            return(net,distribution.Select(x=>x.Weight).ToArray(),distribution.Select(x=>x.Day).ToArray());
        }
    }
    sealed partial class Book
    {
        bool ManagementEnabled=>name=="ECONOMIC_MANAGEMENT"||name=="ROBUST_GRAPH_MANAGEMENT";
        decimal RobustUnits(Offer offer,LedgerSummary summary)
        {
            if(summary.LiquidationEquityEur is not decimal equity||summary.FreeMarginEur is not decimal free||
                env.Quote(offer.Symbol,offer.At) is not {} q||RiskPeak(summary) is not decimal peak)return 0m;
            var c=env.TermsBy[offer.Symbol].Terms.Contract;
            decimal reserved=ReservedRisk(),pendingMargin=PendingMargin();
            decimal global=.299m*peak-(peak-equity)-reserved;
            decimal budget=Math.Min(equity*.10m,global),margin=.70m*(free-pendingMargin);
            decimal raw=Math.Min(c.MaximumUnits,Math.Min(budget/offer.RiskPerUnit,margin/offer.UnitMargin));
            var candidates=new HashSet<decimal>();
            if(raw>=c.MinimumUnits)
            {
                decimal max=c.MinimumUnits+Math.Floor((raw-c.MinimumUnits)/c.VolumeStepUnits)*c.VolumeStepUnits;
                candidates.Add(c.MinimumUnits);candidates.Add(max);
                for(int j=1;j<=6;j++)
                {
                    decimal trial=max/(1<<j);
                    if(trial>=c.MinimumUnits)candidates.Add(c.MinimumUnits+Math.Floor((trial-c.MinimumUnits)/c.VolumeStepUnits)*c.VolumeStepUnits);
                }
            }
            decimal chosen=0;double best=0;
            foreach(decimal units in candidates.OrderBy(x=>x))
            {
                var distribution=env.MonetaryDistribution(offer,q,units,offer.At);
                if(distribution is null)continue;
                var d=distribution.Value;var u=NativeRobustEconomicUtility.Evaluate(d.Nets,d.Weights,d.Days,equity);
                bool selected=u.LowerMeanEur>0&&double.IsFinite(u.LowerExpectedLog)&&u.LowerExpectedLog>best;
                admissions.Add(new{At=offer.At,offer.Symbol,offer.H,Decision="ROBUST_LEGAL_VOLUME_CANDIDATE",Units=units,
                    EquityEur=equity,summary.ObservedPeakEur,UnderwritingPeakEur=peak,GlobalHeadroomEur=global,ReservedRiskEur=reserved,PendingMarginEur=pendingMargin,
                    AvailableRiskEur=budget,AvailableMarginEur=margin,MinimumUnits=c.MinimumUnits,StepUnits=c.VolumeStepUnits,
                    ScenarioNetEur=d.Nets,ScenarioWeights=d.Weights,ScenarioDays=d.Days,
                    ScenarioOrigins=offer.Distribution!.Select(x=>x.Origin).ToArray(),
                    u.MeanEur,u.LowerMeanEur,u.DownsideEur,u.PositiveProbability,
                    ExpectedLog=double.IsFinite(u.ExpectedLog)?(double?)u.ExpectedLog:null,
                    LowerExpectedLog=double.IsFinite(u.LowerExpectedLog)?(double?)u.LowerExpectedLog:null,u.Days,u.Origins,SelectedAtThisStep=selected});
                if(selected){best=u.LowerExpectedLog;chosen=units;}
            }
            if(candidates.Count==0)admissions.Add(new{At=offer.At,offer.Symbol,offer.H,Decision="ROBUST_NO_LEGAL_CONTRACT_VOLUME",
                CashEur=summary.CashEur,EquityEur=equity,summary.ObservedPeakEur,AvailableRiskEur=budget,AvailableMarginEur=margin,
                MinimumUnits=c.MinimumUnits,StepUnits=c.VolumeStepUnits,MinimumRiskEur=c.MinimumUnits*offer.RiskPerUnit,
                MinimumMarginEur=c.MinimumUnits*offer.UnitMargin,GlobalRiskInsufficient=c.MinimumUnits*offer.RiskPerUnit>global,
                IndividualRiskInsufficient=c.MinimumUnits*offer.RiskPerUnit>.10m*equity,MarginInsufficient=c.MinimumUnits*offer.UnitMargin>margin});
            return chosen;
        }
        decimal? RobustRemaining(Offer offer,LedgerQuote q,LedgerPosition position,long at)
        {
            var d=env.MonetaryDistribution(offer,q,position.Units,at,position);
            if(d is null)return null;
            var s=ledger.Summary(at);
            if(s.LiquidationEquityEur is not decimal equity)return null;
            var u=NativeRobustEconomicUtility.Evaluate(d.Value.Nets,d.Value.Weights,d.Value.Days,equity);
            management.Add(new{At=at,position.Id,position.Symbol,Decision="REMAINING_DISTRIBUTION_OPERANDS",
                SunkEntryFeeEur=position.EntryFeeRemaining,BookedFinancingEur=position.FinancingRemaining,
                ScenarioIncrementalNetEur=d.Value.Nets,ScenarioWeights=d.Value.Weights,ScenarioDays=d.Value.Days,
                HorizonHours=offer.H,ScenarioOrigins=offer.Distribution!.Select(x=>x.Origin).ToArray(),
                u.MeanEur,u.LowerMeanEur,u.DownsideEur,u.PositiveProbability,u.Days,u.Origins,
                CurrentLiquidationIncrementalEur=NativeExecutableEconomics.LiquidationIncremental(q,position.Side,position.Units,position.EntryPrice!.Value),
                CapitalReleasedAtRequest=0m});
            return u.LowerMeanEur;
        }
    }
}
