using Mxm.Core;

// XIX-A Wave 1 adversarial witnesses for the continuation decision rule
// (including audit MAI-3 corrections B1 and B2).
internal static class NativeContinuationDecisionChecks
{
    internal static void Run(Action<bool,string> check)
    {
        long[] days=Enumerable.Range(1,12).Select(i=>(long)i).ToArray();
        decimal[] ones=Enumerable.Repeat(1m,12).ToArray();
        // (c) Persistent regimes: positive mean, wide HAC interval straddling zero.
        var uncertain=NativeRobustEconomicUtility.Evaluate(days.Select(d=>d<=6?3m:-2.5m).ToArray(),ones,days,300m,true);
        decimal? upper=NativeContinuationDecision.UpperMeanEur(uncertain);
        check(uncertain.MeanEur>0m&&uncertain.LowerMeanEur<0m&&upper is >0m,
            "XIX-A witness operands: positive mean, negative 95% lower bound, positive upper bound");
        check(upper!.Value-uncertain.MeanEur==uncertain.MeanEur-uncertain.LowerMeanEur,
            "XIX-A upper bound uses the same 1.645 HAC width as the lower bound (symmetric)");
        check(!NativeContinuationDecision.EconomicCloseRequired(uncertain,true)&&
            NativeContinuationDecision.Rule(uncertain,true)==NativeContinuationDecision.RuleSymmetricUpper,
            "XIX-A witness (c): positive mean, negative lower and positive upper bound is HELD under the symmetric rule");
        check(NativeContinuationDecision.EconomicCloseRequired(uncertain,false),
            "XIX-A legacy control: the re-applied entry lower-bound barrier would close the same trade");
        var negative=NativeRobustEconomicUtility.Evaluate(days.Select(d=>d%2==0?-2m:-3m).ToArray(),ones,days,300m,true);
        check(NativeContinuationDecision.UpperMeanEur(negative) is <0m&&NativeContinuationDecision.EconomicCloseRequired(negative,true)&&
            NativeContinuationDecision.EconomicCloseRequired(negative,false),
            "XIX-A witness 2: open trade with upper bound below zero is CLOSED under both rules");
        // MAI-3 B2 (reversed former witness): undefined SE falls back to legacy -> CLOSE.
        var single=NativeRobustEconomicUtility.Evaluate(new[]{-5m,-4m},new[]{1m,1m},new long[]{1,1},300m,true);
        check(single.LowerMeanEur==decimal.MinValue&&NativeContinuationDecision.UpperMeanEur(single) is null&&
            NativeContinuationDecision.Rule(single,true)==NativeContinuationDecision.RuleUndefinedFallback&&
            NativeContinuationDecision.EconomicCloseRequired(single,true)&&NativeContinuationDecision.EconomicCloseRequired(single,false),
            "MAI-3 B2 witness (a): undefined standard error falls back to the legacy rule and CLOSES");
        // MAI-3 B2 witness (b): the auditor's exact all-negative single-day cases.
        var a5875=NativeRobustEconomicUtility.Evaluate(new[]{-50m,-55m,-60m,-70m},Enumerable.Repeat(1m,4).ToArray(),new long[]{1,1,1,1},300m,true);
        var a2925=NativeRobustEconomicUtility.Evaluate(new[]{-290m,-295m},new[]{1m,1m},new long[]{1,1},300m,true);
        check(a5875.MeanEur==-58.75m&&a2925.MeanEur==-292.5m&&a5875.PositiveProbability==0m&&a2925.PositiveProbability==0m&&
            NativeContinuationDecision.EconomicCloseRequired(a5875,true)&&NativeContinuationDecision.EconomicCloseRequired(a2925,true),
            "MAI-3 B2 witness (b): all-negative single-day scenarios (mean -58.75 and -292.5 EUR) are CLOSED");
        // MAI-3 B2 witness (b): all-negative, high dispersion, upper bound >= 0 -> CLOSE.
        long[] d8=Enumerable.Range(1,8).Select(i=>(long)i).ToArray();
        var wide=NativeRobustEconomicUtility.Evaluate(new[]{-0.1m,-0.2m,-0.1m,-0.3m,-0.1m,-0.2m,-0.1m,-120m},Enumerable.Repeat(1m,8).ToArray(),d8,300m,true);
        check(wide.PositiveProbability==0m&&wide.MeanEur<0m&&NativeContinuationDecision.UpperMeanEur(wide) is >=0m&&
            NativeContinuationDecision.Rule(wide,true)==NativeContinuationDecision.RuleAllNegative&&NativeContinuationDecision.EconomicCloseRequired(wide,true),
            "MAI-3 B2: all-negative high-dispersion scenarios are CLOSED even when the upper bound is not below zero");
        var ruin=NativeRobustEconomicUtility.Evaluate(new[]{-300m,2m,1m,2m,1m,2m},Enumerable.Repeat(1m,6).ToArray(),new long[]{1,2,3,4,5,6},300m,true);
        check(ruin.MeanEur<0m&&ruin.PositiveProbability>0m&&NativeContinuationDecision.EconomicCloseRequired(ruin,true),
            "MAI-3: an insolvent tail with a negative mean is CLOSED under the symmetric rule");
        check(NativeContinuationDecision.HoldComparisonValueEur(uncertain,true)==upper.Value&&
            NativeContinuationDecision.HoldComparisonValueEur(uncertain,false)==uncertain.LowerMeanEur,
            "XIX-A release must strictly dominate the hold upper bound; legacy compares the lower bound");
        // MAI-3 B1 witness (d): overflow inputs are inert, never summed as decimal.MaxValue.
        var extreme=new NativeEconomicUtility(decimal.MaxValue/2m+1m,-decimal.MaxValue/2m,0m,0m,0d,0d,2,2);
        var sentinel=new NativeEconomicUtility(-58.75m,decimal.MinValue,-70m,0m,0d,double.NegativeInfinity,1,4);
        bool threw=false;decimal sum=0m;
        try
        {
            sum=NativeContinuationDecision.HoldComparisonValueEur(extreme,true)+Math.Max(0m,0.5m)+
                NativeContinuationDecision.HoldComparisonValueEur(sentinel,true)+0.5m;
            sum+=NativeContinuationDecision.HoldComparisonValueEur(extreme,true)/0.01m;
        }
        catch(OverflowException){threw=true;}
        check(!threw&&NativeContinuationDecision.UpperMeanEur(extreme) is null&&NativeContinuationDecision.UpperMeanEur(sentinel) is null&&
            Math.Abs(NativeContinuationDecision.HoldComparisonValueEur(extreme,true))<=NativeContinuationDecision.MonetaryOperandBound&&
            Math.Abs(NativeContinuationDecision.HoldComparisonValueEur(sentinel,true))<=NativeContinuationDecision.MonetaryOperandBound,
            "MAI-3 B1 witness (d): overflow inputs produce bounded comparison values and zero OverflowException");
    
        // MAI-4 B2: knife-edge bypasses. Budget/material operands of a flat 300 EUR book.
        decimal budget300=NativeContinuationDecision.RemainingDdBudgetEur(300m,300m);
        decimal material300=NativeContinuationDecision.MaterialTailLossEur(300m);
        bool Close(NativeEconomicUtility u,decimal[] nets)=>NativeContinuationDecision.EconomicCloseRequired(u,true,
            NativeContinuationDecision.TailCvar10Eur(nets,Enumerable.Repeat(1m,nets.Length).ToArray()),budget300,true,material300);
        string RuleOf(NativeEconomicUtility u,decimal[] nets)=>NativeContinuationDecision.Rule(u,true,
            NativeContinuationDecision.TailCvar10Eur(nets,Enumerable.Repeat(1m,nets.Length).ToArray()),budget300,true,material300);
        check(budget300==90m&&material300==30m,"MAI-4 B2: remaining DD budget to 30% is 90 EUR and material tail loss 30 EUR on a flat 300 EUR book");
        // (ii) -299.99 instead of -300, mean -98.66, upper > 0.
        decimal[] nearRuin={-299.99m,-1m,5m};
        var r2b=NativeRobustEconomicUtility.Evaluate(nearRuin,new[]{1m,1m,1m},new long[]{1,2,3},300m,true);
        decimal? cvarNear=NativeContinuationDecision.TailCvar10Eur(nearRuin,new[]{1m,1m,1m});
        check(Math.Round(r2b.MeanEur,2)==-98.66m&&r2b.PositiveProbability>0m&&NativeContinuationDecision.UpperMeanEur(r2b) is >0m&&
            !double.IsNegativeInfinity(r2b.ExpectedLog)&&cvarNear==-299.99m&&Close(r2b,nearRuin)&&
            RuleOf(r2b,nearRuin)==NativeContinuationDecision.RuleTailRiskDdBudget,
            "MAI-4 B2 (ii): mean -98.66 with a -299.99 tail (solvent by 0.01) is CLOSED by the CVaR10 / remaining DD budget rule");
        decimal[] nearRuin4={-299.99m,-1m,5m,2m};
        var r2c=NativeRobustEconomicUtility.Evaluate(nearRuin4,Enumerable.Repeat(1m,4).ToArray(),new long[]{1,2,3,4},300m,true);
        check(r2c.MeanEur<0m&&Close(r2c,nearRuin4),"MAI-4 B2: -299.99 tail over 4 days is CLOSED");
        // (i) one +0.01 scenario: auditor core R1b and R1c, plus the engine-shaped WIDE distribution (mean -13.67).
        decimal[] r1bNets={-0.1m,-0.1m,-0.1m,-0.1m,-0.1m,-0.1m,-0.1m,-120m,0.01m};
        var r1b=NativeRobustEconomicUtility.Evaluate(r1bNets,Enumerable.Repeat(1m,9).ToArray(),Enumerable.Range(1,9).Select(x=>(long)x).ToArray(),300m,true);
        decimal[] r1cNets={-60m,-0.5m,-0.5m,-0.5m,0.01m};
        var r1c=NativeRobustEconomicUtility.Evaluate(r1cNets,Enumerable.Repeat(1m,5).ToArray(),new long[]{1,2,3,4,5},300m,true);
        check(r1b.MeanEur<0m&&r1b.PositiveProbability>0m&&NativeContinuationDecision.UpperMeanEur(r1b) is >0m&&Close(r1b,r1bNets)&&
            r1c.MeanEur<0m&&r1c.PositiveProbability>0m&&NativeContinuationDecision.UpperMeanEur(r1c) is >0m&&Close(r1c,r1cNets),
            "MAI-4 B2 (i): negative-mean distributions re-opened by one +0.01 scenario (R1b, R1c) are CLOSED");
        decimal[] wideEps=Enumerable.Range(0,12).Select(i=>i==0?0.01m:i<9?-0.0454545454545454545454545454m:-54.545454545454545454545454546m).ToArray();
        long[] wideDays=Enumerable.Range(0,12).Select(i=>i<9?1L:i-7).ToArray();
        var wideE=NativeRobustEconomicUtility.Evaluate(wideEps,Enumerable.Repeat(1m,12).ToArray(),wideDays,299.99090909090909090909090909m,true);
        decimal? cvarWide=NativeContinuationDecision.TailCvar10Eur(wideEps,Enumerable.Repeat(1m,12).ToArray());
        check(Math.Round(wideE.MeanEur,2)==-13.67m&&wideE.PositiveProbability>0m&&NativeContinuationDecision.UpperMeanEur(wideE) is >0m&&
            cvarWide is decimal cw&&cw< -30m&&cw> -90m&&Close(wideE,wideEps),
            "MAI-4 B2 (i): engine bypass mean -13.67 with one +0.01 scenario (CVaR10 -54.55) is CLOSED");
        // W1 stays HELD with tail operands supplied; mild negative mean with small tail stays HELD.
        decimal[] w1=days.Select(d=>d<=6?3m:-2.5m).ToArray();
        check(!Close(uncertain,w1),"MAI-4 B2: W1 (mean +0.215, lower -1.7735, upper +2.2036) is still HELD with tail operands");
        decimal[] mild={-10m,10m,-10m,10m,-10m,10m,-10m,10m,-10.5m};
        var w6=NativeRobustEconomicUtility.Evaluate(mild,Enumerable.Repeat(1m,9).ToArray(),Enumerable.Range(1,9).Select(x=>(long)x).ToArray(),300m,true);
        check(w6.MeanEur<0m&&NativeContinuationDecision.UpperMeanEur(w6) is >0m&&!Close(w6,mild),
            "MAI-4 B2: negative mean with a small tail (CVaR10 -10.5) and positive upper bound stays HELD");
        // Missing tail operands or unknown budget never authorise holding a negative mean by the symmetric upper rule.
        check(NativeContinuationDecision.EconomicCloseRequired(r2b,true,null,budget300,true,material300)&&
            NativeContinuationDecision.Rule(r2b,true,null,budget300,true,material300)==NativeContinuationDecision.RuleMissingTailOperandsFallback,
            "MAI-4 B2: missing tail operands fall back to the legacy rule (CLOSE for -98.66)");
        check(NativeContinuationDecision.RemainingDdBudgetEur(null,300m)==0m&&NativeContinuationDecision.RemainingDdBudgetEur(250m,300m)==40m&&
            NativeContinuationDecision.RemainingDdBudgetEur(200m,300m)==0m&&NativeContinuationDecision.MaterialTailLossEur(null)==0m,
            "MAI-4 B2: budget arithmetic and conservative fallback");
        // Weighted CVaR, decimal safety, overflow safety.
        check(NativeContinuationDecision.TailCvar10Eur(new[]{-100m,0m,10m},new[]{0.05m,0.05m,0.9m})==-50m&&
            NativeContinuationDecision.TailCvar10Eur(new[]{-7m},new[]{1m})==-7m&&
            NativeContinuationDecision.TailCvar10Eur(new[]{-1m,1m},new[]{0m,1m}) is null&&
            NativeContinuationDecision.TailCvar10Eur(new[]{decimal.MinValue},new[]{1m}) is null&&
            NativeContinuationDecision.TailCvar10Eur(new[]{-7e28m,-7e28m},new[]{1e9m,1e9m}) is null,
            "MAI-4 B2: weighted ES10 partial mass, undefined and out-of-range operands are null, no overflow");
        bool legacySame=new[]{uncertain,negative,single,wide,ruin,r2b,r1b,wideE,w6}.All(u=>
            NativeContinuationDecision.EconomicCloseRequired(u,false)==(u.LowerMeanEur<=0m)&&
            NativeContinuationDecision.EconomicCloseRequired(u,false,-1e9m,0m,true,0m)==(u.LowerMeanEur<=0m));
        check(legacySame,"MAI-4 B2: legacy rule ignores tail operands and is unchanged");
    }
}
