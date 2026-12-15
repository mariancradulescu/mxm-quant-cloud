namespace Mxm.Core;

// Distinct causal hypotheses. These are development rules, not certified edges.
// Execution, funding, sizing, stops and accounting stay in the common engine.
public static class NativeEconomicMechanisms
{
    public const string Follow="M5_FOLLOW", Reverse="M5_REVERSE", Range="RANGE_CONTINUATION",
        Equilibrium="EQUILIBRIUM_REVERSION", Activity="V33_MULTISCALE_ACTIVITY",
        Intermarket="INTERMARKET_DISLOCATION", Transition="PAV1_LOCAL_TRANSITION",
        Scored="SCP1_LOCAL_LIFECYCLE";
    public static readonly string[] All={Follow,Reverse,Range,Equilibrium,Activity,Intermarket,Transition,Scored};
    public const string MonetaryReduce="MONETARY_REDUCE";
    public const string MarginalHoldClose="MARGINAL_HOLD_CLOSE";
    public const string AsymmetricPathHold="ASYMMETRIC_PATH_HOLD";
    public const string BoundaryValue="BOUNDARY_VALUE", BoundaryReduce="BOUNDARY_VALUE_REDUCE";
    public static readonly string[] Management={"BRACKET","TRANSITION_VALUE","CAPTURE_VALUE",MonetaryReduce,BoundaryValue,BoundaryReduce,MarginalHoldClose,AsymmetricPathHold};

    internal static NativeCausalManagementSelection.Choice SelectManagement(IEnumerable<NativeEurCalibrationOutcome> history,
        string family,int side,NativeEurDecisionContext context,long at,int pairs,int days,decimal penalty)
        =>NativeCausalManagementSelection.Select(history,family,side,context,at,pairs,days,penalty);

    // Conditional comparison at the current executable fee schedule and
    // witnessed funding ceilings, not a promise of future settlement.
    // A partial close must outperform both HOLD and CLOSE over the same
    // continuation uncertainty interval. No extrapolation to missing volumes.
    public static decimal? PartialReductionAdvantage(decimal held, decimal close,
        decimal minimum, decimal maximum, decimal step, decimal meanEurPerUnit,
        decimal uncertaintyEurPerUnit, decimal fullDebit, decimal? remainderDebit,
        decimal fullFee, decimal closeFee, decimal remainderFee)
    {
        if(minimum<=0m||maximum<minimum||step<=0m||uncertaintyEurPerUnit<0m||
            fullDebit<0m||remainderDebit is not decimal debit||debit<0m||
            fullFee<0m||closeFee<0m||remainderFee<0m)return null;
        decimal rest=held-close;
        bool Legal(decimal units)=>units>=minimum&&units<=maximum&&(units-minimum)%step==0m;
        if(!Legal(held)||!Legal(close)||!Legal(rest))return null;
        // The existing common-book partial fill releases reserved risk
        // proportionally. Reject a non-proportional residual cost burden.
        if(debit>fullDebit*rest/held||remainderFee>fullFee*rest/held)return null;
        decimal splitFee=closeFee+remainderFee-fullFee;
        if(splitFee<0m)return null; // inconsistent fee schedule, no inferred credit
        decimal vsClose=rest*(meanEurPerUnit-uncertaintyEurPerUnit)-debit-splitFee;
        decimal vsHold=-close*(meanEurPerUnit+uncertaintyEurPerUnit)+fullDebit-debit-splitFee;
        decimal advantage=Math.Min(vsClose,vsHold);
        return advantage>0m?advantage:null;
    }

    // Compare feasible remaining exposure against immediate CLOSE, without
    // assigning an invented EUR return to released margin or risk. HOLD is
    // excluded only by a witnessed portfolio constraint. Funding ceilings
    // are conservative debits, not cash savings credited to the ledger.
    public static decimal? ConstrainedReductionValue(decimal held,decimal close,
        decimal minimum,decimal maximum,decimal step,decimal meanEurPerUnit,
        decimal uncertaintyEurPerUnit,decimal? remainingDebit,decimal fullFee,
        decimal closeFee,decimal remainingFee,decimal equity,decimal floor,
        decimal otherMargin,decimal otherRisk,decimal marginPerUnit,
        decimal fullRisk,decimal remainingRisk)
    {
        if(minimum<=0m||maximum<minimum||step<=0m||held<=0m||
            equity<=0m||floor<=0m||otherMargin<0m||otherRisk<0m||marginPerUnit<=0m||
            fullRisk<0m||remainingRisk<0m||uncertaintyEurPerUnit<0m||
            remainingDebit is not decimal debit||debit<0m||fullFee<0m||closeFee<0m||remainingFee<0m)
            return null;
        decimal remainder=held-close;
        bool Legal(decimal units)=>units>=minimum&&units<=maximum&&(units-minimum)%step==0m;
        if(!Legal(held)||!Legal(close)||!Legal(remainder)||remainingRisk>fullRisk)return null;
        // This is economic qualification of retained exposure, NOT a veto
        // over independent mandatory protective CLOSE/REDUCE instructions.
        bool Fits(decimal cash,decimal units,decimal risk)=>
            OwnerRiskAuthority.StrictlyAbovePositiveFloor(cash,floor)&&
            otherMargin+units*marginPerUnit<=cash*NativePendingCapitalGate.MaximumMarginFraction&&
            otherRisk+risk<=cash*NativePendingCapitalGate.MaximumAggregateStopFraction&&
            risk<=cash*NativePendingCapitalGate.MaximumTradeStopFraction&&
            OwnerRiskAuthority.StrictlyAbovePositiveFloor(cash-otherRisk-risk,floor);
        if(Fits(equity,held,fullRisk))return null; // HOLD remains an eligible alternative
        decimal splitFee=closeFee+remainingFee-fullFee;
        if(splitFee<0m||!Fits(equity-splitFee,remainder,remainingRisk))return null;
        decimal lower=remainder*(meanEurPerUnit-uncertaintyEurPerUnit)-debit-splitFee;
        return lower>0m?lower:null;
    }

    internal static NativeBarWindow? Window(Ucp1MarketFrame m,NativeBarTimeframe tf,long at)
        =>m.ClosedBars?.DecisionAt==at?m.ClosedBars.Windows.SingleOrDefault(w=>w.Timeframe==tf&&w.Ready&&
            w.Bars.Length>=3&&w.Bars.All(b=>b.CloseAt<at)):null;
    static decimal TrueRange(NativeClosedMarketBar b,decimal prior)
        =>Math.Max(b.High-b.Low,Math.Max(Math.Abs(b.High-prior),Math.Abs(b.Low-prior)));
    internal static decimal MedianRepairCenter(IEnumerable<decimal> values)
    {
        var rows=values.OrderBy(x=>x).ToArray();
        if(rows.Length==0)throw new ArgumentException("REPAIR_CENTER_EMPTY");
        int i=rows.Length/2;return rows.Length%2==1?rows[i]:(rows[i-1]+rows[i])/2m;
    }
    static decimal Atr(NativeClosedMarketBar[] b)
        =>b.Skip(1).Select((x,i)=>TrueRange(x,b[i].Close)).Average();
    static decimal Tick(decimal v,decimal tick,bool up)=>(up?Math.Ceiling(v/tick):Math.Floor(v/tick))*tick;

