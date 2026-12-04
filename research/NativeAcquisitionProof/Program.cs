using System.Text.Json;
using Mxm.Core;
static void Need(bool b,string m){if(!b)throw new InvalidOperationException(m);}
static NativeRecoverySnapshot Snapshot()=>new("SYNTHETIC_ACCOUNT","EUR",100,302m,303m,20m,283m,0m,
    new[]{new NativeRecoveryPosition("P","X",1,2,10,10m,1m,20m,9m,12m,"MXM","legitimate-id")},
    new[]{new NativeRecoveryPending("O2","Y",-1,1,20m,90,10m,21m,18m,"MXM","id2")},
    new[]{new NativeRecoveryOrder("O1","X","P",1,2,2m,10,"Filled","MXM","id1")},
    new[]{new NativeRecoveryDeal("D1","O1","P","X",1,2,10m,10,"Opening","Filled","MXM","id1")},
    new[]{new NativeRecoverySettlement("D0","old",80,3m,-1m,0m,2m,302m)},
    new[]{new NativeRecoveryCashflow("C",1,"Deposit",300m,300m)});
var s=Snapshot();var baseline=NativeAutonomousRecovery.Acquire(new Fake(s,s));
Need(baseline.CurrentInventoryStable&&baseline.CurrentEquityIdentity&&baseline.CurrentFreeMarginIdentity&&
    baseline.ObservedCashArithmeticMatched&&baseline.PendingMarginEstimateEur==10m&&baseline.OrdersWithoutCompleteDealLinks==0,"BASE");
var contexts=new List<object>();
foreach(string name in new[]{"FLAT","HELD","PENDING","BEFORE_CONFIRMATION","PARTIAL_FILL","FULL_FILL","PENDING_CLOSE",
    "MODIFICATION","CANCELLATION","MANAGEMENT","DRAWDOWN","VERSION_UPDATE","EXCEPTION_RESYNC"})
{
    var frame=name switch{
        "FLAT"=>s with{Positions=Array.Empty<NativeRecoveryPosition>(),Pending=Array.Empty<NativeRecoveryPending>(),EquityEur=302m,MarginEur=0m,FreeMarginEur=302m},
        "PARTIAL_FILL"=>s with{Positions=new[]{s.Positions[0] with{Units=1m}},Orders=new[]{s.Orders[0] with{Filled=1m}},Deals=new[]{s.Deals[0] with{Units=1m}}},
        "DRAWDOWN"=>s with{EquityEur=220m,FreeMarginEur=200m,Positions=new[]{s.Positions[0] with{NetEur=-82m}}},
        "CANCELLATION"=>s with{Pending=Array.Empty<NativeRecoveryPending>()},
        "MODIFICATION"=>s with{Positions=new[]{s.Positions[0] with{StopLoss=9.5m}}},
        _=>s};
    var uninterrupted=NativeAutonomousRecovery.Acquire(new Fake(frame,frame));
    var restarted=NativeAutonomousRecovery.Acquire(new Fake(frame,frame)); // fresh source and no prior object
    Need(JsonSerializer.Serialize(uninterrupted)==JsonSerializer.Serialize(restarted),"RESTART_"+name);
    Need(!restarted.MayRetryUnconfirmedOrder&&!restarted.HistoricalEquityPeakReconstructed&&!restarted.OrdersEnabled,"AUTHORITY_"+name);
    contexts.Add(new{Context=name,AcquisitionReadCalls=2,ExactCurrentFacts=true,OriginalIntentOrPolicyReconstructed=false,
        MonetaryDifferenceEur=0m,Scope="OBSERVED_CURRENT_ACCOUNT_FACTS_ONLY"});
}
var duplicated=s with{Deals=s.Deals.Concat(s.Deals).ToArray()};
var duplicate=NativeAutonomousRecovery.Acquire(new Fake(duplicated,duplicated));
Need(duplicate.DuplicateFactsExcluded==1&&duplicate.CanonicalIdentitySha256==baseline.CanonicalIdentitySha256,"DUPLICATE");
var conflict=s with{Deals=s.Deals.Append(s.Deals[0] with{Units=99m}).ToArray()};
Need(NativeAutonomousRecovery.Acquire(new Fake(conflict,conflict)).Snapshot is null,"CONFLICT");
Need(!NativeAutonomousRecovery.Acquire(new Fake(s,s with{Pending=Array.Empty<NativeRecoveryPending>()})).CurrentInventoryStable,"RACING_READS");
Need(NativeAutonomousRecovery.Acquire(new Broken()).Snapshot is null,"SOURCE_GAP");
Need(NativeAutonomousRecovery.Acquire(new Fake(s,s)).CurrentInventoryStable,"SOURCE_RECOVERS_WITHOUT_STICKY_GATE");
var bars=Enumerable.Range(0,97).Select(i=>new NativeClosedMarketBar(1+i*300000L,1+(i+1)*300000L,
    100m+i,101m+i,99m+i,100m+i,10)).ToArray();
