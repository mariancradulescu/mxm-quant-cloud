using Mxm.Core;

internal static class NativeComplementarySourceChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long day=86_400_000L;const long at=10*day;
        var rows=Enumerable.Range(0,72).Select(i=>
        {
            decimal x=i%7-3m,y=i%5-2m;
            return new NativeSourceObservation(day+(i/18)*day+i%18*1000,
                day+(i/18)*day+i%18*1000+1,new[]{x,y,2m*y,x,0m,x,y},x+2m*y,4m,2m);
        }).ToArray();
        var target=new[]{1m,2m,4m,1m,0m,1m,2m};
        var baseline=NativeComplementarySources.Estimate(rows,target,at,0)!;
        var richer=NativeComplementarySources.Estimate(rows,target,at,7)!;
        check(baseline.Rank==1&&richer.Rank==2&&richer.RedundantFeatures.Length==5,
            "complementary regression removes constant and linearly redundant source columns");
        check(richer.ValidationLoss<baseline.ValidationLoss,
            "independent source improves chronological prediction loss in a synthetic known relation");
        var repeated=NativeComplementarySources.Estimate(rows,target,at,4)!;
        check(Math.Abs(repeated.Mean-richer.Mean)<.00000001m,
            "duplicating a complementary source does not multiply its prediction or evidence");
        NativeSourceDayLoss[] localDays=Array.Empty<NativeSourceDayLoss>(),peerDays=Array.Empty<NativeSourceDayLoss>();
        var localFit=NativeComplementarySources.Estimate(rows,target,at,0,captureValidation:x=>localDays=x)!;
        var peerFit=NativeComplementarySources.Estimate(rows,target,at,4,captureValidation:x=>peerDays=x)!;
        check(localDays.Length==2&&localDays.Select(d=>d.Day).SequenceEqual(peerDays.Select(d=>d.Day))&&
            Math.Abs(localDays.Average(d=>d.SquaredError)-localFit.ValidationLoss)<.00000001m,
            "adaptive validation captures exactly the matured common day-balanced loss");
        var localCandidate=new NativeSourceCandidate(0,localFit,localDays.Select(d=>d with {SquaredError=4m}).ToArray());
        var stable=new NativeSourceCandidate(4,peerFit,peerDays.Select(d=>d with {SquaredError=2m}).ToArray());
        var unstable=stable with {Validation=new[]{peerDays[0] with {SquaredError=0m},peerDays[1] with {SquaredError=5m}}};
        check(NativeComplementarySources.SelectAdaptive(new[]{localCandidate,stable}).Mask==4,
            "paired consistent earlier improvement admits an adaptive peer model");
        check(NativeComplementarySources.SelectAdaptive(new[]{localCandidate,unstable}).Mask==0,
            "single-day improvement cannot conceal adverse paired day under the one-SE heuristic");
        check(NativeComplementarySources.SelectAdaptive(new[]{localCandidate,stable with {Mask=7},stable}).Mask==4,
            "equal adaptive gains prefer fewer feature blocks regardless of enumeration order");
        bool unpaired=false;
        try{NativeComplementarySources.SelectAdaptive(new[]{localCandidate,stable with
            {Validation=stable.Validation.Reverse().ToArray()}});}
        catch(ArgumentException){unpaired=true;}
        check(unpaired,"adaptive source selection refuses nonaligned validation days");
        var future=rows[0] with {At=at-1,AvailableAt=at,Outcome=10000m};
        var unchanged=NativeComplementarySources.Estimate(rows.Append(future),target,at,7)!;
        check(System.Text.Json.JsonSerializer.Serialize(unchanged)==System.Text.Json.JsonSerializer.Serialize(richer),
            "complementary predictor excludes equal-clock and future outcomes before fitting");
        check(NativeComplementarySources.Estimate(rows.Take(18),target,at,7) is null,
            "thin source history cannot fabricate chronological residual support");
        bool duplicate=false;
        try{NativeComplementarySources.Estimate(rows.Append(rows[0]),target,at,7);}
        catch(ArgumentException){duplicate=true;}
        check(duplicate,"duplicate source state cannot increase effective support");
        var series=Enumerable.Range(0,9).Select(s=>new NativeSourceSeries("S"+s,"CLASS"+(s/3),
            Enumerable.Range(0,150).Select(i=>
            {
                long close=day+i*3_600_000L;decimal open=100m+i*.01m;
                decimal move=((i*3+s*5)%11-5)*.02m;
                return new NativeClosedMarketBar(close-3_600_000L,close,open,open+Math.Max(0m,move)+.1m,
                    open+Math.Min(0m,move)-.1m,open+move,100+i%7*10);
            }).ToArray())).ToArray();
        long clock=series[0].Bars[^2].CloseAt+1;
        var observed=NativeComplementarySources.Observations(series,"S0",clock,1);
        check(observed is {Rows.Length:>30}&&observed.Value.Rows.All(r=>r.AvailableAt<clock),
            "complementary sources align local and classified peers before completed labels");
        var replaced=series.Select(s=>s with {Bars=s.Bars.Select(b=>b.CloseAt>=clock?b with {Close=999m}:b).ToArray()}).ToArray();
        var after=NativeComplementarySources.Observations(replaced,"S0",clock,1);
        check(observed.HasValue&&after.HasValue&&observed.Value.Target.SequenceEqual(after.Value.Target)&&
            observed.Value.Range==after.Value.Range&&System.Text.Json.JsonSerializer.Serialize(observed.Value.Rows)==
                System.Text.Json.JsonSerializer.Serialize(after.Value.Rows),
            "unobserved future bars cannot alter peer features or training paths");
        check(NativeComplementarySources.Observations(series.Select(s=>s with {AssetClass=null}).ToArray(),"S0",clock,1) is null,
            "missing official class never becomes an invented peer relationship");
        var closed=NativeComplementarySources.ClosedSeries(series,clock);
        var market=Cpe1IntegratedEconomicChecks.Frame(clock-300_000L,clock,100m,false).Markets[0]
            with {Symbol="S0",ClosedBars=new(clock,Array.Empty<NativeBarWindow>())};
        var first=NativeComplementarySources.Forecast(market,new(clock,new[]{market}){ContextualH1Sources=closed},clock,7);
        var next=market with {ClosedBars=new(clock+1000,Array.Empty<NativeBarWindow>())};
        check(first is not null&&ReferenceEquals(first,NativeComplementarySources.Forecast(next,
            new(clock+1000,new[]{next}){ContextualH1Sources=closed},clock+1000,7)),
            "identical immutable information context reuses predictions without caching prices or capital");
        check(NativeComplementarySources.Forecast(market,new(clock,new[]{market}){ContextualH1Sources=series},clock,7) is null,
            "a future-containing informational frame is rejected before any cached prediction");
    }
}