    // Useful PAV1 component: reward is a completed, adjacent economic transition,
    // not a fixed future-horizon label. The current transition is never its own label.
    // This local price proxy is converted at the current contract/FX for decisions;
    // only funded ledger outcomes qualify NET. No cross-symbol return transfer.
    internal static (decimal Mean,decimal Sem,int Count)? Continuation(Ucp1MarketFrame m,long at,string? timeframe=null,int lookback=0)
    {
        var tf=timeframe is null?NativeBarTimeframe.M15:Enum.Parse<NativeBarTimeframe>(timeframe);
        var w=lookback>0?(m.ClosedBars?.DecisionAt==at?m.EconomicTransitionWindows?.SingleOrDefault(x=>x.Timeframe==tf&&x.Ready&&
            x.Bars.Length>=lookback&&x.Bars.All(b=>b.CloseAt<at)):null):Window(m,tf,at);
        if(w is null)return null;
        var b=lookback>0?w.Bars.TakeLast(lookback).ToArray():w.Bars; int state=Math.Sign(b[^1].Close-b[^2].Close);
        var changes=new List<decimal>();
        for(int i=2;i<b.Length;i++)
            if(b[i-2].CloseAt==b[i-1].OpenAt&&b[i-1].CloseAt==b[i].OpenAt&&
                Math.Sign(b[i-1].Close-b[i-2].Close)==state)
                changes.Add(b[i].Close-b[i-1].Close);
        if(changes.Count<2)return null;
        decimal mean=changes.Average();
        decimal sem=(decimal)Math.Sqrt(changes.Sum(x=>Math.Pow((double)(x-mean),2))/
            (changes.Count*(changes.Count-1d)));
        return (mean,sem,changes.Count);
    }

    // Conditional economic path projection using only adjacent completed
    // bars. Both-boundary ambiguity is treated adversely; a gap through the
    // stop uses the worse open. This is a causal forecast, not a tick fill.
    internal static decimal? BoundaryPathValueEur(int side,decimal now,decimal stop,decimal target,
        decimal open,decimal high,decimal low,decimal close,decimal credit,decimal debit)
    {
        if(side is not (1 or -1)||now<=0m||stop<=0m||target<=0m||
            side*(now-stop)<=0m||side*(target-now)<=0m||low<=0m||
            high<Math.Max(open,close)||low>Math.Min(open,close)||credit<=0m||debit<credit)return null;
        bool stopped=side>0?low<=stop:high>=stop;
        bool reached=side>0?high>=target:low<=target;
        decimal exit=stopped?(side>0?Math.Min(stop,open):Math.Max(stop,open)):reached?target:close;
        decimal change=side*(exit-now);
        return change*(change>=0m?credit:debit);
    }

    internal sealed record BoundaryEstimate(decimal Mean,decimal Sem,int Count,int Days,
        decimal StopProbability,decimal TargetProbability,decimal AmbiguousProbability,
        long HorizonMs,long From,long Through);

    // Same-horizon envelope, not a pooled confidence interval. A supported
    // fast path cannot erase the contextual path or vice versa.
    internal static (decimal Mean,decimal Sem,int Count)? ConsensusBoundary(BoundaryEstimate? fast,BoundaryEstimate? slow,long at)
    {
        if(fast is null||slow is null||fast.Through>=at||slow.Through>=at||
            fast.HorizonMs!=3_600_000L||slow.HorizonMs!=3_600_000L||
            fast.Count<3||slow.Count<3||fast.Days<2||slow.Days<2||fast.Sem<0m||slow.Sem<0m)return null;
        decimal lower=Math.Min(fast.Mean-fast.Sem,slow.Mean-slow.Sem);
        decimal upper=Math.Max(fast.Mean+fast.Sem,slow.Mean+slow.Sem);
        return ((lower+upper)/2m,(upper-lower)/2m,Math.Min(fast.Count,slow.Count));
    }

    internal static decimal? CappedRepairDestination(int side,decimal entry,decimal natural,decimal forecast)
        =>side is 1 or -1&&side*(natural-entry)>0m&&side*(forecast-entry)>0m
            ?entry+side*Math.Min(side*(natural-entry),side*(forecast-entry)):null;

    internal sealed record AsymmetricPathSample(decimal GrossPerUnit,long Day,long DurationMs,decimal FavorablePerUnit,decimal AdversePerUnit);
    internal static BoundaryEstimate? BoundaryDistributionEur(Ucp1MarketFrame m,long at,
        int side,decimal now,decimal stop,decimal target,string? timeframe=null,
        int minimumSamples=8,int minimumDays=1,bool normalize=true,int horizonBars=1,List<AsymmetricPathSample>? capture=null)
    {
        if(minimumSamples<3||minimumDays<1||horizonBars is <1 or >6)return null;
        var tf=timeframe is null?NativeBarTimeframe.M15:Enum.Parse<NativeBarTimeframe>(timeframe);
        var w=m.ClosedBars?.DecisionAt==at?m.EconomicTransitionWindows?.Where(x=>x.Timeframe==tf&&x.Ready&&
            x.Bars.Length>=3&&x.Bars.All(v=>v.CloseAt<at)).OrderByDescending(x=>x.Bars.Length).FirstOrDefault():null;
        w??=Window(m,tf,at);
        if(w is null)return null;
        var bars=w.Bars;
        if(bars[^2].CloseAt!=bars[^1].OpenAt)return null;
        int state=Math.Sign(bars[^1].Close-bars[^2].Close);
        decimal currentRange=TrueRange(bars[^1],bars[^2].Close);
        if(currentRange<=0m)return null;
        var values=new List<(decimal Value,long Day,long At)>();
        int stops=0,targets=0,ambiguous=0;
        for(int i=2;i+horizonBars<=bars.Length;i++)
        {
            var previous=bars[i-1];var label=bars[i];
            if(bars[i-2].CloseAt!=previous.OpenAt||previous.CloseAt!=label.OpenAt||
                Math.Sign(previous.Close-bars[i-2].Close)!=state)continue;
            // A multi-bar label must be completely observed and adjacent,
            // even when a projected barrier would have ended it earlier.
            bool adjacent=true;
            for(int j=i+1;j<i+horizonBars;j++)
                if(bars[j-1].CloseAt!=bars[j].OpenAt){adjacent=false;break;}
            if(!adjacent)continue;
            decimal priorRange=TrueRange(previous,bars[i-2].Close);
            if(priorRange<=0m)continue;
            // Normalize using the range of the state bar, never the label.
            decimal scale=normalize?currentRange/priorRange:1m;
            decimal Project(decimal x)=>now+(x-previous.Close)*scale;
            decimal v=0m,favorable=0m,adverse=0m;long observedDuration=0;
            for(int j=i;j<i+horizonBars;j++)
            {
                var step=bars[j];
                var value=BoundaryPathValueEur(side,now,stop,target,Project(step.Open),Project(step.High),
                    Project(step.Low),Project(step.Close),m.Quote.EurCredit,m.Quote.EurDebit);
                // Never drop an invalid adverse path to improve its distribution.
                if(value is not decimal stepValue)return null;
                v=stepValue;
                bool stopped=side>0?Project(step.Low)<=stop:Project(step.High)>=stop;
                bool reached=side>0?Project(step.High)>=target:Project(step.Low)<=target;
                if(stopped)stops++;
                if(reached&&!stopped)targets++;
                if(stopped&&reached)ambiguous++;
                if(capture is not null)
                {
                    // Full OHLC excursions are censored at the first barrier.
                    // On an exit bar the order of excursions is unknown: use
                    // the observed exit value only, never infer pre-exit MFE.
                    if(stopped||reached){favorable=Math.Max(favorable,v);adverse=Math.Min(adverse,v);}
                    else
                    {
                        favorable=Math.Max(favorable,side*(Project(side>0?step.High:step.Low)-now)*m.Quote.EurCredit);
                        adverse=Math.Min(adverse,side*(Project(side>0?step.Low:step.High)-now)*m.Quote.EurDebit);
                    }
                    observedDuration=step.CloseAt-label.OpenAt;
                }
                if(stopped||reached)break; // First barrier, adverse on same-bar ambiguity.
            }
            long labelEnd=bars[i+horizonBars-1].CloseAt;
            values.Add((v,labelEnd/86_400_000L,labelEnd));
            capture?.Add(new(v,labelEnd/86_400_000L,observedDuration,favorable,adverse));
            // Non-overlapping forward labels; this does not certify independence.
            i+=horizonBars-1;
        }
        var days=values.GroupBy(x=>x.Day).ToArray();
        if(values.Count<minimumSamples||days.Length<minimumDays)return null;
        decimal mean=values.Average(x=>x.Value);
        decimal sem=(decimal)Math.Sqrt(values.Sum(x=>Math.Pow((double)(x.Value-mean),2))/
            (values.Count*(values.Count-1d)));
        if(days.Length>1)
        {
            decimal cluster=(decimal)Math.Sqrt(days.Sum(g=>Math.Pow((double)g.Sum(x=>x.Value-mean),2))*
                days.Length/(days.Length-1d)/(values.Count*(double)values.Count));
            sem=Math.Max(sem,cluster);
        }
        return new(mean,sem,values.Count,days.Length,stops/(decimal)values.Count,
            targets/(decimal)values.Count,ambiguous/(decimal)values.Count,(long)tf*60_000L*horizonBars,
            values.Min(x=>x.At),values.Max(x=>x.At));
    }

