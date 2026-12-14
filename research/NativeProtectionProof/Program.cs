using System.Text.Json;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Mxm.Core;
static void Need(bool b,string m){if(!b)throw new InvalidOperationException(m);}
var checks=new List<object>();
var expected=new NativeServerProtection("POSITION","P","X",1,10m,100,90m,true,new(15m,2m),"Trade",
    new[]{new NativeProtectionTake(2m,110m,false),new NativeProtectionTake(null,120m,false)},null,null,null,null,null,true);
var plan=new NativeProtectionPlan("PLAN",100,expected);
var sent=new NativeProtectionSubmission("PLAN",110,true,null);
void Check(string name,NativeProtectionSubmission? submission,NativeServerProtection? broker,bool matched,string? difference=null)
{
    var r=NativeServerProtections.Reconcile(plan,submission,broker);
    Need(r.NativeReadbackMatched==matched,name);
    if(difference is not null)Need(r.Differences.Contains(difference),name+"_COMPONENT");
    Need(!r.MayRepeatRequest&&!r.OrdersEnabled,name+"_AUTHORITY");
    checks.Add(new {Name=name,Result=r});
}
Check("ACCEPTED_FULL_NATIVE_READBACK",sent,expected with{At=120},true);
Check("ACCEPTED_REQUEST_SL_ONLY",sent,expected with{At=120,BreakEven=null,Takes=Array.Empty<NativeProtectionTake>()},false,"MULTIPLE_TAKE_PROFIT");
Check("REJECTED_REQUEST",sent with{Accepted=false,Error="SYNTHETIC_REJECT"},expected with{At=120,StopLoss=null},false,"STOP_LOSS");
Check("LOST_RESPONSE_LATER_NATIVE_CONFIRMED",sent with{Accepted=null},expected with{At=130},true);
Check("LOST_RESPONSE_NO_ENTITY",sent with{Accepted=null},null,false);
Check("PARTIAL_FILL_REPLAN",sent,expected with{At=120,Units=4m},false,"VOLUME_CHANGED_REPLAN_PARTIAL_FILL_OR_REDUCTION");
Check("PARTIAL_REDUCTION_REPLAN",sent,expected with{At=120,Units=8m},false,"VOLUME_CHANGED_REPLAN_PARTIAL_FILL_OR_REDUCTION");
Check("MODIFIED_AFTER_REQUEST",sent,expected with{At=120,StopLoss=92m},false,"STOP_LOSS");
Check("STALE_READBACK",sent,expected with{At=105},false,"READBACK_PRECEDES_PLAN_OR_REQUEST");
Check("INCOMPLETE_READBACK",sent,expected with{At=120,Complete=false},false,"READBACK_INCOMPLETE");
Check("OTHER_SYMBOL",sent,expected with{At=120,Symbol="Y"},false,"IDENTITY");
Check("OTHER_TRIGGER",sent,expected with{At=120,StopTrigger="DoubleTrade"},false,"STOP_TRIGGER");
Check("OTHER_TRAILING",sent,expected with{At=120,Trailing=false},false,"TRAILING");
Check("NO_REQUEST_BUT_NATIVE_ALREADY_MATCHES",null,expected with{At=120},true);
Need(!NativeServerProtections.Valid(plan with{Expected=expected with{BreakEven=new(10m,0m)}}),"OFFICIAL_BE_MINIMUM");
Need(NativeServerProtections.Valid(plan with{Expected=expected with{Takes=Array.Empty<NativeProtectionTake>(),Trailing=false,BreakEven=null}}),"SL_ONLY_PLAN_ALLOWED");
Need(NativeServerProtections.PendingCompatibility(true,"STOP_LIMIT")=="SERVER_PENDING_CANNOT_PROVIDE_ADAPTIVE_PREFILL_VETO","PENDING_VETO");
Need(NativeServerProtections.PendingCompatibility(true,"INTERNAL_RECONSTRUCTIBLE_INTENT").StartsWith("REBUILD_"),"INTERNAL_REVALIDATION");
var snapshot=new NativeRecoverySnapshot("SYNTHETIC","EUR",100,300m,290m,30m,260m,0m,
    new[]{new NativeRecoveryPosition("P","X",1,10m,10,100m,-10m,30m,90m,120m,"MXM","legitimate")},
    new[]{new NativeRecoveryPending("O","Y",1,10m,100m,90,20m,90m,120m,"MXM","legitimate")},
    Array.Empty<NativeRecoveryOrder>(),Array.Empty<NativeRecoveryDeal>(),Array.Empty<NativeRecoverySettlement>(),Array.Empty<NativeRecoveryCashflow>())
    {ServerProtections=new[]{expected}};
