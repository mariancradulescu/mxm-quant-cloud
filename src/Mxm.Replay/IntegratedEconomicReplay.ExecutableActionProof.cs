using System.Text.Json;
using Mxm.Core;
using Mxm.Cloud;
internal static partial class IntegratedEconomicReplay
{
    public static int ExecutableActionProof()
    {
        int count=0;
        void Require(bool ok,string name){if(!ok)throw new InvalidDataException(name);count++;}
        Require(NativeDirectionalEligibility.Allows(0,true,false,1)&&!NativeDirectionalEligibility.Allows(0,true,false,-1),
            "ACTION_LONG_UNAFFECTED_BY_SHORT_RESTRICTION");
        Require(!NativeDirectionalEligibility.Allows(1,true,true,1)&&!NativeDirectionalEligibility.Allows(0,null,true,1)&&
            !NativeDirectionalEligibility.Allows(0,false,true,1)&&!NativeDirectionalEligibility.Allows(0,true,true,0),
            "ACTION_AUTHENTIC_ELIGIBILITY_RETAINED");
        foreach(int mode in new[]{-1,0,1,2,3,4})
        foreach(int heldSide in new[]{-1,1})
        {
            Require(NativeDirectionalEligibility.AllowsHeldClose(mode,true,heldSide)==(mode is 0 or 1),
                "ACTION_WIRE_HELD_CLOSE_MATRIX");
            Require(NativeDirectionalEligibility.AllowsHeldClose(mode,false,heldSide)==(mode==1),
                "ACTION_EXPLICIT_CLOSE_ONLY_NOT_OPEN_ENABLEMENT");
            Require(NativeDirectionalEligibility.AllowsAcceptedPendingExecution(mode)==(mode is 0 or 2)&&
                NativeDirectionalEligibility.CancelsAcceptedPending(mode)==(mode==3),"ACTION_ACCEPTED_PENDING_MATRIX");
            Require(NativeDirectionalEligibility.AllowsReduction(mode,true,heldSide,3m,2m)==(mode is 0 or 1)&&
                !NativeDirectionalEligibility.AllowsReduction(mode,true,heldSide,3m,4m)&&
                !NativeDirectionalEligibility.AllowsReduction(mode,true,heldSide,3m,0m),"ACTION_NO_POSITION_REVERSAL");
        }
        Require(!NativeDirectionalEligibility.AllowsHeldClose(0,true,0)&&
            !NativeDirectionalEligibility.AllowsHeldClose(0,null,1),"ACTION_UNKNOWN_HELD_OR_ENABLED");
        Require(!NativeDirectionalEligibility.Allows(0,true,false,-1)&&
            NativeDirectionalEligibility.AllowsHeldClose(0,true,-1)&&
            NativeDirectionalEligibility.AllowsHeldClose(0,true,1),"ACTION_SHORT_ENTRY_RESTRICTION_NOT_EXIT");
        var support=Enumerable.Range(0,350).ToArray();
        Require(XSelectSupport(support,x=>x<170,true).SequenceEqual(Enumerable.Range(2,168)),
            "ACTION_COMPATIBLE_CAP_RECOVERS_OLDER_ELIGIBLE");
        Require(XSelectSupport(support,x=>x<170,false).Length==0,
            "ACTION_HISTORICAL_RAW_CAP_PRESERVED");
        Require(XSelectSupport(support,x=>x>=10&&x<20,true).SequenceEqual(Enumerable.Range(10,10)),
            "ACTION_NO_SYNTHETIC_SUPPORT_PADDING");
        var a=new NativeEconomicAction("X",99,100,1,1m,100m,1m,98m,105m,1000,2,ActionRecipe,new string('d',64));
        var entry=new LedgerQuote("X",200,100m,101m,1m,1m,0m,0m,1m);
        var exit=entry with{At=400,Bid=105m,Ask=106m};
        var outcome=NativeActionTargets.Settle(a,entry,exit,.5m,.25m,300,"TEST_LATER_QUOTE",-.25m,400,true,2m/3600m);
        Require(outcome.Gross==5m&&outcome.Spread==1m&&outcome.Slippage==.75m&&outcome.Net==3m,
            "ACTION_LITERAL_EXECUTABLE_PRICE_COST_AND_SIGNED_FUNDING");
        Require(!outcome.MatureAt(400)&&outcome.MatureAt(401),"ACTION_STRICT_MATURITY");
        var gap=NativeActionTargets.Settle(a,entry,exit with {Bid=96m,Ask=97m},.5m,.25m,300,"STOP_GAP",0m,400,true,0m);
        Require(gap.Exit==95.75m&&gap.Net< -NativeExecutableEconomics.Bracket(entry,1,1m,98m,105m,.5m,.25m).RiskEur,
            "ACTION_STOP_IS_NOT_GUARANTEED_FILL_PRICE");
        var shortAction=a with {Side=-1,Stop=102m,Target=95m};
        var shortOutcome=NativeActionTargets.Settle(shortAction,entry,exit with{Bid=95m,Ask=96m},.5m,.25m,300,"TEST_SHORT",-.25m,400,true,0m);
        Require(shortOutcome.Net==outcome.Net,"ACTION_LONG_SHORT_SYMMETRIC_EXECUTABLE_BRIDGE");
        var unknown=NativeActionTargets.Settle(a,entry,exit,.5m,.25m,300,"UNKNOWN_FUNDING",null,400,true,0m);
        Require(unknown.Net is null&&!unknown.MatureAt(10000),"ACTION_UNKNOWN_FUNDING_NEVER_ZERO");
        Require(!(outcome with {ProtectionPathComplete=false}).MatureAt(10000),"ACTION_INCOMPLETE_PATH_NOT_LEARNED");
        var tight=a with{Stop=99m};
        Require(a.Identity!=tight.Identity&&a.ComparableTargetKey!=tight.ComparableTargetKey,
            "ACTION_FIXED_GEOMETRY_SEMANTIC_IDENTITY");
        Require((a with{GeometryRecipe="CAUSAL_Q25_Q50"}).ComparableTargetKey==
            (tight with{GeometryRecipe="CAUSAL_Q25_Q50"}).ComparableTargetKey&&a.Identity!=tight.Identity,
            "ACTION_ADAPTIVE_RECIPE_SEPARATE_FROM_REALIZED_GEOMETRY_IDENTITY");
        Require(NativeActionTargets.CloseReason(1,99m,98m,105m,false,200,null) is null&&
            NativeActionTargets.CloseReason(1,97m,98m,105m,false,200,null)=="OBSERVED_QUOTE_ADVERSE"&&
            NativeActionTargets.CloseReason(1,106m,98m,105m,false,200,null)=="OBSERVED_QUOTE_FAVORABLE",
            "ACTION_NO_UNIVERSAL_TIME_EXIT");
        var adapter=new NativeUnifiedCloudParityAdapter();
        Require(adapter.RealizeActionTarget(a,entry,exit,.5m,.25m,300,"TEST_LATER_QUOTE",-.25m,400,true,2m/3600m)==outcome,
            "ACTION_CORE_CLOUD_ADAPTER_EXACT_IDENTITY");
        var ledger=new NativeFundedLedger(0);int sequence=0;
        void Fact(long at,string kind,LedgerQuote q,decimal price=0m,decimal funding=0m)
        {
            ledger.Apply(new LedgerEvent("ACTION_TEST/"+(++sequence),at,kind,"P","X",1,1m,price,0m,q.MarginPerUnit,
                kind=="CLOSE_FILL"?.5m:.5m,99,99,1,"MODEL_UNTRANSMITTED_ACTION_TARGET_TEST",new string('d',64),new[]{q},funding)
                {ObservedExitSlippagePerSide=kind=="CLOSE_FILL"?.25m:null});
        }
        Fact(100,"REQUEST_OPEN",entry with {At=100});
        Fact(200,"OPEN_FILL",entry,101.5m);
        Fact(300,"REQUEST_CLOSE",entry with {At=300});
        Fact(350,"FINANCING",entry with {At=350},funding:-.25m);
        Fact(400,"CLOSE_FILL",exit,104.75m);
        Require(ledger.ClosedFragments().Single().NetEur==outcome.Net&&ledger.Summary().CashEur==303m,
            "ACTION_COMMON_NATIVE_LEDGER_EXACT_TERMINAL_VALUE");

        const long day=86400000L;
        var samples=Enumerable.Range(1,32).Select(i=>{
            long shift=i*day;
            var action=a with {Origin=a.Origin+shift,DecisionAt=a.DecisionAt+shift,DiagnosticHorizonAt=a.DiagnosticHorizonAt+shift};
            var y=outcome with {Action=action,OpenedAt=200+shift,CloseRequestedAt=300+shift,ClosedAt=400+shift,AvailableAt=400+shift};
            return new NativeWeightedActionOutcome(y,1m);
        }).ToArray();
        long decision=34*day;
        var model=NativeEconomicActionLearning.Estimate(samples,a.ComparableTargetKey,decision)!;
        var restored=adapter.EstimateActionTarget(samples.Reverse().ToArray(),a.ComparableTargetKey,decision)!;
        Require(JsonSerializer.Serialize(model)==JsonSerializer.Serialize(restored)&&model.Net==3m&&model.PositiveProbability==1m,
            "ACTION_STATELESS_RECONSTRUCTION_EXACT_ON_MATURE_PREFIX");
        var future=samples[^1] with {Outcome=samples[^1].Outcome with{AvailableAt=decision,Net=1000000m}};
        var excluded=NativeEconomicActionLearning.Estimate(samples.Append(future),a.ComparableTargetKey,decision)!;
        Require(excluded==model,"ACTION_EQUAL_CUTOFF_AND_FUTURE_FEEDBACK_EXCLUDED");
        Require(NativeEconomicActionLearning.Estimate(samples,shortAction.ComparableTargetKey,decision) is null,
            "ACTION_INCOMPATIBLE_DIRECTION_TARGET_NOT_RELABELED");
        bool duplicate=false;try{NativeEconomicActionLearning.Estimate(samples.Append(samples[0]),a.ComparableTargetKey,decision);}
        catch(ArgumentException){duplicate=true;}
        Require(duplicate,"ACTION_DUPLICATE_ORIGIN_NOT_EXTRA_SUPPORT");
        Require(NativeEconomicActionInformationWeights.Supports(Array.Empty<decimal?>(),NativeEconomicActionInformation.Prior)&&
            NativeEconomicActionInformationWeights.Affinity(Array.Empty<decimal?>(),Array.Empty<decimal?>(),NativeEconomicActionInformation.Prior)==1m,
            "ACTION_NATIVE_PRIOR_HAS_NO_UNUSED_FEATURE_REQUIREMENTS");
        var localOnly=new decimal?[9]{0m,0m,0m,0m,0m,null,null,null,null};
        var relationalOnly=new decimal?[9]{0m,null,null,null,null,0m,0m,0m,0m};
        Require(NativeEconomicActionInformationWeights.Supports(localOnly,NativeEconomicActionInformation.Local)&&
            !NativeEconomicActionInformationWeights.Supports(localOnly,NativeEconomicActionInformation.Relational)&&
            NativeEconomicActionInformationWeights.Supports(relationalOnly,NativeEconomicActionInformation.Relational),
            "ACTION_NATIVE_INFORMATION_MASKS_INDIVIDUAL");
        var zeros=new decimal?[9]{0m,0m,0m,0m,0m,0m,0m,0m,0m};
        var ones=new decimal?[9]{1m,1m,1m,1m,1m,1m,1m,1m,1m};
        Require(NativeEconomicActionInformationWeights.Affinity(zeros,ones,NativeEconomicActionInformation.Local)==
            1m/(1m+(decimal)Math.Atan(1d)),"ACTION_NATIVE_AFFINITY_LITERAL");
        // Settlement and maturity require executable action evidence, not an
        // unrelated future OHLC endpoint or a completed diagnostic JPath.
        Require(outcome.MatureAt(401)&&outcome.Action.DiagnosticHorizonAt>401,
            "ACTION_COMPLETED_OUTCOME_MATURES_BEFORE_DIAGNOSTIC_MARKET_HORIZON");
        Console.WriteLine("EXECUTABLE_ACTION_PROOF "+count+" PASS; synthetic, zero orders, zero broker calls");
        return 0;
    }
}