    // Local signal-conditioned price path evidence, not historical funded trades.
    // RANGE and V33 corroborate their original multi-timeframe trigger with
    // a local breakout/activity state. Every label path is already closed.
    internal static NativeEurPayoff? FamilyBarrierPayoff(Ucp1MarketFrame m,long at,string family,int side,
        decimal units,decimal cost,decimal stop,decimal target,string timeframe,int horizonBars,int historyBars=0)
    {
        if(side is not (1 or -1)||units<=0m||cost<0m||horizonBars is not (1 or 2)||
            timeframe is not ("H1" or "M15")||family is not (Follow or Reverse or Range or Activity)||
            m.ClosedBars?.DecisionAt!=at)return null;
        var tf=Enum.Parse<NativeBarTimeframe>(timeframe);
        var w=m.EconomicTransitionWindows?.Where(x=>x.Timeframe==tf&&x.Ready&&
            x.Bars.All(b=>b.CloseAt<at)).OrderByDescending(x=>x.Bars.Length).FirstOrDefault();
        w??=Window(m,tf,at);
        if(historyBars!=0)
        {
            // Dedicated history does not change geometry, gap-risk reserve,
            // transition windows or the original 72-bar estimator.
            if(historyBars is not (144 or 288)||family!=Activity||tf!=NativeBarTimeframe.H1||
                m.ExtendedFamilyBarrierHistory is not {Ready:true} extended||extended.Timeframe!=tf||
                extended.WitnessAt!=at||extended.Bars.Length<historyBars||extended.Bars.Any(b=>b.CloseAt>=at))return null;
            w=extended;
        }
        if(w is null||w.Bars.Length<12||w.Bars.Any(b=>b.CloseAt>=at))return null;
        var bars=historyBars==0?w.Bars:w.Bars.TakeLast(historyBars).ToArray();
        if(!bars.Select(b=>b.CloseAt).SequenceEqual(bars.Select(b=>b.CloseAt).OrderBy(x=>x).Distinct()))return null;
        decimal now=(m.Quote.Bid+m.Quote.Ask)/2m;
        if(now<=0m||stop<=0m||target<=0m||side*(now-stop)<=0m||side*(target-now)<=0m||
            m.Quote.EurCredit<=0m||m.Quote.EurDebit<m.Quote.EurCredit)return null;
        int back=family is Range or Activity?6:1;
        decimal? State(int i)
        {
            if(i<back)return null;
            for(int j=i-back+1;j<=i;j++)if(bars[j-1].CloseAt!=bars[j].OpenAt)return null;
            var b=bars[i];int direction=Math.Sign(b.Close-bars[i-1].Close);
            if(family==Reverse)direction=-direction;
            else if(family==Range)
            {
                var history=bars.Skip(i-back).Take(back);
                direction=b.Close>history.Max(x=>x.High)?1:b.Close<history.Min(x=>x.Low)?-1:0;
            }
            else if(family==Activity)
            {
                decimal volume=bars.Skip(i-back).Take(back).Average(x=>(decimal)x.TickVolume);
                if(volume<=0m||b.TickVolume<=volume)return null;
            }
            decimal range=TrueRange(b,bars[i-1].Close);
            return direction==side&&range>0m?range:null;
        }
        if(State(bars.Length-1) is not decimal current)return null;
        var samples=new List<(decimal Move,long Day)>();
        long latest=0;
        for(int i=back;i+horizonBars<bars.Length;i++)
        {
            if(State(i) is not decimal oldRange)continue;
            bool adjacent=true;
            for(int j=i+1;j<=i+horizonBars;j++)
                if(bars[j-1].CloseAt!=bars[j].OpenAt)adjacent=false;
            if(!adjacent)continue;
            decimal scale=current/oldRange;
            decimal Project(decimal value)=>now+(value-bars[i].Close)*scale;
            decimal value=0m;
            for(int j=i+1;j<=i+horizonBars;j++)
            {
                var b=bars[j];
                var path=BoundaryPathValueEur(side,now,stop,target,Project(b.Open),Project(b.High),
                    Project(b.Low),Project(b.Close),m.Quote.EurCredit,m.Quote.EurDebit);
                if(path is not decimal gross)return null; // do not discard an invalid adverse path
                value=gross;
                bool stopped=side>0?Project(b.Low)<=stop:Project(b.High)>=stop;
                bool reached=side>0?Project(b.High)>=target:Project(b.Low)<=target;
                if(stopped||reached)break;
            }
            latest=bars[i+horizonBars].CloseAt;
            samples.Add((value*units,latest/86_400_000L));
            i+=horizonBars-1;
        }
        if(samples.Count<6||samples.Select(x=>x.Day).Distinct().Count()<2)return null;
        var stats=NormalizedStatistics(samples.ToArray());
        decimal lower=stats.Mean-1.645m*stats.Sem;
        var net=samples.Select(x=>x.Move-cost).ToArray();
        return new(samples.Count,stats.Days,stats.Mean,lower,stats.Mean-cost,lower-cost,
            samples.GroupBy(x=>x.Day).Average(g=>g.Average(x=>x.Move>cost?1m:0m)),net.Min(),net.Max())
            {Cohort="CAUSAL_FAMILY_BARRIER_PRICE_PROXY_"+family+"_"+timeframe+"_"+horizonBars+(historyBars>0?"_HISTORY_"+historyBars:""),
             LatestEligibleObservationAt=latest};
    }

    internal static NativeEurPayoff? AsymmetricPathPayoff(Ucp1MarketFrame m,long at,int side,decimal units,decimal cost,decimal stop,decimal target)
    {
        if(units<=0m||cost<0m)return null;
        var rows=new List<AsymmetricPathSample>();
        decimal now=side>0?m.Quote.Bid:m.Quote.Ask;
        // Same one-hour forecast horizon in both resolution paths. Prefer
        // the finer path only when supported; never select the larger mean.
        var forecast=BoundaryDistributionEur(m,at,side,now,stop,target,"M15",3,2,true,4,rows);
        string tf="M15x4";
        if(forecast is null){rows.Clear();forecast=BoundaryDistributionEur(m,at,side,now,stop,target,"H1",3,2,true,1,rows);tf="H1";}
        if(forecast is null)return null;
        var gross=rows.Select(x=>(Move:x.GrossPerUnit*units,x.Day)).ToArray();
        var stats=NormalizedStatistics(gross);
        var net=gross.Select(x=>x.Move-cost).ToArray();
        decimal? Mean(decimal[] v)=>v.Length==0?null:v.Average();
        return new(rows.Count,stats.Days,stats.Mean,stats.Mean-stats.Sem,stats.Mean-cost,stats.Mean-stats.Sem-cost,
            gross.GroupBy(x=>x.Day).Average(g=>g.Average(x=>x.Move>cost?1m:0m)),net.Min(),net.Max())
            {Cohort="CAUSAL_ASYMMETRIC_BARRIER_PRICE_PROXY_"+tf,LatestEligibleObservationAt=forecast.Through,
             AsymmetricPath=new(Mean(net.Where(x=>x>0m).ToArray()),Mean(net.Where(x=>x<0m).Select(x=>-x).ToArray()),
                 rows.Average(x=>x.FavorablePerUnit*units),rows.Average(x=>-x.AdversePerUnit*units),
                 rows.Average(x=>(decimal)x.DurationMs),forecast.StopProbability,forecast.TargetProbability,forecast.AmbiguousProbability)};
    }