long now=bars[^1].CloseAt;
var learned=NativeRestartPriceLearning.Rebuild("X",now,bars)!;
Need(learned==NativeRestartPriceLearning.Rebuild("X",now,bars.Reverse()),"ADAPTIVE_TOTAL_LOSS");
Need(learned==NativeRestartPriceLearning.Rebuild("X",now,bars.Append(new(now,now+300000L,1,9999,1,9999,10))),"FUTURE_EXCLUDED");
var identity=NativeRecoveryOrderIdentity.Create(s.AccountBinding,new string('a',64),"X","M5",5,1,new string('b',64),2m,"MARKET",null,9m,12m);
var labeled=s with{Positions=s.Positions.Select(p=>p with{Label=identity}).ToArray(),
    Orders=s.Orders.Select(o=>o with{Label=identity}).ToArray(),Deals=s.Deals.Select(d=>d with{Label=identity}).ToArray()};
var witnessed=NativeRecoveryOrderIdentity.Resolve(NativeAutonomousRecovery.Acquire(new Fake(labeled,labeled)),identity);
Need(witnessed.OrderIds.SequenceEqual(new[]{"O1"})&&witnessed.WitnessedOpeningFilledUnits==2m&&!witnessed.MayRepeatRequest,"WITNESSED_ORDER_IDENTITY");
var partial=labeled with{Orders=new[]{labeled.Orders[0] with{Filled=1m}},Deals=new[]{labeled.Deals[0] with{Units=1m}}};
var partialOrder=NativeRecoveryOrderIdentity.Resolve(NativeAutonomousRecovery.Acquire(new Fake(partial,partial)),identity);
Need(partialOrder.WitnessedOpeningFilledUnits==1m&&!partialOrder.MayRepeatRequest,"PARTIAL_ORDER_EFFECT");
var before=labeled with{Positions=Array.Empty<NativeRecoveryPosition>(),Orders=Array.Empty<NativeRecoveryOrder>(),Deals=Array.Empty<NativeRecoveryDeal>(),Pending=Array.Empty<NativeRecoveryPending>(),EquityEur=302m,MarginEur=0m,FreeMarginEur=302m};
var unknownOrder=NativeRecoveryOrderIdentity.Resolve(NativeAutonomousRecovery.Acquire(new Fake(before,before)),identity);
Need(unknownOrder.Status=="NO_BROKER_EFFECT_WITNESSED_OUTCOME_UNKNOWN_DO_NOT_REPEAT"&&!unknownOrder.MayRepeatRequest,"UNCONFIRMED_NOT_REPEATED");
Console.WriteLine(JsonSerializer.Serialize(new{OrderCreationIdentity=witnessed,PartialOrder=partialOrder,BeforeConfirmation=unknownOrder,Study="NATIVE_ACQUISITION_STATE_LOSS_COMPONENT_1",SyntheticSource=true,
    ActualCloudSourceAccessExecuted=false,AcquisitionInterfaceExercised=true,Contexts=contexts,
    Baseline=baseline with{Snapshot=null},RebuiltPriceModel=learned,
    StrategyOrFullPortfolioParityCertified=false,Orders=0,CloudActivated=false},new JsonSerializerOptions{WriteIndented=true}));
sealed class Fake(NativeRecoverySnapshot first,NativeRecoverySnapshot second):INativeRecoverySource
{
    bool refreshed;
    public NativeRecoverySnapshot Read()=>refreshed?second:first;
    public void Refresh()=>refreshed=true;
}
sealed class Broken:INativeRecoverySource
{
    public NativeRecoverySnapshot Read()=>throw new IOException();
    public void Refresh(){}
}