var inventory=NativeInterruptionRisk.Assess(snapshot);
Need(inventory.JointHeldPendingMarginEstimateEur==50m&&inventory.PendingWithoutExpiry.SequenceEqual(new[]{"O"})&&
    !inventory.DrawdownGuaranteed&&!inventory.OrdersEnabled,"JOINT_HELD_PENDING");
long at=10*86400000L+15000L;
Ucp1MarketFrame Market(string symbol)
{
    NativeClosedMarketBar[] Bars(NativeBarTimeframe tf,int count)
    {
        long w=NativeClosedMarketContext.Duration(tf),end=(at-1)/w*w;
        return Enumerable.Range(0,count+1).Select(i=>new NativeClosedMarketBar(end-(count-i)*w,end-(count-i-1)*w,
            100m+i,102m+i,99m+i,101m+i,10+i)).ToArray();
    }
    var windows=NativeClosedMarketContext.CoverageWindows.Select(w=>NativeClosedMarketContext.History(w,at,at,
        "SYNTHETIC_NATIVE_API_SOURCE",Bars(w.Timeframe,w.Count))).ToArray();
    var context=new NativeBarContext(at,windows);
    var contract=new NativeObservedContractTerms(symbol,"EUR",at,1m,1m,100m,1m,2,0L,1,0L,"EUR",0,
        null,null,null,null,null,null,null,null,null,false,false);
    return new(symbol,new(symbol,at,112m,112.1m,1m,1m,.01m,0m,1m),contract,
        context.For(NativeBarTimeframe.M5).Bars,context.For(NativeBarTimeframe.M15).Bars,0m,"SYNTHETIC")
        {ClosedBars=context,EurTickSize=.01m};
}
var account=snapshot with{At=at,Positions=snapshot.Positions.Select(p=>p with{Symbol="M0"}).ToArray(),Pending=Array.Empty<NativeRecoveryPending>()};
var frame=new Ucp1Frame(at,Enumerable.Range(0,61).Select(i=>Market("M"+i)).ToArray());
var baseline=NativeAutonomousEconomicContext.Rebuild(account,frame);
Need(baseline.Families.Length==7&&baseline.Markets==61&&baseline.ReadyWindows==427&&baseline.Candidates.Length>0,"EXISTING_SEVEN_FAMILY_ENGINE");
var watch=Stopwatch.StartNew();
for(int i=0;i<20;i++)
{
    // Fresh reconstruction with reordered market acquisition and no previous RAM object.
    var rebuilt=NativeAutonomousEconomicContext.Rebuild(account,frame with{Markets=frame.Markets.Reverse().ToArray()});
    Need(JsonSerializer.Serialize(baseline)==JsonSerializer.Serialize(rebuilt),"RESTART_AND_SOURCE_ORDER_PARITY");
}
watch.Stop();
var stale=frame with{Markets=frame.Markets.Select(m=>m with{ClosedBars=null}).ToArray()};
Need(NativeAutonomousEconomicContext.Rebuild(account,stale).Candidates.Length==0,"TEMPORARY_SOURCE_GAP");
Need(NativeAutonomousEconomicContext.Rebuild(account,frame).Candidates.Length==baseline.Candidates.Length,"NON_STICKY_SOURCE_RECOVERY");

var pendingProtection=expected with{Kind="PENDING",Id="O",At=200,Trailing=false,BreakEven=null,Expiration=1000,
    OrderType="StopLimit",ProtectionType="Relative",StopLimitRangePips=3m,OrderTrigger="DoubleTrade",
    Takes=new[]{new NativeProtectionTake(2m,20m,true),new NativeProtectionTake(null,40m,true)}};
var pendingPlan=new NativeProtectionPlan("PENDING_PLAN",190,pendingProtection);
var pendingSent=new NativeProtectionSubmission("PENDING_PLAN",195,true,null);
var noExpiry=NativeServerProtections.Reconcile(pendingPlan,pendingSent,pendingProtection with{Expiration=null});
Need(!noExpiry.NativeReadbackMatched&&noExpiry.Differences.Contains("EXPIRATION"),"PENDING_EXPIRY_READBACK");
Need(!NativeServerProtections.Reconcile(pendingPlan,pendingSent,pendingProtection with{StopLimitRangePips=5m}).NativeReadbackMatched,"STOP_LIMIT_READBACK");
Need(!NativeServerProtections.Reconcile(pendingPlan,pendingSent,pendingProtection with{Takes=expected.Takes}).NativeReadbackMatched,"RELATIVE_NOT_ABSOLUTE");
foreach(long minutes in new[]{0L,15L,180L})
{
    var schedule=new NativeResearchInterruptionSchedule(100,7*86400000L,minutes*60000L);schedule.Validate();
    Need(schedule.Available(99)&&schedule.Available(100)==(minutes==0)&&schedule.Available(100+minutes*60000L),"SCHEDULE_BOUNDARIES");
    var cashBook=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralCash,
        fundingScenarioId:new string('c',64),eurDevelopmentProfile:new(){ModeledStopLatencyMs=1000});
    cashBook.ConfigureResearchInterruptions(schedule);
    var restored=NativeUnifiedPortfolioEngine.Restore(cashBook.Checkpoint());
    cashBook.Advance(new(200,Array.Empty<Ucp1MarketFrame>()));restored.Advance(new(200,Array.Empty<Ucp1MarketFrame>()));
    Need(cashBook.Checkpoint()==restored.Checkpoint(),"RESEARCH_SCHEDULE_CHECKPOINT_CONTINUITY");
}
bool rejectedOperational=false;
try{new NativeUnifiedPortfolioEngine("CASH").ConfigureResearchInterruptions(new(100,86400000,1000));}
catch(InvalidOperationException){rejectedOperational=true;}
Need(rejectedOperational,"RESEARCH_SCHEDULE_CANNOT_ACTIVATE_OPERATIONAL_TRADING");