    internal static (decimal Mean,decimal Sem,int Count)? BoundaryContinuationEur(Ucp1MarketFrame m,long at,
        int side,decimal now,decimal stop,decimal target,string? timeframe=null,int minimumSamples=8,
        int minimumDays=1,bool normalize=true)
    {
        var value=BoundaryDistributionEur(m,at,side,now,stop,target,timeframe,minimumSamples,minimumDays,normalize);
        return value is null?null:(value.Mean,value.Sem,value.Count);
    }

    // Project only matured adjacent transitions using the range of the
    // state bar (never the future label). Current price scale is known before
    // admission. Retain every matching observation, including adverse moves.
    internal static (decimal Move,long Day)[] NormalizedTransitionSamples(Ucp1MarketFrame m,long at,
        string? timeframe=null,int lookback=0,int stateDepth=1,Action<string>? supportDiagnostic=null)
    {
        var tf=timeframe is null?NativeBarTimeframe.M15:Enum.Parse<NativeBarTimeframe>(timeframe);
        var w=lookback>0?(m.ClosedBars?.DecisionAt==at?m.EconomicTransitionWindows?.SingleOrDefault(x=>x.Timeframe==tf&&x.Ready&&
            x.Bars.Length>=lookback&&x.Bars.All(b=>b.CloseAt<at)):null):Window(m,tf,at);
        if(w is null){supportDiagnostic?.Invoke("CLOSED_WINDOW_UNAVAILABLE");return Array.Empty<(decimal,long)>();}
        var b=lookback>0?w.Bars.TakeLast(lookback).ToArray():w.Bars;
        if(stateDepth is not (1 or 2)||b.Length<stateDepth+2||b[^2].CloseAt!=b[^1].OpenAt||
            stateDepth==2&&b[^3].CloseAt!=b[^2].OpenAt)
        {supportDiagnostic?.Invoke("CURRENT_STATE_DISCONTINUOUS_OR_INSUFFICIENT");return Array.Empty<(decimal,long)>();}
        int state=Math.Sign(b[^1].Close-b[^2].Close);
        int previousState=stateDepth==2?Math.Sign(b[^2].Close-b[^3].Close):0;
        decimal current=TrueRange(b[^1],b[^2].Close);
        if(current<=0m){supportDiagnostic?.Invoke("CURRENT_RANGE_NONPOSITIVE");return Array.Empty<(decimal,long)>();}
        var values=new List<(decimal,long)>();
        for(int i=stateDepth+1;i<b.Length;i++)
        {
            if(b[i-2].CloseAt!=b[i-1].OpenAt||b[i-1].CloseAt!=b[i].OpenAt||
                Math.Sign(b[i-1].Close-b[i-2].Close)!=state||
                stateDepth==2&&(b[i-3].CloseAt!=b[i-2].OpenAt||Math.Sign(b[i-2].Close-b[i-3].Close)!=previousState))continue;
            decimal range=TrueRange(b[i-1],b[i-2].Close);
            if(range<=0m)continue;
            values.Add(((b[i].Close-b[i-1].Close)/range*current,b[i].CloseAt/86_400_000L));
        }
        return values.ToArray();
    }

    // Equal weight per observed day, with an individual-sample uncertainty
    // floor. A single observed day is not evidence of independent days.
    static (decimal Mean,decimal Sem,int Days) NormalizedStatistics((decimal Move,long Day)[] rows)
    {
        var days=rows.GroupBy(x=>x.Day).Select(g=>g.Average(x=>x.Move)).ToArray();
        decimal mean=days.Average();
        decimal sample=(decimal)Math.Sqrt(rows.Sum(x=>Math.Pow((double)(x.Move-mean),2))/
            (rows.Length*(rows.Length-1d)));
        decimal cluster=days.Length>1?(decimal)Math.Sqrt(days.Sum(x=>Math.Pow((double)(x-mean),2))/
            (days.Length*(days.Length-1d))):0m;
        return (mean,Math.Max(sample,cluster),days.Length);
    }

    internal static (decimal Mean,decimal Sem,int Count)? NormalizedContinuation(Ucp1MarketFrame m,long at,
        string? timeframe=null,int lookback=0)
    {
        var rows=NormalizedTransitionSamples(m,at,timeframe,lookback);
        if(rows.Length<2)return null;
        var s=NormalizedStatistics(rows);
        return (s.Mean,s.Sem,rows.Length);
    }

    // V33 price proxy conditioned on direction and relative tick activity of
    // an already closed state bar. Never use label volume to select the state.
    internal static NativeEurPayoff? ActivityPayoff(Ucp1MarketFrame m,long at,int side,decimal units,decimal cost,string? timeframe)
    {
        if(side is not (-1 or 1)||units<=0m||cost<0m||m.Quote.EurCredit<=0m||m.Quote.EurDebit<m.Quote.EurCredit)return null;
        var tf=timeframe is null?NativeBarTimeframe.H1:Enum.Parse<NativeBarTimeframe>(timeframe);
        var w=m.ClosedBars?.DecisionAt==at?m.EconomicTransitionWindows?.Where(x=>x.Timeframe==tf&&x.Ready&&x.Bars.All(b=>b.CloseAt<at))
            .OrderByDescending(x=>x.Bars.Length).FirstOrDefault():null;
        w??=Window(m,tf,at);
        if(w is null||w.Bars.Length<8)return null;
        var b=w.Bars;
        (int Direction,bool Active,decimal Range)? State(int i)
        {
            for(int j=i-4;j<=i;j++)if(b[j-1].CloseAt!=b[j].OpenAt)return null;
            decimal prior=b.Skip(i-5).Take(5).Average(v=>(decimal)v.TickVolume);
            decimal range=TrueRange(b[i],b[i-1].Close);
            return prior<=0m||range<=0m?null:(Math.Sign(b[i].Close-b[i-1].Close),b[i].TickVolume>prior,range);
        }
        if(State(b.Length-1) is not { } current)return null;
        var samples=new List<(decimal Move,long Day)>();
        for(int i=5;i<b.Length-1;i++)
        {
            if(b[i].CloseAt!=b[i+1].OpenAt||State(i) is not { } state||state.Direction!=current.Direction||state.Active!=current.Active)continue;
            decimal move=side*(b[i+1].Close-b[i].Close)/state.Range*current.Range*units;
            samples.Add((move*(move>=0m?m.Quote.EurCredit:m.Quote.EurDebit),b[i+1].CloseAt/86_400_000L));
        }
        if(samples.Count<2||samples.Select(x=>x.Day).Distinct().Count()<2)return null;
        var stats=NormalizedStatistics(samples.ToArray());
        return new(samples.Count,stats.Days,stats.Mean,stats.Mean-stats.Sem,stats.Mean-cost,stats.Mean-stats.Sem-cost,
            samples.GroupBy(x=>x.Day).Average(g=>(decimal)g.Count(x=>x.Move>cost)/g.Count()),samples.Min(x=>x.Move)-cost,samples.Max(x=>x.Move)-cost)
            {Cohort="V33_CAUSAL_ACTIVITY_RANGE_NORMALIZED_PRICE_PROXY_NOT_REALIZED_NET"};
    }

