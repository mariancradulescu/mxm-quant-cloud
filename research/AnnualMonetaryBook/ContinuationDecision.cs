using System.Text.Json;
using Mxm.Core;
internal static partial class Program
{
    sealed partial class Book
    {
        // Opt-in by manifest only. Absent flag = legacy policy, decision-identical
        // to the previous revision, so historical evidence remains reproducible
        // and the two policies can be compared on the same window by cycle ID.
        bool DecisionSymmetric=>env.M.DecisionSymmetricContinuation;
        NativeEconomicUtility? lastRobustContinuation;

        // Hourly held-forecast update. Legacy re-anchors the whole forecast
        // (target and horizon roll every hour). The symmetric policy keeps the
        // entry target, horizon and origin; a newer forecast may only TIGHTEN the
        // stop. Reserved risk keeps the existing monotone Max ratchet in BOTH
        // policies (Held+Pending protection is not relaxed here).
        Held RollHeld(Held current,Offer prior,LedgerPosition p,Offer next)
        {
            decimal stop=p.Side>0?Math.Max(prior.Stop,next.Stop):Math.Min(prior.Stop,next.Stop);
            decimal risk=Math.Max(prior.RiskPerUnit,next.RiskPerUnit);
            if(!DecisionSymmetric)return current with{Source=next with{Stop=stop,RiskPerUnit=risk}};
            return current with{Source=current.Source with{Stop=stop,RiskPerUnit=risk}};
        }

        // Symmetric policy (MAI-3/MAI-4 B3): ONE continuation geometry for the
        // joint and the single-position path: the entry target, End capped at the
        // entry horizon (funding window only), and the tightest stop.
        // SCOPE BOUNDARY (Wave 1, honest statement): EntryEnd is enforced as a
        // HARD CLOSE boundary (ManageHeldPosition closes at at>=EntryEnd even with
        // a successor). It does NOT shorten the price-forecast horizon: H and the
        // scenario distribution stay those of the discrete candidate forecast
        // grid, with no sub-horizon price interpolation. Hence at EntryEnd-1 ms a
        // successor with a longer H is still evaluated on that longer H; the
        // position is then force-closed at EntryEnd. True evaluation on the
        // remaining sub-horizon belongs to Wave 2.
        static Offer ContinuationGeometry(Held h,LedgerPosition p,Offer next)=>next with{
            Stop=p.Side>0?Math.Max(h.Source.Stop,next.Stop):Math.Min(h.Source.Stop,next.Stop),ReserveStop=null,
            Target=h.Source.Target,End=Math.Min(next.End,h.EntryEnd??h.Source.End)};

        // MAI-3 B1: an unrepresentable productivity ratio never authorises a
        // release; it can no longer abort the replay with OverflowException.
        static bool ProductivityExceeds(Func<decimal> alternative,Func<decimal> hold)
        {
            try{return alternative()>hold();}
            catch(OverflowException){return false;}
        }

        (decimal? Tail,decimal Budget,decimal Material) DiagnosticTail(long at,string path)=>SymmetricTailOperands(at,path=="JOINT_CAPITAL"?lastJointTailScenarios:lastRobustTailScenarios);
        string DiagnosticRule(long at,NativeEconomicUtility u,string path)
        {
            if(!DecisionSymmetric)return NativeContinuationDecision.Rule(u,false);
            var t=SymmetricTailOperands(at,path=="JOINT_CAPITAL"?lastJointTailScenarios:lastRobustTailScenarios);
            return NativeContinuationDecision.Rule(u,true,t.Tail,t.Budget,true,t.Material);
        }

        // MAI-4 B2: tail operands of the continuation distribution actually
        // evaluated (symmetric geometry), and the remaining DD budget to 30%.
        (decimal[] Nets,decimal[] Weights)? lastRobustTailScenarios;
        (decimal[] Nets,decimal[] Weights)? lastJointTailScenarios;
        internal (decimal? Tail,decimal Budget,decimal Material) SymmetricTailOperands(long at,(decimal[] Nets,decimal[] Weights)? scenarios)
        {
            if(!DecisionSymmetric)return (null,0m,0m);
            var s=ledger.Summary(at);decimal? peak=RiskPeak(s)??s.ObservedPeakEur;
            return (NativeContinuationDecision.TailCvar10Eur(scenarios?.Nets,scenarios?.Weights),
                NativeContinuationDecision.RemainingDdBudgetEur(s.LiquidationEquityEur,peak),
                NativeContinuationDecision.MaterialTailLossEur(peak));
        }

