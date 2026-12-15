namespace Mxm.Core;

public sealed record NativeOpportunitySurfaceReceipt(string Resolution,int Samples,int Days,decimal EffectiveDays,
    decimal ConditionalWeight,decimal TargetFirstCertain,decimal StopFirstCertain,decimal AmbiguousFirst,
    decimal UnresolvedAtHorizon,decimal OptimisticGrossMeanEur,decimal OptimisticGrossUpperEur,
    decimal MeanCensoredFavorableEur,decimal MeanCensoredAdverseEur,decimal MeanBarCensoredMinutes,
    decimal CurrentRoundTripDebitEur,decimal FundingDebitCeilingEur,decimal UnconditionalGrossMeanEur,
    decimal UnconditionalNetAfterCeilingEur);
// A quote-conditioned economic *price proxy*, not a realized fill, or a full
// holding-period expectation. Both orderings of a same-bar touch are retained.
// No forced exit at the forecast horizon; unresolved paths are marked only.
public static class NativeRealizableOpportunitySurface
{
    sealed record State(decimal Scale,decimal CloseLocation,decimal Compression,decimal Imbalance);
    sealed record Row(long Day,long Through,State Context,decimal Low,decimal High,int Kind,
        decimal Favorable,decimal Adverse,decimal Minutes,decimal? ExecutableLow=null,decimal? ExecutableHigh=null);
    static bool Valid(NativeClosedMarketBar b,long width)=>b.CloseAt-b.OpenAt==width&&b.Low>0m&&
        b.Low<=Math.Min(b.Open,b.Close)&&b.High>=Math.Max(b.Open,b.Close);
    static State? Features(NativeClosedMarketBar[] b,int i,int side)
    {
        if(i<5||Enumerable.Range(i-4,5).Any(j=>b[j-1].CloseAt!=b[j].OpenAt))return null;
        decimal old=b.Skip(i-5).Take(4).Average(x=>x.High-x.Low);
        decimal recent=(b[i-1].High-b[i-1].Low+b[i].High-b[i].Low)/2m;
        decimal scale=b.Skip(i-3).Take(4).Average(x=>x.High-x.Low);
        var x=b[i];decimal span=x.High-x.Low;
        if(old<=0m||scale<=0m||span<=0m)return null;
        return new(scale,side*(2m*(x.Close-x.Low)/span-1m),recent/(old+recent),
            side*(x.Close-x.Open)/span);
    }
    static decimal Distance(State a,State b)=>Math.Abs(a.CloseLocation-b.CloseLocation)+
        2m*Math.Abs(a.Compression-b.Compression)+Math.Abs(a.Imbalance-b.Imbalance);
    public static NativeEurPayoff? FromBars(NativeClosedMarketBar[] bars,long at,long width,int horizon,
        decimal now,int side,decimal units,decimal stop,decimal target,decimal credit,decimal debit,
        decimal roundTrip,decimal fundingCeiling,string mode,decimal penalty,bool relativePrice=false,NativeExecutableFxProjection? execution=null,decimal? heldLiquidationQuotePnl=null)
    {
        if(mode is not ("UNCONDITIONAL" or "CONTEXT")||side is not (1 or -1)||width<=0||
            horizon<1||(!relativePrice&&width*horizon!=3_600_000L)||
            (relativePrice&&width*horizon is not (3_600_000L or 14_400_000L))||units<=0m||now<=0m||stop<=0m||target<=0m||
            side*(now-stop)<=0m||side*(target-now)<=0m||credit<=0m||debit<credit||
            roundTrip<0m||fundingCeiling<0m||penalty<0m||bars.Length<16||
            bars.Any(b=>b.CloseAt>=at||!Valid(b,width))||
            bars.Zip(bars.Skip(1),(a,b)=>a.CloseAt<b.CloseAt).Any(ok=>!ok))return null;
        if(heldLiquidationQuotePnl.HasValue&&(execution is not null||roundTrip!=0m||fundingCeiling!=0m))return null;
        if(execution is not null&&(execution.Credit!=credit||execution.Debit!=debit||
            Math.Abs(execution.StationaryDebitEur-roundTrip)>.000000001m))return null;
        if(Features(bars,bars.Length-1,side) is not { } current)return null;
        // Exact same sample support for unconditional and contextual hypotheses.
        var rows=new List<Row>();
        decimal Money(decimal v)
        {
            decimal change=side*units*(v-now);
            return heldLiquidationQuotePnl is decimal pnl?
                NativeHeldIncrementalValue.IncrementalConverted(pnl,change,credit,debit):
                change*(change>=0m?credit:debit);
        }
        for(int i=5;i+horizon<bars.Length;i++)
        {
            if(Features(bars,i,side) is not { } old||
                Enumerable.Range(i+1,horizon).Any(j=>bars[j-1].CloseAt!=bars[j].OpenAt))continue;
            decimal Scale(decimal v)=>relativePrice?now*v/bars[i].Close:now+(v-bars[i].Close)*current.Scale/old.Scale;
            decimal low=0m,high=0m,fav=0m,adv=0m,lowPrice=now,highPrice=now;int kind=0,steps=0;
            for(int j=i+1;j<=i+horizon;j++)
            {
                var b=bars[j];decimal o=Scale(b.Open),h=Scale(b.High),l=Scale(b.Low),c=Scale(b.Close);
                if(l<=0m)return null; // never discard an invalid adverse projection
                bool s=side>0?l<=stop:h>=stop,t=side>0?h>=target:l<=target;
                bool gapStop=side*(o-stop)<=0m,gapTarget=side*(target-o)<=0m;
                steps++;
                if(gapStop){lowPrice=highPrice=o;low=high=Money(o);kind=1;}
                else if(gapTarget){lowPrice=highPrice=target;low=high=Money(target);kind=2;}
                else if(s&&t){lowPrice=stop;highPrice=target;low=Money(stop);high=Money(target);kind=3;}
                else if(s){lowPrice=highPrice=stop;low=high=Money(stop);kind=1;}
                else if(t){lowPrice=highPrice=target;low=high=Money(target);kind=2;}
                else {lowPrice=highPrice=c;low=high=Money(c);fav=Math.Max(fav,Money(side>0?h:l));adv=Math.Min(adv,Money(side>0?l:h));}
                if(kind!=0){fav=Math.Max(fav,Math.Max(0m,high));adv=Math.Min(adv,Math.Min(0m,low));break;}
            }
            long through=bars[i+horizon].CloseAt;
            rows.Add(new(bars[i].CloseAt/86_400_000L,through,old,low,high,kind,fav,adv,steps*width/60_000m,
                execution?.ExecutableNet(side*units*(lowPrice-now),fundingCeiling),
                execution?.ExecutableNet(side*units*(highPrice-now),fundingCeiling)));
            i+=horizon-1;
        }
        var groups=rows.GroupBy(x=>x.Day).ToArray();
        if(rows.Count<8||groups.Length<2)return null;
        var count=groups.ToDictionary(g=>g.Key,g=>g.Count());
        decimal W(Row x,bool context)=>(context?1m/(1m+Distance(x.Context,current)):1m)/count[x.Day];
        bool contextual=mode=="CONTEXT";
        decimal mass=rows.Sum(x=>W(x,contextual)),unconditional=rows.Sum(x=>W(x,false));
        decimal Mean(Func<Row,decimal> f,bool conditional)=>rows.Sum(x=>W(x,conditional)*f(x))/(conditional?rows.Sum(x=>W(x,true)):unconditional);
        decimal Average(Func<Row,decimal> f)=>rows.Sum(x=>W(x,contextual)*f(x))/mass;
        var dayMass=groups.Select(g=>g.Sum(x=>W(x,contextual))).ToArray();
        decimal effective=mass*mass/dayMass.Sum(x=>x*x);
        decimal Error(Func<Row,decimal> f,decimal mean)
        {
            var daily=groups.Select(g=>(Weight:g.Sum(x=>W(x,contextual)),Value:g.Sum(x=>W(x,contextual)*f(x))/g.Sum(x=>W(x,contextual)))).ToArray();
            return (decimal)Math.Sqrt((double)(daily.Sum(d=>d.Weight*(d.Value-mean)*(d.Value-mean))/mass/Math.Max(1m,effective-1m)));
        }
        decimal gross=Average(x=>x.Low),upper=Average(x=>x.High),cost=roundTrip+fundingCeiling;
        decimal baseGross=Mean(x=>x.Low,false);
        decimal lower=gross-penalty*Error(x=>x.Low,gross);
        decimal tailMass=0m,tail=0m;
        foreach(var x in rows.OrderBy(x=>x.Low))
        {decimal weight=Math.Min(W(x,contextual),mass*.1m-tailMass);if(weight<=0m)break;tail+=weight*(x.Low-cost);tailMass+=weight;}
        var legacy=new NativeEurPayoff(rows.Count,groups.Length,gross,lower,gross-cost,lower-cost,
            Average(x=>x.Low>cost?1m:0m),rows.Min(x=>x.Low)-cost,rows.Max(x=>x.High)-cost)
        {Cohort="REALIZABLE_SURFACE_"+mode+(relativePrice?"_RELATIVE_PRICE":"")+"_CONDITIONAL_PRICE_PROXY_COST_CEILING_NOT_SETTLEMENT",
         LatestEligibleObservationAt=rows.Max(x=>x.Through),EffectiveObservationDays=effective,
         ExpectedShortfallEur=tailMass>0m?tail/tailMass:null,
         OpportunitySurface=new(relativePrice?(width==900_000L?"M15x":"H1x")+horizon:(width==900_000L?"M15x4":"H1x1"),rows.Count,groups.Length,effective,
            contextual?1m:0m,Average(x=>x.Kind==2?1m:0m),Average(x=>x.Kind==1?1m:0m),
            Average(x=>x.Kind==3?1m:0m),Average(x=>x.Kind==0?1m:0m),
            upper,upper+penalty*Error(x=>x.High,upper),Average(x=>x.Favorable),Average(x=>x.Adverse),
            Average(x=>x.Minutes),roundTrip,fundingCeiling,baseGross,baseGross-cost)};
        if(heldLiquidationQuotePnl.HasValue)return legacy with {Cohort="HELD_INCREMENTAL_CONDITIONAL_PRICE_ONLY_NOT_NET_SETTLEMENT"};
        if(execution is null)return legacy;
        decimal Net(Row x)=>x.ExecutableLow!.Value;
        decimal Delta(Row x)=>Net(x)-(x.Low-cost);
        decimal mean=Average(Net),netLower=mean-penalty*Error(Net,mean);
        decimal netTailMass=0m,netTail=0m;
        foreach(var x in rows.OrderBy(Net))
        {
            decimal weight=Math.Min(W(x,contextual),mass*.1m-netTailMass);
            if(weight<=0m)break;
            netTail+=weight*Net(x);netTailMass+=weight;
        }
        // Retain original signed-converted GROSS price proxy and barrier
        // samples; only the monetary NET mapping is changed in this ablation.
        return legacy with {NetMeanEur=mean,NetLowerEur=netLower,
            ObservedPositiveNetFraction=Average(x=>Net(x)>0m?1m:0m),
            NetWorstEur=rows.Min(Net),NetBestEur=rows.Max(x=>x.ExecutableHigh!.Value),
            ExpectedShortfallEur=netTailMass>0m?netTail/netTailMass:null,
            Cohort=legacy.Cohort+"/EXECUTABLE_FX_FIXED_CURRENT_FEES",
            OpportunitySurface=legacy.OpportunitySurface! with {UnconditionalNetAfterCeilingEur=Mean(Net,false)},
            FxProjection=new(legacy.NetMeanEur,legacy.NetLowerEur,mean,netLower,
                Average(x=>Math.Abs(Delta(x))>.000000001m?1m:0m),
                Average(x=>Net(x)>0m&&x.Low-cost<=0m?1m:0m),Average(Delta),
                rows.Min(Delta),rows.Max(Delta),rows.Count,execution.PriceDragQuote,
                execution.SeparateFeesEur,fundingCeiling)};
    }
    static NativeClosedMarketBar[]? OperationalHistory(Ucp1MarketFrame m,NativeBarTimeframe tf,long at,NativeTimeframeSourceSeries[]? information)
    {
        var anchor=NativeEconomicMechanisms.Window(m,tf,at);
        if(information is null||anchor is null)return null;
        var lanes=information.Where(s=>s.Symbol==m.Symbol&&s.Timeframe==tf).ToArray();
        if(lanes.Length!=1||!NativeComplementaryTimeframes.Valid(lanes[0],at)||lanes[0].Bars.Length==0)return null;
        var bars=lanes[0].Bars.Select(x=>x.Bar).ToArray();
        // Preserve the executable decision anchor, but do not require all
        // earlier session gaps to disappear. FromBars rejects gap-crossing labels.
        return bars[^1]==anchor.Bars[^1]?bars:null;
    }
    internal static NativeEurPayoff? Estimate(Ucp1MarketFrame m,long at,int side,decimal units,
        decimal stop,decimal target,decimal roundTrip,decimal carry,string mode,decimal penalty,decimal? longCarry=null,decimal? nearCarry=null,NativeExecutableFxProjection? execution=null,NativeTimeframeSourceSeries[]? information=null)
    {
        if(mode=="LEGACY_PATH")return NativeEconomicMechanisms.AsymmetricPathPayoff(m,at,side,units,roundTrip+carry,stop,target);
        if(mode=="MULTI_RELATIVE_MATCHED_EXECUTABLE"&&execution is null)return null;
        if(mode is "MULTI_RELATIVE" or "MULTI_RELATIVE_ADAPTIVE" or "MULTI_RELATIVE_MATCHED" or "MULTI_RELATIVE_MATCHED_EXECUTABLE")
            return RelativeHorizon(m,at,side,units,stop,target,roundTrip,carry,longCarry,penalty,
                mode is "MULTI_RELATIVE_MATCHED" or "MULTI_RELATIVE_MATCHED_EXECUTABLE",nearCarry,execution);
        if(m.ClosedBars?.DecisionAt!=at||m.Quote.At!=at)return null;
        decimal now=side>0?m.Quote.Bid:m.Quote.Ask;
        foreach(var tf in new[]{NativeBarTimeframe.M15,NativeBarTimeframe.H1})
        {
            var w=m.EconomicTransitionWindows?.Where(x=>x.Timeframe==tf&&x.Ready&&x.Bars.All(b=>b.CloseAt<at))
                .OrderByDescending(x=>x.Bars.Length).FirstOrDefault()??NativeEconomicMechanisms.Window(m,tf,at);
            var bars=OperationalHistory(m,tf,at,information)??w?.Bars;
            if(bars is null)continue;
            long width=NativeClosedMarketContext.Duration(tf);
            var p=FromBars(bars,at,width,(int)(3_600_000L/width),now,side,units,stop,target,
                m.Quote.EurCredit,m.Quote.EurDebit,roundTrip,carry,mode,penalty,execution:execution);
            if(p is not null)return p; // fixed resolution priority, never choose the better result
        }
        return null;
    }
    internal static NativeHeldHorizonValue[] Remaining(Ucp1MarketFrame m,long at,int side,decimal units,
        decimal entry,decimal exitSlippage,decimal stop,decimal target,decimal penalty,string? scenario,string? positionId=null,long? opened=null,NativeTimeframeSourceSeries[]? information=null,bool operationalFunding=false)
    {
        if(m.ClosedBars?.DecisionAt!=at||m.Quote.At!=at||entry<=0m||exitSlippage<0m||side is not (1 or -1)||units<=0m)
            return Array.Empty<NativeHeldHorizonValue>();
        var q=m.Quote;decimal now=side>0?q.Bid:q.Ask;
        if(!q.HasExecutableMonetaryOperands()||
            NativeExecutableEconomics.ExecutableExitPriceOrUnknown(now,side,exitSlippage) is not decimal exit)
            return Array.Empty<NativeHeldHorizonValue>();
        decimal pnl=side*units*(exit-entry);
        var values=new List<NativeHeldHorizonValue>();
        foreach(long span in new[]{3_600_000L,14_400_000L})
            foreach(var tf in new[]{NativeBarTimeframe.M15,NativeBarTimeframe.H1})
            {
                var w=m.EconomicTransitionWindows?.Where(x=>x.Timeframe==tf&&x.Ready&&x.Bars.All(b=>b.CloseAt<at))
                    .OrderByDescending(x=>x.Bars.Length).FirstOrDefault()??NativeEconomicMechanisms.Window(m,tf,at);
                var bars=OperationalHistory(m,tf,at,information)??w?.Bars;
                if(bars is null)continue;
                long width=NativeClosedMarketContext.Duration(tf);
                var p=FromBars(bars,at,width,(int)(span/width),now,side,units,stop,target,q.EurCredit,q.EurDebit,
                    0m,0m,"CONTEXT",penalty,true,heldLiquidationQuotePnl:pnl);
                if(p is not {LatestEligibleObservationAt:long through,OpportunitySurface:{ } receipt}||through>=at)continue;
                // The historical explicitly selected funding domain is unchanged.
                // Only the operational consumer selects actual authority first.
                if(operationalFunding&&scenario is not null)throw new ArgumentException("OPERATIONAL_FUNDING_EXPLICIT_SCENARIO");
                var selectedFunding=operationalFunding?
                    NativePortfolioFunding.OperationalOfferDebit(m,side,units,at,at+span,positionId,opened):null;
                decimal? cap=operationalFunding?selectedFunding!.Debit:
                    positionId is not null&&opened is long original?
                        NativePortfolioFunding.EconomicOfferDebit(m,side,units,at,scenario,at+span,positionId,original):
                        NativePortfolioFunding.OfferDebit(m,side,units,at,scenario,at+span);
                values.Add(new NativeHeldHorizonValue(receipt.Resolution,through,receipt.Samples,receipt.Days,p.GrossLowerEur,
                    receipt.OptimisticGrossUpperEur,cap){OperationalFundingScenarioId=selectedFunding?.ScenarioId,
                    OperationalFundingAuthority=selectedFunding});
                break; // fixed resolution priority, never select by estimated payoff
            }
        return values.ToArray();
    }
    // Preserve observed percentage paths instead of rescaling their past
    // amplitudes by a current volatility ratio. Both horizons use the same
    // current executable-side anchor (constant spread proxy). No future
    // financing is imputed; the long horizon NET is null without a ceiling.
    static NativeEurPayoff? RelativeHorizon(Ucp1MarketFrame m,long at,int side,decimal units,
        decimal stop,decimal target,decimal roundTrip,decimal carry,decimal? longCarry,decimal penalty,
        bool matched=false,decimal? nearCarry=null,NativeExecutableFxProjection? execution=null)
    {
        if(m.ClosedBars?.DecisionAt!=at||m.Quote.At!=at)return null;
        decimal now=side>0?m.Quote.Bid:m.Quote.Ask;
        NativeEurPayoff? Horizon(long span,decimal cost,decimal ceiling)
        {
            foreach(var tf in new[]{NativeBarTimeframe.M15,NativeBarTimeframe.H1})
            {
                var w=m.EconomicTransitionWindows?.Where(x=>x.Timeframe==tf&&x.Ready&&x.Bars.All(b=>b.CloseAt<at))
                    .OrderByDescending(x=>x.Bars.Length).FirstOrDefault()??NativeEconomicMechanisms.Window(m,tf,at);
                if(w is null)continue;
                long width=NativeClosedMarketContext.Duration(tf);
                var p=FromBars(w.Bars,at,width,(int)(span/width),now,side,units,stop,target,
                    m.Quote.EurCredit,m.Quote.EurDebit,cost,ceiling,"CONTEXT",penalty,true,execution);
                if(p is not null)return p;
            }
            return null;
        }
        // New registered ablation: each candidate horizon needs its own
        // witnessed funding ceiling. No 1h profitability prerequisite, no
        // addition of overlapping forecasts, no implied time exit.
        if(matched)
        {
            var nearFunded=nearCarry is decimal n?Horizon(3_600_000L,roundTrip,n):null;
            var farFunded=longCarry is decimal f?Horizon(14_400_000L,roundTrip,f):null;
            var selected=SelectMatchedHorizon(nearFunded,farFunded,at);
            if(execution is null||selected is null||selected.FxProjection is not { } comparison)return selected;
            var nearOld=nearFunded?.FxProjection?.LegacyNetLowerEur;
            var farOld=farFunded?.FxProjection?.LegacyNetLowerEur;
            var legacySelected=farOld.HasValue&&(!nearOld.HasValue||farOld.Value>nearOld.Value)?farFunded:nearFunded;
            return selected with {FxProjection=comparison with {
                LegacySelectedResolution=legacySelected?.OpportunitySurface?.Resolution,
                LegacySelectedNetLowerEur=legacySelected?.FxProjection?.LegacyNetLowerEur,
                LegacySelectedGrossLowerEur=legacySelected?.GrossLowerEur,
                NearFundingKnown=nearCarry.HasValue,FarFundingKnown=longCarry.HasValue,
                NearSupported=nearFunded is not null,FarSupported=farFunded is not null,
                FarOnlyPositive=farFunded is {GrossLowerEur:>0m,NetLowerEur:>0m}&&
                    nearFunded is not {GrossLowerEur:>0m,NetLowerEur:>0m}}};
        }
        var near=Horizon(3_600_000L,roundTrip,carry);
        if(near is null)return null;
        // A gross-only long horizon is explicitly not an expected NET.
        var far=Horizon(14_400_000L,0m,0m);
        decimal? farNet=far is not null&&longCarry is decimal known?far.GrossMeanEur-roundTrip-known:null;
        decimal? farLower=far is not null&&longCarry is decimal cap?far.GrossLowerEur-roundTrip-cap:null;
        // Different horizons are not additive or independent. Keep the 1h
        // gross/net gate; when the 4h ceiling is known, use the smaller
        // supported monetary lower estimate as an allocation sensitivity.
        decimal utility=farLower.HasValue?Math.Max(0m,Math.Min(near.NetLowerEur,farLower.Value)):near.NetLowerEur;
        return near with {MultiHorizonSurface=new(near.OpportunitySurface!,far?.OpportunitySurface,
            far?.GrossMeanEur,far?.GrossLowerEur,longCarry,farNet,farLower,utility,
            "PRICE_RELATIVE_PATHS_CONSTANT_SPREAD_ONE_ROUND_TRIP_COST_CENTRAL_FUNDING_UNKNOWN_NO_TIME_EXIT")};
    }
    // The inputs are independently evaluated, fully funded conditional
    // horizon proxies. Both must be mature at the decision clock. This is
    // one preregistered selection hypothesis, not independent confirmation.
    public static NativeEurPayoff? SelectMatchedHorizon(NativeEurPayoff? nearFunded,
        NativeEurPayoff? farFunded,long at)
    {
        bool Known(NativeEurPayoff? p)=>p?.LatestEligibleObservationAt is long t&&t<at;
        var near=Known(nearFunded)?nearFunded:null;
        var far=Known(farFunded)?farFunded:null;
        if(far is not null&&(near is null||far.NetLowerEur>near.NetLowerEur))
            return far with {Cohort=far.Cohort+"/MATCHED_H4"};
        return near is null?null:near with {Cohort=near.Cohort+"/MATCHED_H1"};
    }
}