    internal static NativeEurPayoff? TransitionPayoff(Ucp1MarketFrame m,long at,int side,
        decimal units,decimal cost,string? timeframe=null,int lookback=0,bool normalized=false,
        int stateDepth=1,int minimumSamples=2,int minimumDays=1,Action<string>? supportDiagnostic=null)
    {
        if(normalized)
        {
            var rows=NormalizedTransitionSamples(m,at,timeframe,lookback,stateDepth,supportDiagnostic);
            int distinctDays=rows.Select(x=>x.Day).Distinct().Count();
            if(minimumSamples<2||minimumDays<1||units<=0m||cost<0m||side is not (-1 or 1)||m.Quote.EurCredit<=0m||m.Quote.EurDebit<m.Quote.EurCredit)
            {supportDiagnostic?.Invoke("INVALID_MONETARY_INPUT");return null;}
            if(rows.Length<minimumSamples){supportDiagnostic?.Invoke("INSUFFICIENT_MATCHED_SAMPLES");return null;}
            if(distinctDays<minimumDays){supportDiagnostic?.Invoke("INSUFFICIENT_MATURED_DAYS");return null;}
            supportDiagnostic?.Invoke("SAMPLE_COUNT_"+(rows.Length<6?"3_TO_5":rows.Length<12?"6_TO_11":"12_PLUS"));
            supportDiagnostic?.Invoke("DAY_COUNT_"+(distinctDays==2?"2":distinctDays==3?"3":"4_PLUS"));
            var euro=rows.Select(x=>{decimal v=side*x.Move*units;return (Move:v*(v>=0m?m.Quote.EurCredit:m.Quote.EurDebit),x.Day);}).ToArray();
            var s=NormalizedStatistics(euro);
            decimal probability=euro.GroupBy(x=>x.Day).Average(g=>(decimal)g.Count(x=>x.Move>cost)/g.Count());
            return new(rows.Length,s.Days,s.Mean,s.Mean-s.Sem,s.Mean-cost,s.Mean-s.Sem-cost,
                probability,euro.Min(x=>x.Move)-cost,euro.Max(x=>x.Move)-cost)
                {Cohort=stateDepth==2?"PAV1_CAUSAL_TWO_TRANSITION_STATE_RANGE_NORMALIZED_PRICE_PROXY_NOT_REALIZED_NET":
                    "PAV1_CAUSAL_RANGE_NORMALIZED_DAY_WEIGHTED_PRICE_PROXY_NOT_REALIZED_NET"};
        }
        if(Continuation(m,at,timeframe,lookback) is not { } transition)return null;
        var q=m.Quote;
        decimal mean=side*transition.Mean*units;
        decimal gross=mean*(mean>=0m?q.EurCredit:q.EurDebit),width=transition.Sem*units*q.EurDebit;
        return new(transition.Count,0,gross,gross-width,gross-cost,gross-width-cost,
            0m,gross-width-cost,gross+width-cost)
            {Cohort="PAV1_LOCAL_ADJACENT_PRICE_PROXY_NOT_REALIZED_LIFECYCLE"};
    }

    // A natural repair is not an entitlement to extend the destination.
    internal static decimal? NaturalReverseTarget(int side,decimal entry,decimal previousClose,decimal atr,decimal targetRanges)
    {
        if(side is not (-1 or 1)||entry<=0m||previousClose<=0m||atr<=0m||targetRanges<=0m)return null;
        decimal repair=side*(previousClose-entry);
        return repair<=0m?null:entry+side*Math.Min(repair,atr*targetRanges);
    }

    // Preserve the established executable peer observations, then supplement
    // them with separately witnessed price information. The latter supplies
    // only relative movement, never quote, margin, funding, or fill authority.
    internal static NativeClosedMarketBar[][] IntermarketPeerBars(Ucp1MarketFrame local,Ucp1Frame frame,
        NativeBarWindow relative,long at)
    {
        if(local.OfficialAssetClass is null)return Array.Empty<NativeClosedMarketBar[]>();
        var peers=new List<NativeClosedMarketBar[]>();
        var seen=new HashSet<string>(StringComparer.Ordinal){local.Symbol};
        foreach(var p in frame.Markets.Where(p=>p.Symbol!=local.Symbol&&p.OfficialAssetClass==local.OfficialAssetClass))
        {
            if(Window(p,relative.Timeframe,at) is { } w&&w.ExpectedCloseAt==relative.ExpectedCloseAt&&seen.Add(p.Symbol))
                peers.Add(w.Bars);
        }
        if(frame.At!=at||frame.InformationalTimeframes is null||frame.ContextualH1Sources is null)return peers.ToArray();
        peers.AddRange(AlignedInformationalPeerBars(local.Symbol,local.OfficialAssetClass,relative,
            frame.ContextualH1Sources,frame.InformationalTimeframes,at,seen));
        return peers.ToArray();
    }
    // Both native and historical consumers use the same price-only alignment.
    // No executable market frame is manufactured to represent an information lane.
    internal static NativeClosedMarketBar[][] AlignedInformationalPeerBars(string symbol,string? assetClass,
        NativeBarWindow relative,NativeSourceSeries[] classifications,NativeTimeframeSourceSeries[] information,
        long at,IEnumerable<string>? excluded=null)
    {
        if(assetClass is null||relative.Bars.Length<3||relative.ExpectedCloseAt>=at||
            relative.Bars.Any(b=>b.CloseAt>=at||b.Open<=0m||b.Close<=0m))return Array.Empty<NativeClosedMarketBar[]>();
        var seen=new HashSet<string>(excluded??Array.Empty<string>(),StringComparer.Ordinal){symbol};
        var peers=new List<NativeClosedMarketBar[]>();
        var classes=classifications.GroupBy(p=>p.Symbol,StringComparer.Ordinal)
            .Where(g=>g.Count()==1&&g.Single().AssetClass==assetClass)
            .Select(g=>g.Key).ToHashSet(StringComparer.Ordinal);
        foreach(var group in information.Where(p=>p.Timeframe==relative.Timeframe&&classes.Contains(p.Symbol))
            .GroupBy(p=>p.Symbol,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal))
        {
            if(seen.Contains(group.Key)||group.Count()!=1)continue;
            var lane=group.Single();
            if(!NativeComplementaryTimeframes.Valid(lane,at))continue;
            var bars=lane.Bars.Where(b=>b.Bar.CloseAt<=relative.ExpectedCloseAt).TakeLast(relative.Bars.Length).Select(b=>b.Bar).ToArray();
            if(bars.Length!=relative.Bars.Length||!bars.Zip(relative.Bars,
                (a,b)=>a.OpenAt==b.OpenAt&&a.CloseAt==b.CloseAt).All(x=>x))continue;
            peers.Add(bars);seen.Add(group.Key);
        }
        return peers.ToArray();
    }

    // Shared Intermarket relative displacement: same original default
    // geometry, now also usable as an informational destination hypothesis.
    // Zero direction is a witnessed abstention, null means insufficient support.
    internal static (int Side,decimal Destination)? IntermarketDisplacement(NativeClosedMarketBar[] local,
        NativeClosedMarketBar[][] peers,bool robust=false,bool dispersion=false)
    {
        if(local.Length<3||peers.Length<(robust?3:2)||local[0].Open<=0m||local[^1].Close<=0m||
            peers.Any(p=>p.Length==0||p[0].Open<=0m))return null;
        decimal Move(NativeClosedMarketBar[] p)=>(p[^1].Close-p[0].Open)/p[0].Open;
        var moves=peers.Select(Move).ToArray();
        decimal center=robust?MedianRepairCenter(moves):moves.Average(),difference=Move(local)-center;
        decimal spread=dispersion?MedianRepairCenter(moves.Select(v=>Math.Abs(v-center))):0m;
        int direction=Math.Abs(difference)>Math.Max(Atr(local)/local[^1].Close,spread)?-Math.Sign(difference):0;
        return(direction,local[0].Open*(1m+center));
    }