var executed=account with{At=1000,Positions=Array.Empty<NativeRecoveryPosition>(),Pending=Array.Empty<NativeRecoveryPending>(),
    Orders=new[]{
        new NativeRecoveryOrder("O1","X","DONE",1,10,10,10,"Filled","MXM/test","MXM1;family=M5_FOLLOW"),
        new NativeRecoveryOrder("C1","X","DONE",-1,4,4,400,"Filled","MXM/test",""),
        new NativeRecoveryOrder("C2","X","DONE",-1,6,6,450,"Filled","MXM/test","")},
    Deals=new[]{
        new NativeRecoveryDeal("D1","O1","DONE","X",1,4,100,10,"Opening","Filled","MXM/test","MXM1;family=M5_FOLLOW"),
        new NativeRecoveryDeal("D2","O1","DONE","X",1,6,100,11,"Opening","Filled","MXM/test","MXM1;family=M5_FOLLOW"),
        new NativeRecoveryDeal("D3","C1","DONE","X",-1,4,101,400,"Closing","Filled","MXM/test",""),
        new NativeRecoveryDeal("D4","C2","DONE","X",-1,6,101,450,"Closing","Filled","MXM/test","")},
    Settlements=new[]{
        new NativeRecoverySettlement("D3","DONE",400,5,-1,-.2m,3.8m,303.8m),
        new NativeRecoverySettlement("D4","DONE",450,7,-1,-.3m,5.7m,309.5m)}};
executed=executed with{HistoricalSnapshotAt=800};
var learnedMoney=NativeBrokerMonetaryLearning.Rebuild(executed);
Need(learnedMoney.MatchedEpisodes.Single().ObservedAvailableBy==800,"HISTORICAL_AVAILABILITY_WITNESS_NOT_CLOSING_CLOCK");
Need(NativeBrokerMonetaryLearning.Rebuild(executed with{HistoricalSnapshotAt=0}).MatchedEpisodes.Single().ObservedAvailableBy is null,"MISSING_HISTORY_CLOCK_NOT_INVENTED");
Need(NativeBrokerMonetaryLearning.Rebuild(executed with{HistoricalSnapshotAt=425}).MatchedEpisodes.Length==0,"SETTLEMENT_AFTER_HISTORY_WITNESS_REJECTED");
Need(NativeBrokerMonetaryLearning.Rebuild(executed with{HistoricalSnapshotAt=1001}).MatchedEpisodes.Length==0,"FUTURE_HISTORY_SNAPSHOT_REJECTED");
Need(learnedMoney.MatchedEpisodes.Length==1&&learnedMoney.Cells[0].NetEur==9.5m&&
    learnedMoney.Cells[0].MeanNetEurPerOpeningUnit==.95m,"BROKER_MONETARY_SUFFICIENT_STATISTICS");
Need(JsonSerializer.Serialize(learnedMoney)==JsonSerializer.Serialize(NativeBrokerMonetaryLearning.Rebuild(executed with{
    Deals=executed.Deals.Reverse().ToArray(),Settlements=executed.Settlements.Reverse().ToArray()})),"BROKER_ADAPTIVE_TOTAL_RAM_LOSS");
Need(NativeBrokerMonetaryLearning.Rebuild(executed with{Deals=executed.Deals[..^1]}).MatchedEpisodes.Length==0,"NO_INVENTED_CLOSING_PREFIX");
Need(NativeBrokerMonetaryLearning.Rebuild(executed with{Settlements=executed.Settlements.Select(x=>x with{NetEur=999}).ToArray()}).MatchedEpisodes.Length==0,"CONTRADICTORY_NATIVE_CASH");
Need(NativeBrokerMonetaryLearning.Rebuild(executed with{Deals=executed.Deals.Select(x=>x with{Comment=""}).ToArray()}).MatchedEpisodes.Length==0,"NO_INVENTED_FAMILY_ATTRIBUTION");