        void RecordEntryHorizonClose(long at,LedgerPosition p,Held h,Offer? next)
        {
            management.Add(new{At=at,p.Id,p.Symbol,p.Side,p.Units,Decision="ENTRY_HORIZON_ENFORCED",
                Policy=NativeContinuationDecision.SymmetricPolicy,Outcome="CLOSE_ENTRY_FORECAST_HORIZON_ENDED",
                CloseReason="FORECAST_AUTHORITY_ENDED_WITHOUT_SUCCESSOR",EntryEnd=h.EntryEnd,HeldEnd=h.Source.End,
                SuccessorAvailable=next is not null,RolledEnd=next?.End,EntryTarget=h.EntryTarget,HeldTarget=h.Source.Target,
                CapitalReleasedAtRequest=0m});
        }

        // PR-1: every hourly economic-management decision is journaled with the
        // operands needed to audit it without guesswork. Diagnostics only: no
        // operand here feeds a decision, and diagnostics can never abort a run.
        void RecordContinuationDiagnostic(long at,LedgerPosition p,Offer? next,Offer? evaluated,LedgerQuote q,NativeEconomicUtility? u,
            string path,string outcome,decimal? pointRemaining)
        {
            try
            {
                var h=held[p.Id];var direct=env.DirectAuthorityAt(p.Symbol,at);
                decimal? riskToStop=null;
                if(p.EntryPrice is decimal entry)
                {
                    decimal stopBid=h.Source.Stop-(p.Side==1?0m:q.Ask-q.Bid);
                    if(stopBid>0m&&NativeExecutableEconomics.LiquidationIncrementalOrUnknown(q,p.Side,p.Units,entry) is decimal current&&
                        NativeExecutableEconomics.LiquidationIncrementalOrUnknown(ProjectBid(q,stopBid),p.Side,p.Units,entry) is decimal atStop)
                        riskToStop=Math.Max(0m,current-atStop);
                }
                decimal? upper=u is null?null:NativeContinuationDecision.UpperMeanEur(u);
                management.Add(new{At=at,p.Id,p.Symbol,p.Side,p.Units,Decision="CONTINUATION_DECISION_DIAGNOSTIC",Path=path,
                    Policy=DecisionSymmetric?NativeContinuationDecision.SymmetricPolicy:NativeContinuationDecision.LegacyLowerBoundPolicy,
                    Rule=u is null?null:DiagnosticRule(at,u,path),TailCvar10Eur=DiagnosticTail(at,path).Tail,
                    RemainingDdBudgetEur=DecisionSymmetric?(decimal?)DiagnosticTail(at,path).Budget:null,
                    MaterialTailLossEur=DecisionSymmetric?(decimal?)DiagnosticTail(at,path).Material:null,
                    Outcome=outcome,u?.MeanEur,u?.LowerMeanEur,UpperMeanEur=upper,UpperBoundDefined=upper.HasValue,
                    u?.PositiveProbability,u?.Days,u?.Origins,PointRemainingEur=pointRemaining,
                    EntryTarget=h.EntryTarget,HeldTarget=h.Source.Target,RolledTarget=next?.Target,EvaluatedTarget=evaluated?.Target,
                    EntryEnd=h.EntryEnd,HeldEnd=h.Source.End,RolledEnd=next?.End,EvaluatedEnd=evaluated?.End,
                    EntryH=h.EntryH,HeldH=h.Source.H,RolledH=next?.H,
                    HeldStop=h.Source.Stop,RolledStop=next?.Stop,EvaluatedStop=evaluated?.Stop,RemainingRiskToStopEur=riskToStop,
                    direct.BidAgeMs,direct.AskAgeMs,DirectCauses=direct.Causes,TickStalenessLimitMs=Age,
                    CapitalReleasedAtRequest=0m});
            }
            catch(Exception error) when(error is ArgumentException or OverflowException or InvalidOperationException or KeyNotFoundException)
            {
                management.Add(new{At=at,p.Id,p.Symbol,Decision="CONTINUATION_DECISION_DIAGNOSTIC",Path=path,Outcome=outcome,
                    DiagnosticIncomplete=true,DiagnosticError=error.GetType().Name,CapitalReleasedAtRequest=0m});
            }
        }