    internal static NativeIntegratedCandidate[] Describe(string mechanism,Ucp1MarketFrame m,long at,
        decimal targetRanges,Ucp1Frame? frame=null,string? geometryTimeframe=null,decimal? stopRanges=null,bool closedStructure=false,
        int structureLookback=0,bool confirmM5=false,int transitionLookback=0,bool normalizedTransition=false,string? signalSource=null,
        bool naturalReverseTarget=false,NativeSourceForecast? complementaryOverride=null)
    {
        if(!All.Contains(mechanism,StringComparer.Ordinal))throw new ArgumentException("ECONOMIC_MECHANISM_UNKNOWN");
        var w=Window(m,NativeBarTimeframe.M5,at);
        if(w is null||m.EurTickSize is not >0m||w.Bars[^1].CloseAt!=m.M5.LastOrDefault()?.CloseAt)
            return Array.Empty<NativeIntegratedCandidate>();
        if(mechanism==Scored)
            return All.Where(x=>x is not (Scored or Transition))
                .SelectMany(x=>Describe(x,m,at,targetRanges,frame,geometryTimeframe,stopRanges,closedStructure,structureLookback,confirmM5)).ToArray();
        var b=w.Bars;decimal tick=m.EurTickSize.Value,atr=Math.Max(tick,Atr(b));
        var geometry=geometryTimeframe is null?w:Window(m,Enum.Parse<NativeBarTimeframe>(geometryTimeframe),at);
        if(geometry is null)return Array.Empty<NativeIntegratedCandidate>();
        var gb=geometry.Bars;decimal geometryAtr=Math.Max(tick,Atr(gb));
        int side=0;decimal? destination=null;
        var h=Window(m,NativeBarTimeframe.H1,at);
        var z=Window(m,NativeBarTimeframe.M15,at);
        int shortDirection=Math.Sign(b[^1].Close-b[^2].Close);
        if(NativeReconstructibleInnovation.IsSource(signalSource))
        {
            if(h is null||frame?.ContextualH1Sources is not { } series)return Array.Empty<NativeIntegratedCandidate>();
            var forecast=NativeReconstructibleInnovation.Forecast(series,m.Symbol,at,signalSource!);
            if(forecast is null||Math.Abs(forecast.MeanPriceChange)<=forecast.MeanUncertainty)
                return Array.Empty<NativeIntegratedCandidate>();
            side=Math.Sign(forecast.MeanPriceChange);
            if(NativeReconstructibleInnovation.IsRankSource(signalSource))
            {
                if(h.Bars[^1].CloseAt!=forecast.OriginAt||h.Bars[^1].Close!=forecast.AnchorPrice)return Array.Empty<NativeIntegratedCandidate>();
                destination=forecast.AnchorPrice+forecast.MeanPriceChange;
            }
            else destination=h.Bars[^1].Close+forecast.MeanPriceChange;
        }
        else if(signalSource is "ORTHOGONAL_BASE" or "ORTHOGONAL_PEERS" or "ORTHOGONAL_ALL")
        {
            var forecast=NativeComplementarySources.Forecast(m,frame,at,signalSource=="ORTHOGONAL_BASE"?0:signalSource=="ORTHOGONAL_PEERS"?4:7);
            if(forecast is null||h is null||forecast.Lower<=0m&&forecast.Upper>=0m)
                return Array.Empty<NativeIntegratedCandidate>();
            side=Math.Sign(forecast.Mean);
            // Monetary geometry follows the ex ante expected amplitude, not
            // a fixed reward/risk ratio or an imposed holding duration.
            destination=h.Bars[^1].Close+forecast.Mean*forecast.PriceRange;
        }
        else if(signalSource=="REGIME_EXPANSION")
        {
            if(z is null||h is null)return Array.Empty<NativeIntegratedCandidate>();
            side=NativePredictiveSignalSources.Expansion(b,z.Bars,h.Bars,mechanism==Activity);
        }
        else if(signalSource=="CROSS_ASSET_LAG")side=NativePredictiveSignalSources.CrossAssetLag(m,frame,at);
        else switch(mechanism)
        {
            case Follow:side=Math.Sign(gb[^1].Close-gb[^2].Close);break;
            case Reverse:side=-Math.Sign(gb[^1].Close-gb[^2].Close);
                if(geometryTimeframe is not null&&side*(gb[^2].Close-gb[^1].Close)>0m)destination=gb[^2].Close;
                break;
            case Range:
                decimal high=gb[..^1].Max(x=>x.High),low=gb[..^1].Min(x=>x.Low);
                side=signalSource=="RANGE_RETEST"?NativePredictiveSignalSources.RangeRetest(gb,at):
                    gb[^1].Close>high?1:gb[^1].Close<low?-1:0;
                if(z is null||h is null||side*(z.Bars[^1].Close-z.Bars[0].Open)<=0m||
                    side*(h.Bars[^1].Close-h.Bars[0].Open)<=0m)side=0;
                break;
            case Equilibrium:
                if(h is null||z is null)break;
                var anchor=geometryTimeframe is null?h:geometry;
                var typical=anchor.Bars.Select(x=>(x.High+x.Low+x.Close)/3m).ToArray();
                if(signalSource=="EQUILIBRIUM_REJECTION")
                {
                    var rejection=NativePredictiveSignalSources.EquilibriumRejection(anchor.Bars,at);
                    side=rejection.Side;
                    if(side!=Math.Sign(z.Bars[^1].Close-z.Bars[^2].Close)||side*(rejection.Center-b[^1].Close)<=0m)side=0;
                    else destination=rejection.Center;
                    break;
                }
                bool robustEquilibrium=signalSource is "ROBUST_EQUILIBRIUM_CENTER" or "ROBUST_EQUILIBRIUM_DISPERSION" or "ROBUST_EQUILIBRIUM_REPAIR_AMPLITUDE";
                decimal center=robustEquilibrium?MedianRepairCenter(typical):typical.Average();
                decimal dispersion=signalSource=="ROBUST_EQUILIBRIUM_DISPERSION"
                    ?MedianRepairCenter(typical.Select(v=>Math.Abs(v-center))):0m;
                // Natural equilibrium destination on the registered anchor horizon.
                // In the new mode the observed M15 turn and executable target
                // economics replace the common M5 amplitude threshold.
                side=Math.Sign(center-b[^1].Close);
                int turn=geometryTimeframe is null?shortDirection:Math.Sign(z.Bars[^1].Close-z.Bars[^2].Close);
                if(side!=turn||geometryTimeframe is null&&Math.Abs(center-b[^1].Close)<atr||
                    signalSource=="ROBUST_EQUILIBRIUM_DISPERSION"&&Math.Abs(center-b[^1].Close)<=dispersion)side=0;
                else destination=center;
                break;
            case Activity:
                // V3.3 impulse/activity is an entry mechanism across distinct
                // completed timeframes, not extra inputs to the V3 estimator.
                var impulses=NativeClosedMarketContext.CoverageWindows.Select(r=>Window(m,r.Timeframe,at))
                    .OfType<NativeBarWindow>().Select(x=>
                    {
                        var p=x.Bars;decimal scale=Atr(p),prior=p[..^1].Average(v=>(decimal)v.TickVolume);
                        return (Move:scale>0m?(p[^1].Close-p[^2].Close)/scale:0m,
                            Active:prior>0m&&p[^1].TickVolume>prior);
                    }).ToArray();
                if(impulses.Length>=3&&impulses.Count(x=>x.Active)>=2)
                {
                    int vote=impulses.Sum(x=>Math.Sign(x.Move));
                    if(Math.Abs(vote)*2>impulses.Length)side=Math.Sign(vote);
                }
                break;
            case Intermarket:
                // Official class and aligned clocks are required. Missing class
                // identity cannot be replaced by an assumed economic relationship.
                if(h is null||frame is null||m.OfficialAssetClass is null)break;
                var relative=geometryTimeframe is null?h:geometry;
                var peers=IntermarketPeerBars(m,frame,relative,at);
                if(signalSource=="INTERMARKET_REPAIR_TURN")
                {
                    if(relative.Bars.Length<5||peers.Length<2||relative.Bars.Zip(relative.Bars.Skip(1),(a,b)=>a.CloseAt==b.OpenAt).Any(x=>!x))break;
                    var aligned=peers.Where(p=>p.Length==relative.Bars.Length&&p.Zip(relative.Bars,
                        (a,b)=>a.OpenAt==b.OpenAt&&a.CloseAt==b.CloseAt&&a.Open>0m).All(x=>x)).ToArray();
                    if(aligned.Length<2||relative.Bars[0].Open<=0m)break;
                    decimal MoveAt(NativeClosedMarketBar[] p,int i)=>(p[i].Close-p[0].Open)/p[0].Open;
                    decimal oldPeer=NativeEconomicMechanisms.MedianRepairCenter(aligned.Select(p=>MoveAt(p,p.Length-2)));
                    decimal newPeer=NativeEconomicMechanisms.MedianRepairCenter(aligned.Select(p=>MoveAt(p,p.Length-1)));
                    decimal old=MoveAt(relative.Bars,relative.Bars.Length-2)-oldPeer,now=MoveAt(relative.Bars,relative.Bars.Length-1)-newPeer;
                    side=NativePredictiveSignalSources.RelativeRepair(old,now,Atr(relative.Bars)/relative.Bars[^1].Close);
                    if(side!=0)destination=relative.Bars[0].Open*(1m+newPeer);
                    break;
                }
                bool robustIntermarket=signalSource is "ROBUST_INTERMARKET_CENTER" or "ROBUST_INTERMARKET_DISPERSION" or "ROBUST_INTERMARKET_REPAIR_AMPLITUDE";
                if(IntermarketDisplacement(relative.Bars,peers,robustIntermarket,signalSource=="ROBUST_INTERMARKET_DISPERSION") is {} repairValue)
                {
                    side=repairValue.Side;
                    if(side!=0&&geometryTimeframe is not null)destination=repairValue.Destination;
                }
                break;
            case Transition:
                if((normalizedTransition?NormalizedContinuation(m,at,geometryTimeframe,transitionLookback):Continuation(m,at,geometryTimeframe,transitionLookback)) is { } transition&&Math.Abs(transition.Mean)>transition.Sem)
                    side=Math.Sign(transition.Mean);
                break;
        }
        if(signalSource is "ORTHOGONAL_AMPLITUDE" or "ORTHOGONAL_FILTER" or "ORTHOGONAL_AMPLITUDE_LOCAL" or "ORTHOGONAL_AMPLITUDE_PEERS"&&side!=0)
        {
            // Preserve each family's original directional trigger. Learn its
            // attainable price destination from complementary observations.
            int mask=signalSource=="ORTHOGONAL_AMPLITUDE_LOCAL"?0:signalSource=="ORTHOGONAL_AMPLITUDE_PEERS"?4:7;
            var forecast=complementaryOverride??NativeComplementarySources.Forecast(m,frame,at,mask);
            if(forecast is null||h is null||side*forecast.Mean<=0m)
                return Array.Empty<NativeIntegratedCandidate>();
            if(signalSource!="ORTHOGONAL_FILTER")destination=h.Bars[^1].Close+forecast.Mean*forecast.PriceRange;
        }
        if(side==0)return Array.Empty<NativeIntegratedCandidate>();
        if(confirmM5&&side*shortDirection<=0)return Array.Empty<NativeIntegratedCandidate>();
        decimal entry=side>0?m.Quote.Ask:m.Quote.Bid,exit=side>0?m.Quote.Bid:m.Quote.Ask;
        decimal stop=Tick(exit-side*geometryAtr*(stopRanges??1m),tick,side<0);
        // Reverse uses the preceding closed price as a natural repair
        // destination only when it is still ahead of the executable entry.
        // Otherwise the registered range extension remains a separate hypothesis.
        if(mechanism==Reverse&&naturalReverseTarget)
        {
            if(geometryTimeframe is null||closedStructure)return Array.Empty<NativeIntegratedCandidate>();
            destination=NaturalReverseTarget(side,entry,gb[^2].Close,geometryAtr,targetRanges);
            if(destination is null)return Array.Empty<NativeIntegratedCandidate>();
        }
        else if(mechanism==Reverse&&destination is decimal repair)
        {
            if(side*(repair-entry)<=0m)destination=null;
            else destination=entry+side*Math.Max(side*(repair-entry),targetRanges*geometryAtr);
        }
        // The alternative stop belongs to the completed signal structure,
        // not to the moving executable entry. Favorable movement can improve
        // reward/risk; adverse entry cannot push the economic destination away.
        if(closedStructure)
        {
            if(structureLookback>gb.Length)return Array.Empty<NativeIntegratedCandidate>();
            var structure=structureLookback>0?gb.TakeLast(structureLookback).ToArray():new[]{gb[^1]};
            decimal boundary=side>0?Math.Min(structure.Min(x=>x.Low),b[^1].Low):Math.Max(structure.Max(x=>x.High),b[^1].High);
            // Swing invalidation and current completed M5 noise have distinct
            // horizons. The buffer is an observed true range, never a fitted
            // duration or an entry-relative stop expansion. Target stays fixed.
            decimal buffer=structureLookback>0?Math.Max(tick,atr):tick;
            stop=Tick(boundary-side*buffer,tick,side<0);
            decimal anchor=gb[^1].Close;
            if(mechanism==Reverse)
            {
                decimal repairDistance=side*(gb[^2].Close-anchor);
                destination=anchor+side*Math.Max(repairDistance,targetRanges*geometryAtr);
            }
            else destination??=anchor+side*targetRanges*geometryAtr;
        }
        if(NativeTrajectoryGeometry.IsMode(signalSource))
        {
            if(h is null||frame?.At!=at||NativeTrajectoryGeometry.Target(frame.ContextualH1Sources,m.Symbol,
                h.Bars[^1].CloseAt,at,side,signalSource!) is not decimal pathDestination)
                return Array.Empty<NativeIntegratedCandidate>();
            destination=pathDestination;
        }
        if(signalSource is "ROBUST_EQUILIBRIUM_REPAIR_AMPLITUDE" or "ROBUST_INTERMARKET_REPAIR_AMPLITUDE")
        {
            var forecast=NativeComplementarySources.Forecast(m,frame,at,7);
            if(forecast is null||h is null||destination is not decimal natural||side*forecast.Mean<=0m||
                (side>0?forecast.Lower<=0m:forecast.Upper>=0m))return Array.Empty<NativeIntegratedCandidate>();
            destination=CappedRepairDestination(side,entry,natural,h.Bars[^1].Close+forecast.Mean*forecast.PriceRange);
            if(destination is null)return Array.Empty<NativeIntegratedCandidate>();
        }
        decimal target=Tick(destination??entry+side*targetRanges*geometryAtr,tick,
            mechanism==Reverse&&naturalReverseTarget?side<0:side>0);
        return stop>0m&&target>0m&&side*(exit-stop)>0m&&side*(target-entry)>0m&&
            NativeIntegratedLifecycle.ProtectionCompatible(side,stop,target,m)
            ?new[]{new NativeIntegratedCandidate(mechanism,side,stop,target,geometryAtr,b[^1].CloseAt)}
            :Array.Empty<NativeIntegratedCandidate>();
    }