// The same complete position may reduce, add and reduce again. Do not lose
// legitimate net feedback solely because the latest opening follows a close.
var interleaved=executed with{
    Orders=new[]{executed.Orders[0] with {Requested=4m,Filled=4m},
        executed.Orders[1] with {Requested=2m,Filled=2m},
        new NativeRecoveryOrder("O2","X","DONE",1,6,6,425,"Filled","MXM/test","MXM1;family=M5_FOLLOW"),
        executed.Orders[2] with {Requested=8m,Filled=8m}},
    Deals=new[]{executed.Deals[0],executed.Deals[2] with {Units=2m},
        executed.Deals[1] with {OrderId="O2",At=425},executed.Deals[3] with {Units=8m}}};
var interleavedMoney=NativeBrokerMonetaryLearning.Rebuild(interleaved);
Need(interleavedMoney.MatchedEpisodes.Length==1&&interleavedMoney.Cells[0].NetEur==9.5m&&
    interleavedMoney.MatchedEpisodes[0].OpeningUnits==10m,"INTERLEAVED_VALID_POSITION_FEEDBACK");
var consumed=NativeAutonomousEconomicContext.Rebuild(interleaved,new Ucp1Frame(interleaved.At,Array.Empty<Ucp1MarketFrame>()));
Need(consumed.NativeExecutedLearning?.Cells.Single().NetEur==9.5m&&!consumed.OrdersEnabled,"OPERATIONAL_CORE_CONSUMES_INTERLEAVED_FEEDBACK");
Need(JsonSerializer.Serialize(interleavedMoney)==JsonSerializer.Serialize(NativeBrokerMonetaryLearning.Rebuild(interleaved with{
    Deals=interleaved.Deals.Reverse().ToArray(),Orders=interleaved.Orders.Reverse().ToArray()})),"INTERLEAVED_COLD_ORDER_INVARIANCE");
var flattened=interleaved with{
    Orders=interleaved.Orders.Select(o=>o.Id=="C1"?o with{Requested=4m,Filled=4m}:o.Id=="C2"?o with{Requested=6m,Filled=6m}:o).ToArray(),
    Deals=interleaved.Deals.Select(d=>d.Id=="D3"?d with{Units=4m}:d.Id=="D4"?d with{Units=6m}:d).ToArray()};
Need(NativeBrokerMonetaryLearning.Rebuild(flattened).MatchedEpisodes.Length==0,"FLAT_THEN_REOPEN_NOT_ONE_WITNESSED_EPISODE");
Need(NativeBrokerMonetaryLearning.Rebuild(flattened with{
    Orders=flattened.Orders.Select(o=>o.Id=="O2"?o with{SubmittedAt=400}:o).ToArray(),
    Deals=flattened.Deals.Select(d=>d.Id=="D2"?d with{At=400}:d).ToArray()}).MatchedEpisodes.Length==0,
    "EQUAL_CLOCK_FLATTENING_AMBIGUITY_NOT_INVENTED");
Need(NativeBrokerMonetaryLearning.Rebuild(interleaved with{
    Orders=interleaved.Orders.Select(o=>o.Id=="O2"?o with{Side=-1}:o).ToArray()}).MatchedEpisodes.Length==0,
    "ORDER_DEAL_SIDE_CONTRADICTION");
Need(NativeBrokerMonetaryLearning.Rebuild(interleaved with{
    Orders=interleaved.Orders.Select(o=>o.Id=="O2"?o with{SubmittedAt=426}:o).ToArray()}).MatchedEpisodes.Length==0,
    "FUTURE_ORDER_SUBMISSION_CONTRADICTION");

Console.WriteLine(JsonSerializer.Serialize(new{NativeExecutedStatistics=learnedMoney,InterleavedNativeExecutedStatistics=interleavedMoney,AdditionalPendingAndInterruptionTests=true,Study="NATIVE_PROTECTION_AND_SHARED_ECONOMIC_COMPONENT_1",
    Runtime=RuntimeInformation.FrameworkDescription,ProtectionCases=checks,JointInventory=inventory,
    ExistingFamilies=baseline.Families,Markets=baseline.Markets,ReadyWindows=baseline.ReadyWindows,
    Candidates=baseline.Candidates.Length,Rebuilds=20,RebuildElapsedMs=watch.Elapsed.TotalMilliseconds,
    CandidateExample=baseline.Candidates.Take(2),SyntheticAcquisition=true,ActualCloudExecuted=false,
    FullPriorAdaptiveStateRestored=false,RealOrders=0,CloudActivated=false},new JsonSerializerOptions{WriteIndented=true}));