        // PR-1(c): every CURRENT_MONETARY_SOURCE_UNKNOWN transition carries the
        // per-side tick ages and the cause vector. The protective response
        // itself (PR-4, Age=30000) is unchanged.
        void RecordSourceUnknownDiagnostic(long at,LedgerPosition p,bool stopReached)
        {
            var direct=env.DirectAuthorityAt(p.Symbol,at);var composite=env.DiagnoseQuote(p.Symbol,at);
            management.Add(new{At=at,p.Id,p.Symbol,p.Side,p.Units,Decision="SOURCE_UNKNOWN_DIAGNOSTIC",
                direct.BidAgeMs,direct.AskAgeMs,DirectCauses=direct.Causes,CompositeCauses=composite.Causes,
                StopObserved=stopReached,TickStalenessLimitMs=Age,ProtectiveResponseUnchanged=true,CapitalReleasedAtRequest=0m});
        }

        // ---------------- Adversarial witnesses (deterministic, synthetic) ----------------
        sealed record XixaFixture(string Root,EnvironmentData Env,Book Book,LedgerPosition Position,long EntryAt,long EntryEnd);
        static readonly string[] XixaSymbols={"S","T","EURUSD"};
        static XixaFixture OpenXixaFixture(bool symmetric,bool joint)
        {
            string root=Path.Combine(Path.GetTempPath(),"mxm-xixa-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);const long at=7*Day+Hour+15000;
            Write(Path.Combine(root,"manifest.json"),new Manifest(Study,Day,30*Day,101*Day,new string('a',64),
                new string('b',64),"h1.json",new string('c',64),XixaSymbols,
                Policy:joint?"COMPLETE_CYCLE_JOINT_CAPITAL_V2":"DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1",
                DecisionSymmetricContinuation:symmetric));
            Write(Path.Combine(root,"terms.json"),XixaSymbols.Select(symbol=>
            {
                var c=new NativeObservedContractTerms(symbol,"USD",100*Day,1,1,100,1,4,0,1,0,"USD",0,0,-1m,2m,2,24,0,3,false,0);
                return new Captured(symbol,Day,100*Day,new Terms(c,new[]{new Margin(1,1,1)},true,0,false,0,2,2,new string('d',64),"FIXTURE"));
            }).ToArray());
            Write(Path.Combine(root,"frozen.json"),Array.Empty<Frozen>());
            Write(Path.Combine(root,"h1.json"),new Input(Array.Empty<NativeSourceSeries>()));
            Write(Path.Combine(root,"cycle-bank.json"),Array.Empty<NativeCompleteCycleOutcome>());
            Write(Path.Combine(root,"coverage.json"),XixaSymbols.SelectMany(symbol=>new[]{"BID","ASK"}.Select(side=>
                new Coverage(symbol,side,Day,new[]{new long[]{Day,30*Day-1}}))).ToArray());
            var env=new EnvironmentData(root,true,"UNCONDITIONAL");
            Check(env.M.DecisionSymmetricContinuation==symmetric&&env.RobustPolicy&&env.JointPolicy==joint,"XIXA_FIXTURE_POLICY_BINDING");
            XixaTouch(env,at);
            var book=new Book(joint?"JOINT_CYCLE_MANAGEMENT":"ROBUST_GRAPH_MANAGEMENT",env,root,root);book.Event(at,"MARK");
            Check(book.ManagementEnabled&&book.ExecutableManagementCompetition==joint,"XIXA_FIXTURE_MANAGEMENT_PATH");
            long entryEnd=at+2*Hour;
            var entryOffer=new Offer("S",2,at,entryEnd,1,100,1,5,99,105,4,1,1,24,5,Day,ForecastOrigin:at);
            book.Event(at,"REQUEST_OPEN","xixa","S",1,1,reason:"NATIVE_CONDITIONAL_SELECTION");
            var fillQuote=env.Quote("S",at+1)!;
            book.Event(at+1,"OPEN_FILL","xixa","S",1,1,fillQuote.Ask,NativeFundedLedger.Fee(fillQuote,1,1),fillQuote.MarginPerUnit);
            book.held["xixa"]=new(entryOffer,at+1){EntryTarget=entryOffer.Target,EntryEnd=entryOffer.End,EntryH=entryOffer.H};
            return new(root,env,book,book.ledger.PositionSnapshot().Single(),at,entryEnd);
        }
        static void XixaTouch(EnvironmentData env,long clock)
        {
            foreach(string symbol in XixaSymbols)
            {
                env.Points[symbol][0].At=env.Points[symbol][1].At=clock;
                env.Points[symbol][0].Value=symbol=="EURUSD"?1.10m:100m;
                env.Points[symbol][1].Value=symbol=="EURUSD"?1.11m:100.01m;
            }
            env.InvalidateQuoteCaches();
        }
        static void CloseXixaFixture(XixaFixture f)
        {
            f.Book.money.Dispose();f.Book.management.Dispose();f.Book.admissions.Dispose();f.Book.facts.Dispose();
            Directory.Delete(f.Root,true);
        }
        // Continuation forecast: 12 scenarios; move(i) is the projected bid
        // change of scenario i and day(i) its calendar day group.
        static Offer XixaContinuation(long clock,Func<int,decimal> move,Func<int,long>? day=null,int count=12)=>
            new("S",2,clock,clock+2*Hour,1,100,1,0,98,103,0,1,1,count,count,Day,
                Enumerable.Range(0,count).Select(i=>new MonetaryScenario(100m+move(i),1m,day?.Invoke(i)??i+1,Day+i,6*Day,1)).ToArray(),ForecastOrigin:clock);
        static Offer XixaAlternative(long clock)=>new("T",1,clock,clock+Hour,1,100,1,4,99.5m,104m,4m,1,1,24,6,6*Day,
            Enumerable.Range(0,24).Select(i=>new MonetaryScenario(104m,1m/24,i/4+1,Day+i,6*Day,1)).ToArray(),ForecastOrigin:clock);
        static JsonElement[] XixaJournal(Book book,string decision)=>book.management.Select(x=>JsonSerializer.SerializeToElement(x,J))
            .Where(x=>x.TryGetProperty("Decision",out var d)&&d.GetString()==decision).ToArray();
        // Runs one hourly management step through the SAME method Clock uses.
        static (string? Reason,JsonElement[] Diagnostics,Held Held,Exception? Error,NativeEconomicUtility? Operands) XixaStep(
            bool symmetric,bool joint,Func<long,Offer> next,bool pastEntryEnd=false,bool withAlternative=false,long? clockOffsetFromEntryEnd=null)
        {
            var f=OpenXixaFixture(symmetric,joint);
            try
            {
                long clock=clockOffsetFromEntryEnd is long off?f.EntryEnd+off:pastEntryEnd?f.EntryEnd:f.EntryAt+Hour;XixaTouch(f.Env,clock);f.Book.Event(clock,"MARK");
                var successor=next(clock);var q=f.Env.Quote("S",clock)!;
                var operands=f.Book.ContinuationForUnits(successor,q,f.Position,f.Position.Units,clock);
                Exception? error=null;
                try{f.Book.ManageHeldPosition(clock,f.Position,f.Book.held["xixa"],successor,withAlternative?new[]{XixaAlternative(clock)}:Array.Empty<Offer>());}
                catch(Exception e){error=e;}
                string? reason=f.Book.pending.TryGetValue("xixa",out var intent)?intent.Reason:null;
                var diagnostics=XixaJournal(f.Book,"CONTINUATION_DECISION_DIAGNOSTIC").Concat(XixaJournal(f.Book,"ENTRY_HORIZON_ENFORCED")).ToArray();
                return (reason,diagnostics,f.Book.held["xixa"],error,operands);
            }
            finally{CloseXixaFixture(f);}
        }
        public static void VerifyDecisionSymmetricContinuation()
        {
            string economic=NativeRemainingCloseExecution.Reason;const string horizon="FORECAST_AUTHORITY_ENDED_WITHOUT_SUCCESSOR";
            Offer Uncertain(long c)=>XixaContinuation(c,i=>i<6?3m:-2.5m);
            Offer Negative(long c)=>XixaContinuation(c,i=>i%2==0?-2m:-3m);
            Offer Certain(long c)=>XixaContinuation(c,i=>i%2==0?2m:3m);
            Offer SingleDayAllNegative(long c)=>XixaContinuation(c,i=>-50m-20m*i/11m,_=>1);           // one day group, SE undefined
            Offer SingleDayRuin(long c)=>XixaContinuation(c,i=>i%2==0?-85m:-90m,_=>1);                   // deep loss (-85..-90% of price), one day
            Offer WideAllNegative(long c)=>XixaContinuation(c,i=>i<9?-0.05m:-60m,i=>i<9?1:i-7);          // P(+)=0, wide dispersion
            foreach(bool joint in new[]{true,false})
            {
                string path=joint?"JOINT":"SINGLE";
                // Witness 1: positive mean, negative lower bound, positive upper bound.
                var hold=XixaStep(true,joint,Uncertain);
                Check(hold.Error is null&&hold.Operands is {} hu&&hu.MeanEur>0m&&hu.LowerMeanEur<0m&&NativeContinuationDecision.UpperMeanEur(hu)>0m,
                    "XIXA_W1_OPERANDS_"+path);
                Check(hold.Reason is null&&hold.Held.Source.Target==105m&&hold.Held.Source.End==7*Day+3*Hour+15000,
                    "XIXA_W1_POSITIVE_MEAN_NEGATIVE_LOWER_IS_HELD_WITH_ENTRY_GEOMETRY_"+path);
                Console.WriteLine("XIXA_OPERANDS "+path+" W1 mean="+hold.Operands!.MeanEur.ToString("0.####")+" lower="+hold.Operands.LowerMeanEur.ToString("0.####")+
                    " upper="+NativeContinuationDecision.UpperMeanEur(hold.Operands)?.ToString("0.####")+" reason="+(hold.Reason??"HOLD"));
                var holdAlternative=XixaStep(true,joint,Uncertain,withAlternative:true);
                Check(holdAlternative.Error is null,"XIXA_B1_RELEASE_COMPARISON_WITH_ALTERNATIVE_NO_EXCEPTION_"+path);
                var legacy=XixaStep(false,joint,Uncertain);
                Check(legacy.Error is null&&legacy.Reason==economic,"XIXA_LEGACY_CONTROL_LOWER_BOUND_CLOSE_"+path);
                // Witness 2: proven negative expectation closes.
                var negative=XixaStep(true,joint,Negative);
                Check(negative.Error is null&&negative.Reason==economic&&NativeContinuationDecision.UpperMeanEur(negative.Operands!)<0m,
                    "XIXA_W2_UPPER_BOUND_BELOW_ZERO_IS_CLOSED_"+path);
                // MAI-3 B2: 100% negative scenarios are CLOSED, undefined SE falls back to legacy.
                foreach(var (name,offer) in new (string,Func<long,Offer>)[]{("SINGLE_DAY_ALL_NEGATIVE",SingleDayAllNegative),
                    ("SINGLE_DAY_RUIN",SingleDayRuin),("WIDE_ALL_NEGATIVE",WideAllNegative)})
                foreach(bool alternative in new[]{false,true})
                {
                    var r=XixaStep(true,joint,offer,withAlternative:alternative);
                    Check(r.Error is null,"XIXA_B1_NO_EXCEPTION_"+name+"_ALT_"+alternative+"_"+path+":"+r.Error?.GetType().Name);
                    Check(r.Operands is {} o&&o.PositiveProbability==0m&&o.MeanEur<0m&&r.Reason==economic,
                        "XIXA_B2_ALL_NEGATIVE_IS_CLOSED_"+name+"_ALT_"+alternative+"_"+path);
                    string expectedRule=name.StartsWith("SINGLE_DAY",StringComparison.Ordinal)?NativeContinuationDecision.RuleUndefinedFallback:
                        NativeContinuationDecision.RuleAllNegative;
                    Check(r.Diagnostics.Any(x=>x.GetProperty("Rule").GetString()==expectedRule),"XIXA_B2_RULE_JOURNALED_"+name+"_"+path);
                    Console.WriteLine("XIXA_OPERANDS "+path+" "+name+" alt="+alternative+" mean="+r.Operands!.MeanEur.ToString("0.####")+
                        " lower="+(r.Operands.LowerMeanEur==decimal.MinValue?"UNDEFINED":r.Operands.LowerMeanEur.ToString("0.####"))+
                        " upper="+(NativeContinuationDecision.UpperMeanEur(r.Operands)?.ToString("0.####")??"UNDEFINED")+
                        " P+="+r.Operands.PositiveProbability+" days="+r.Operands.Days+" reason="+r.Reason);
                    if(name=="WIDE_ALL_NEGATIVE")
                        Check(NativeContinuationDecision.UpperMeanEur(r.Operands!) is >=0m,"XIXA_B2_WIDE_FIXTURE_UPPER_BOUND_NONNEGATIVE_"+path);
                }
                // MAI-4 B2: knife-edge bypasses of the P(+)=0 rule must CLOSE.
                Offer WideNegEpsPositive(long c)=>XixaContinuation(c,i=>i==0?0.01m:i<9?-0.05m:-60m,i=>i<9?1:i-7);
                foreach(bool alternative in new[]{false,true})
                {
                    var r=XixaStep(true,joint,WideNegEpsPositive,withAlternative:alternative);
                    var dg=r.Diagnostics.Single(x=>x.GetProperty("Decision").GetString()=="CONTINUATION_DECISION_DIAGNOSTIC");
                    Console.WriteLine("XIXA_OPERANDS "+path+" MAI4_WIDE_NEG_ONE_EPS_POSITIVE alt="+alternative+" mean="+r.Operands!.MeanEur.ToString("0.####")+
                        " upper="+NativeContinuationDecision.UpperMeanEur(r.Operands)?.ToString("0.####")+" P+="+r.Operands.PositiveProbability.ToString("0.###")+
                        " cvar10="+dg.GetProperty("TailCvar10Eur")+" budget="+dg.GetProperty("RemainingDdBudgetEur")+" rule="+dg.GetProperty("Rule").GetString()+" reason="+(r.Reason??"HOLD"));
                    Check(r.Error is null&&r.Operands is {} eo&&eo.MeanEur<0m&&eo.PositiveProbability>0m&&
                        NativeContinuationDecision.UpperMeanEur(eo) is >=0m&&r.Reason==economic,
                        "XIXA_MAI4_B2_WIDE_NEGATIVE_ONE_EPS_POSITIVE_IS_CLOSED_ALT_"+alternative+"_"+path);
                }
                // MAI-4 B2 (ii): ruin tail -299.99 (solvent by 0.01) with a negative mean.
                Offer NearRuin(long c)=>XixaContinuation(c,i=>i<8?-99.5m:i<10?-0.33m:1.66m,i=>i%3+1);
                foreach(bool alternative in new[]{false,true})
                {
                    var r=XixaStep(true,joint,NearRuin,withAlternative:alternative);
                    var dg=r.Diagnostics.SingleOrDefault(x=>x.GetProperty("Decision").GetString()=="CONTINUATION_DECISION_DIAGNOSTIC");
                    Console.WriteLine("XIXA_OPERANDS "+path+" MAI4_NEAR_RUIN_299_99 alt="+alternative+" mean="+r.Operands?.MeanEur.ToString("0.####")+
                        " upper="+(r.Operands is {} ou?NativeContinuationDecision.UpperMeanEur(ou)?.ToString("0.####"):"-")+" P+="+r.Operands?.PositiveProbability.ToString("0.###")+
                        " expLog="+r.Operands?.ExpectedLog.ToString("0.###")+" cvar10="+(dg.ValueKind==JsonValueKind.Undefined?"-":dg.GetProperty("TailCvar10Eur").ToString())+
                        " rule="+(dg.ValueKind==JsonValueKind.Undefined?"-":dg.GetProperty("Rule").GetString())+" reason="+(r.Reason??"HOLD")+" err="+r.Error?.Message);
                    Check(r.Error is null&&r.Operands is {} no&&no.MeanEur<0m&&r.Reason==economic,"XIXA_MAI4_B2_NEAR_RUIN_TAIL_IS_CLOSED_ALT_"+alternative+"_"+path);
                }
                // MAI-4 B3: EntryEnd-1 ms is evaluated (HOLD here) on the successor grid H; EntryEnd closes.
                Offer LongCertain(long c)=>XixaContinuation(c,i=>i%2==0?2m:3m) with{H=10,End=c+10*Hour};
                foreach(long off in new[]{-Hour,-1L,0L,1L})
                {
                    var r=XixaStep(true,joint,LongCertain,clockOffsetFromEntryEnd:off);
                    var dg=r.Diagnostics.FirstOrDefault(x=>x.GetProperty("Decision").GetString()=="CONTINUATION_DECISION_DIAGNOSTIC");
                    Console.WriteLine("XIXA_B3_BOUNDARY "+path+" dt="+off+" reason="+(r.Reason??"HOLD")+" rolledH="+(dg.ValueKind==JsonValueKind.Undefined?"-":dg.GetProperty("RolledH").ToString())+
                        " mean="+(dg.ValueKind==JsonValueKind.Undefined?"-":dg.GetProperty("MeanEur").ToString())+" err="+r.Error?.Message);
                    if(off<0)Check(r.Error is null&&r.Reason is null,"XIXA_MAI4_B3_BEFORE_ENTRY_END_IS_EVALUATED_AND_HELD_"+off+"_"+path);
                    else Check(r.Error is null&&r.Reason==horizon,"XIXA_MAI4_B3_AT_OR_AFTER_ENTRY_END_CLOSES_"+off+"_"+path);
                    if(off==-1L)Check(dg.GetProperty("RolledH").GetInt32()==10,"XIXA_MAI4_B3_ENTRY_END_MINUS_1MS_USES_SUCCESSOR_GRID_H_DOCUMENTED_WAVE1_LIMIT_"+path);
                }
                // MAI-3 B3: the entry horizon is enforced even with a favourable successor.
                var ended=XixaStep(true,joint,Certain,pastEntryEnd:true);
                Check(ended.Error is null&&ended.Reason==horizon&&ended.Diagnostics.Any(x=>x.GetProperty("Decision").GetString()=="ENTRY_HORIZON_ENFORCED"),
                    "XIXA_B3_ENTRY_HORIZON_ENFORCED_PAST_ENTRY_END_"+path);
                var legacyEnded=XixaStep(false,joint,Certain,pastEntryEnd:true);
                Check(legacyEnded.Error is null&&legacyEnded.Reason is null&&legacyEnded.Held.Source.End>7*Day+3*Hour+15000,
                    "XIXA_B3_LEGACY_CONTROL_ROLLS_HORIZON_"+path);
                // MAI-3 B3: identical evaluation geometry on both paths.
                var d=hold.Diagnostics.Single(x=>x.GetProperty("Decision").GetString()=="CONTINUATION_DECISION_DIAGNOSTIC");
                Check(d.GetProperty("EvaluatedTarget").GetDecimal()==105m&&d.GetProperty("EvaluatedEnd").GetInt64()==7*Day+3*Hour+15000&&
                    d.GetProperty("EvaluatedStop").GetDecimal()==99m&&d.GetProperty("RolledTarget").GetDecimal()==103m&&
                    d.GetProperty("MeanEur").ValueKind==JsonValueKind.Number&&d.GetProperty("UpperMeanEur").ValueKind==JsonValueKind.Number&&
                    d.GetProperty("RemainingRiskToStopEur").ValueKind==JsonValueKind.Number&&d.GetProperty("BidAgeMs").GetInt64()==0&&
                    d.GetProperty("Rule").GetString()==NativeContinuationDecision.RuleSymmetricUpper,
                    "XIXA_B3_SAME_ENTRY_GEOMETRY_AND_PR1_DIAGNOSTICS_"+path);
            }
            // Witness 3: entry target and horizon preserved across repeated hourly rolls.
            var roll=OpenXixaFixture(true,true);
            try
            {
                var b=roll.Book;var p=roll.Position;var first=b.RollHeld(b.held["xixa"],b.held["xixa"].Source,p,Uncertain(roll.EntryAt+Hour));
                var second=b.RollHeld(first,first.Source,p,Uncertain(roll.EntryAt+2*Hour) with{Target=101m,Stop=99.5m});
                var loosened=b.RollHeld(second,second.Source,p,Uncertain(roll.EntryAt+2*Hour) with{Stop=97m});
                Check(second.Source.Target==105m&&second.Source.End==roll.EntryEnd&&second.Source.ForecastOrigin==roll.EntryAt&&
                    second.Source.Stop==99.5m&&loosened.Source.Stop==99.5m&&second.Source.RiskPerUnit==1m,
                    "XIXA_W3_ENTRY_GEOMETRY_PRESERVED_STOP_ONLY_TIGHTENS_RISK_RATCHET_KEPT");
            }
            finally{CloseXixaFixture(roll);}
            // MAI-3 B1: the overflow inputs reported by the auditor are inert.
            decimal big=decimal.MaxValue,half=0.5m;
            var undefined=new NativeEconomicUtility(-58.75m,decimal.MinValue,-70m,0m,-0.2d,double.NegativeInfinity,1,12);
            var huge=new NativeEconomicUtility(7e28m,6e28m,0m,1m,0d,0d,12,12);
            decimal sum1=NativeContinuationDecision.HoldComparisonValueEur(undefined,true)+0.5m;
            decimal sum2=NativeContinuationDecision.HoldComparisonValueEur(huge,true)+Math.Max(0m,0.5m);
            Check(NativeContinuationDecision.UpperMeanEur(undefined) is null&&NativeContinuationDecision.UpperMeanEur(huge) is null&&
                sum1<=NativeContinuationDecision.MonetaryOperandBound&&sum2<=NativeContinuationDecision.MonetaryOperandBound+1m&&
                !ProductivityExceeds(()=>4m/1m/1m,()=>big/half)&&!ProductivityExceeds(()=>big*2m,()=>0m),
                "XIXA_B1_OVERFLOW_INPUTS_SAFE");
            VerifyProtectionPrecedesSymmetricContinuation();
            Console.WriteLine("XIXA_MAI3_B1_B2_B3_SYMMETRIC_CONTINUATION_BOTH_PATHS_ENTRY_HORIZON_AND_DIAGNOSTICS_PASS");
        }
        static void VerifyProtectionPrecedesSymmetricContinuation()
        {
            string root=Path.Combine(Path.GetTempPath(),"mxm-xixa-protection-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);const long at=7*Day+Hour+15000;Book? book=null;
            string[] symbols={"S","EURUSD"};
            try
            {
                Write(Path.Combine(root,"manifest.json"),new Manifest(Study,Day,30*Day,101*Day,new string('a',64),
                    new string('b',64),"h1.json",new string('c',64),symbols,Policy:"COMPLETE_CYCLE_JOINT_CAPITAL_V2",
                    DecisionSymmetricContinuation:true));
                Write(Path.Combine(root,"terms.json"),symbols.Select(symbol=>
                {
                    var c=new NativeObservedContractTerms(symbol,"USD",100*Day,1,1,100,1,4,0,1,0,"USD",0,
                        0,-1m,2m,2,24,0,3,false,0);
                    return new Captured(symbol,Day,100*Day,new Terms(c,new[]{new Margin(1,1,1)},true,0,false,0,2,2,new string('d',64),"FIXTURE"));
                }).ToArray());
                Write(Path.Combine(root,"frozen.json"),Array.Empty<Frozen>());
                Write(Path.Combine(root,"h1.json"),new Input(Array.Empty<NativeSourceSeries>()));
                Write(Path.Combine(root,"cycle-bank.json"),Array.Empty<NativeCompleteCycleOutcome>());
                Write(Path.Combine(root,"coverage.json"),symbols.SelectMany(symbol=>new[]{"BID","ASK"}.Select(side=>
                    new Coverage(symbol,side,Day,new[]{new long[]{Day,30*Day-1}}))).ToArray());
                var env=new EnvironmentData(root,true,"UNCONDITIONAL");
                void Touch(long clock,decimal bid)
                {
                    foreach(string symbol in symbols)
                    {
                        env.Points[symbol][0].At=env.Points[symbol][1].At=clock;
                        env.Points[symbol][0].Value=symbol=="EURUSD"?1.10m:bid;
                        env.Points[symbol][1].Value=symbol=="EURUSD"?1.11m:bid+.01m;
                    }
                    env.InvalidateQuoteCaches();
                }
                Touch(at,100m);book=new Book("JOINT_CYCLE_MANAGEMENT",env,root,root);book.Event(at,"MARK");
                // Risk per unit 40 EUR-equivalent on 3 units: reserved risk alone
                // breaches 30% of the 300 EUR peak once the mark moves against it.
                var entryOffer=new Offer("S",1,at,at+Hour,1,100,1,5,60,105,4,40,1,24,5,Day,ForecastOrigin:at);
                book.Event(at,"REQUEST_OPEN","guard","S",1,3,reason:"NATIVE_CONDITIONAL_SELECTION");
                var fillQuote=env.Quote("S",at+1)!;
                book.Event(at+1,"OPEN_FILL","guard","S",1,3,fillQuote.Ask,NativeFundedLedger.Fee(fillQuote,3,1),fillQuote.MarginPerUnit);
                book.held["guard"]=new(entryOffer,at+1){EntryTarget=entryOffer.Target,EntryEnd=entryOffer.End,EntryH=entryOffer.H};
                long clock=at+60000;Touch(clock,95m);
                book.Clock(clock);
                Check(clock%Hour!=15000&&book.pending.Values.Single().Reason=="PROJECTED_GLOBAL_HELD_PENDING_PROTECTION",
                    "XIXA_PROJECTED_HELD_PENDING_DD_PROTECTION_PRECEDES_SYMMETRIC_CONTINUATION");
            }
            finally
            {
                if(book is not null){book.money.Dispose();book.management.Dispose();book.admissions.Dispose();book.facts.Dispose();}
                Directory.Delete(root,true);
            }
        }
    }
}