    // Useful SCP1 component: empirical P(win) and conditional upside/downside.
    // Inputs are completed funded lifecycle outcomes with identical management,
    // geometry and instrument. Each calendar day has equal total weight. There
    // is no fallback from unsupported local evidence to unrelated instruments.
    internal static NativeEurPayoff? LifecyclePayoff(IEnumerable<NativeEurCalibrationOutcome> outcomes,
        string family,int side,NativeEurDecisionContext context,long at,decimal risk,decimal cost,
        int minimumEpisodes,int minimumDays,decimal penalty)
    {
        int? regime=context.ClosedStates.SingleOrDefault(x=>x.Timeframe==NativeBarTimeframe.H1)?.Direction;
        var rows=outcomes.Where(x=>x.AvailableAt<at&&x.Family==family&&x.Side==side&&x.Context?.Symbol==context.Symbol&&
            x.Context.ClosedStates.SingleOrDefault(s=>s.Timeframe==NativeBarTimeframe.H1)?.Direction==regime).ToArray();
        var days=rows.GroupBy(x=>x.ClosedAt/86_400_000L).ToArray();
        if(rows.Length<minimumEpisodes||days.Length<minimumDays)return null;
        decimal probability=days.Average(g=>(decimal)g.Count(x=>x.GrossEur>0m)/g.Count());
        decimal positive=days.Average(g=>g.Average(x=>Math.Max(0m,x.GrossEur)/x.RiskEur));
        decimal negative=days.Average(g=>g.Average(x=>Math.Min(0m,x.GrossEur)/x.RiskEur));
        decimal win=probability>0m?positive/probability:0m;
        decimal loss=probability<1m?negative/(1m-probability):0m;
        decimal gross=(probability*win+(1m-probability)*loss)*risk;
        decimal net=Math.Min(gross-cost,days.Average(g=>g.Average(x=>x.NetEur/x.RiskEur))*risk);
        decimal Lower(decimal mean,Func<NativeEurCalibrationOutcome,decimal> value)
            =>mean-penalty*(decimal)Math.Sqrt(days.Sum(g=>Math.Pow((double)(g.Average(value)*risk-mean),2))/
                (days.Length*(days.Length-1d)));
        return new(rows.Length,days.Length,gross,Lower(gross,x=>x.GrossEur/x.RiskEur),net,
            Math.Min(Lower(gross,x=>x.GrossEur/x.RiskEur)-cost,Lower(net,x=>x.NetEur/x.RiskEur)),
            days.Average(g=>(decimal)g.Count(x=>x.NetEur>0m)/g.Count()),rows.Min(x=>x.NetEur/x.RiskEur)*risk,
            rows.Max(x=>x.NetEur/x.RiskEur)*risk)
            {Cohort=$"SCP1_SAME_SYMBOL_REGIME/PWIN={probability:G6}/WIN_R={win:G6}/LOSS_R={loss:G6}"};
    }
    // Separate monetary settlement from excursion sampling. All rows are
    // conditional modeled outcomes, not broker execution certifications.
    internal static NativeEurPayoff? EntryQualityPayoff(IEnumerable<NativeEurCalibrationOutcome> outcomes,
        string family,int side,NativeEurDecisionContext context,long at,decimal risk,decimal cost,
        int minimumEpisodes,int minimumDays,decimal penalty,bool costBand)
    {
        var local=outcomes.Where(x=>x.AvailableAt<at&&x.RiskEur>0m&&x.Family==family&&x.Side==side&&
            x.Context?.Symbol==context.Symbol).ToArray();
        if(!costBand)return LifecyclePayoff(local,family,side,context,at,risk,cost,minimumEpisodes,minimumDays,penalty);
        int? regime=context.ClosedStates.SingleOrDefault(x=>x.Timeframe==NativeBarTimeframe.H1)?.Direction;
        local=local.Where(x=>x.Context!.ClosedStates.SingleOrDefault(s=>s.Timeframe==NativeBarTimeframe.H1)?.Direction==regime).ToArray();
        if(local.Length<minimumEpisodes)return null;
        var costs=local.Select(x=>x.Context!.CostRiskFraction).OrderBy(x=>x).ToArray();
        decimal median=costs[costs.Length/2];
        bool lower=context.CostRiskFraction<=median;
        var band=local.Where(x=>(x.Context!.CostRiskFraction<=median)==lower).ToArray();
        var estimate=LifecyclePayoff(band,family,side,context,at,risk,cost,minimumEpisodes,minimumDays,penalty);
        return estimate is null?null:estimate with {Cohort=estimate.Cohort+FormattableString.Invariant($"/CAUSAL_COST_MEDIAN:{median:G29}/LOWER:{lower}")};
    }

    internal sealed record PeerForecast(int SupportedPeers,decimal MeanGrossEur,decimal MeanNetEur,
        decimal WorstGrossLowerEur,decimal WorstNetLowerEur)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public decimal? BalancedGrossLowerEur { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public decimal? BalancedNetLowerEur { get; init; }
    }

    // Independent per-instrument forecasts in the same authenticated class.
    // Normalize by ex-ante monetary risk, use the target's actual cost and
    // causal cost band, and never let a target instrument train its own peer
    // prediction. A prediction is a diagnostic, not authorization to trade.
    internal static PeerForecast? LeaveSymbolOutPayoff(IEnumerable<NativeEurCalibrationOutcome> outcomes,
        string family,int side,NativeEurDecisionContext context,long at,decimal risk,decimal cost,
        int minimumEpisodes,int minimumDays,decimal penalty,bool balanced=false)
    {
        if(string.IsNullOrWhiteSpace(context.AssetClass)||risk<=0m)return null;
        var estimates=outcomes.Where(x=>x.AvailableAt<at&&x.RiskEur>0m&&x.Family==family&&x.Side==side&&
            x.Context?.AssetClass==context.AssetClass&&x.Context.Symbol!=context.Symbol)
            .GroupBy(x=>x.Context!.Symbol,StringComparer.Ordinal)
            .Select(g=>EntryQualityPayoff(g,family,side,context with {Symbol=g.Key},at,risk,cost,
                minimumEpisodes,minimumDays,penalty,true)).OfType<NativeEurPayoff>().ToArray();
        if(estimates.Length<2)return null;
        var forecast=new PeerForecast(estimates.Length,estimates.Average(e=>e.GrossMeanEur),estimates.Average(e=>e.NetMeanEur),
            estimates.Min(e=>e.GrossLowerEur),estimates.Min(e=>e.NetLowerEur));
        if(!balanced)return forecast;
        // Equal instrument weights, with both local day uncertainty and
        // between-instrument uncertainty retained. Diagnostic only; preserve
        // the worst-peer comparison and never change native admission gates.
        decimal Dispersion(Func<NativeEurPayoff,decimal> value)
        {
            decimal mean=estimates.Average(value);
            return penalty*(decimal)Math.Sqrt(estimates.Sum(e=>Math.Pow((double)(value(e)-mean),2))/
                (estimates.Length*(estimates.Length-1d)));
        }
        return forecast with
        {
            BalancedGrossLowerEur=estimates.Average(e=>e.GrossLowerEur)-Dispersion(e=>e.GrossMeanEur),
            BalancedNetLowerEur=estimates.Average(e=>e.NetLowerEur)-Dispersion(e=>e.NetMeanEur)
        };
    }
}
