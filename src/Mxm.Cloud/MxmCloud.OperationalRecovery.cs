#if MXM_OPERATIONAL_RECOVERY
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using cAlgo.API;
using Mxm.Core;

namespace cAlgo.Robots;

// Explicit observation-only operational acquisition candidate. The existing
// checkpoint-based research adapter is excluded from this build profile.
[Robot(TimeZone=TimeZones.UTC,AccessRights=AccessRights.None)]
public sealed partial class MxmCloud : Robot,INativeRecoverySource
{
    readonly Dictionary<string,Bars> _markets=new(StringComparer.Ordinal);
    readonly Dictionary<string,long> _loadingSince=new(StringComparer.Ordinal);
    readonly Dictionary<string,long> _nextLoad=new(StringComparer.Ordinal);
    bool _dirty=true,_observing,_historyDirty=true;
    long _historyAt; int _historyReads;
    NativeRecoveryOrder[] _oldOrders=Array.Empty<NativeRecoveryOrder>();
    NativeRecoverySettlement[] _oldSettlements=Array.Empty<NativeRecoverySettlement>();
    NativeRecoveryCashflow[] _oldCash=Array.Empty<NativeRecoveryCashflow>();
    NativeRecoveryDeal[] _oldDeals=Array.Empty<NativeRecoveryDeal>();
    string _binding="";
    static long Stamp(DateTime t)=>new DateTimeOffset(DateTime.SpecifyKind(t,DateTimeKind.Utc)).ToUnixTimeMilliseconds();
    static decimal? Price(double? p)=>p.HasValue?(decimal)p.Value:null;
    protected override void OnStart()
    {
        ReportNativeStartupBoundary();
        _binding=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("ctrader-native-account:"+Account.Number))).ToLowerInvariant();
        Positions.Opened+=_=>{_dirty=true;_historyDirty=true;};Positions.Closed+=_=>{_dirty=true;_historyDirty=true;};Positions.Modified+=_=>{_dirty=true;_historyDirty=true;};
        PendingOrders.Created+=_=>{_dirty=true;_historyDirty=true;};PendingOrders.Modified+=_=>{_dirty=true;_historyDirty=true;};
        PendingOrders.Cancelled+=_=>{_dirty=true;_historyDirty=true;};PendingOrders.Filled+=_=>{_dirty=true;_historyDirty=true;};
        Timer.Start(15);Observe();
    }
    protected override void OnTimer()=>Observe();
    protected override void OnException(Exception exception){_loadingSince.Clear();_historyDirty=true;_dirty=true;_modelHistoryDirty=true;_predictiveSources=null;Print("Native source and price model resynchronisation scheduled; no orders enabled.");}
    void INativeRecoverySource.Refresh()=>RefreshData();
    NativeRecoverySnapshot INativeRecoverySource.Read()
    {
        var positions=Positions.ToArray();var pending=PendingOrders.ToArray();
        long now=Stamp(Server.TimeInUtc);
        if(_historyDirty||_historyAt==0||now<_historyAt||now-_historyAt>=60000L)
        {
            var trades=History.ToArray();var orders=HistoricalOrders.ToArray();var cash=Transactions.ToArray();
            _oldOrders=orders.Select(o=>new NativeRecoveryOrder(o.Id.ToString(),o.SymbolName,o.PositionId?.ToString()??"",
                o.TradeType==TradeType.Buy?1:-1,(decimal)o.VolumeInUnits,Price(o.FilledVolumeInUnits),
                Stamp(o.SubmittedTime),o.Status.ToString(),o.Label??"",o.Comment??"")).ToArray();
            _oldSettlements=trades.Select(t=>new NativeRecoverySettlement(t.ClosingDealId.ToString(),t.PositionId.ToString(),
                Stamp(t.ClosingTime),(decimal)t.GrossProfit,(decimal)t.Commissions,(decimal)t.Swap,
                (decimal)t.NetProfit,(decimal)t.Balance)).ToArray();
            _oldCash=cash.Select(c=>new NativeRecoveryCashflow(c.Id.ToString(),Stamp(c.Time),c.Type.ToString(),
                (decimal)c.Amount,(decimal)c.Balance)
                {EquityAfterEur=Price(c.Equity),ReportedMinimumEquityEur=Price(c.MinEquity),
                 ReportedMaximumEquityEur=Price(c.MaxEquity)}).ToArray();
            _oldDeals=ReadDeals(trades.Select(t=>t.ClosingDeal));_historyAt=Stamp(Server.TimeInUtc);_historyDirty=_historyAt<now;_historyReads++;
        }
        var deals=ReadDeals(positions.SelectMany(p=>p.Deals)).Concat(_oldDeals).ToArray();
        decimal? Estimate(PendingOrder p)
        {
            try{return (decimal)Symbols.GetSymbol(p.SymbolName).GetEstimatedMargin(p.TradeType,p.VolumeInUnits);}
            catch(Exception){return null;}
        }
        return new(_binding,Account.Asset.Name,Stamp(Server.TimeInUtc),(decimal)Account.Balance,(decimal)Account.Equity,
            (decimal)Account.Margin,(decimal)Account.FreeMargin,(decimal)Account.Credit,
            positions.Select(p=>new NativeRecoveryPosition(p.Id.ToString(),p.SymbolName,p.TradeType==TradeType.Buy?1:-1,
                (decimal)p.VolumeInUnits,Stamp(p.EntryTime),(decimal)p.EntryPrice,(decimal)p.NetProfit,(decimal)p.Margin,
                Price(p.StopLoss),Price(p.TakeProfit),p.Label??"",p.Comment??""){BrokerReportedSwapEur=(decimal)p.Swap}).ToArray(),
            pending.Select(p=>new NativeRecoveryPending(p.Id.ToString(),p.SymbolName,p.TradeType==TradeType.Buy?1:-1,
                (decimal)p.VolumeInUnits,(decimal)p.TargetPrice,Stamp(p.SubmittedTime),Estimate(p),
                Price(p.StopLoss),Price(p.TakeProfit),p.Label??"",p.Comment??"")).ToArray(),
            _oldOrders,deals,_oldSettlements,_oldCash)
            {ServerProtections=positions.Select(p=>ReadProtection(p,now))
                .Concat(pending.Select(p=>ReadProtection(p,now))).ToArray(),
             HistoricalSnapshotAt=_historyAt};

    }
    static NativeRecoveryDeal[] ReadDeals(IEnumerable<Deal> roots)
    {
        var queue=new Queue<Deal>(roots);
        var visited=new Dictionary<long,NativeRecoveryDeal>();var facts=new List<NativeRecoveryDeal>();
        while(queue.Count>0)
        {
            var d=queue.Dequeue();
            var fact=new NativeRecoveryDeal(d.Id.ToString(),d.OrderId.ToString(),d.PositionId.ToString(),d.SymbolName,
                d.TradeType==TradeType.Buy?1:-1,(decimal)d.VolumeInUnits,Price(d.ExecutionPrice),Stamp(d.ExecutionTime),
                d.PositionImpact?.ToString(),d.Status.ToString(),d.Label??"",d.Comment??"");
            if(visited.TryGetValue(d.Id,out var prior)){if(prior!=fact)facts.Add(fact);continue;}
            visited.Add(d.Id,fact);facts.Add(fact);
            foreach(var linked in d.Closing.Concat(d.ClosedBy))queue.Enqueue(linked);
        }
        return facts.ToArray();
    }
    void Observe()
    {
        if(_observing)return;
        _observing=true;
        try
        {
            var report=NativeAutonomousRecovery.Acquire(this);
            if(_dirty||!report.CurrentInventoryStable)
                Print("Native recovery {0}; current equity identity {1}; peak/history remain unproven; orders disabled.",
                    report.Status,report.CurrentEquityIdentity);
            bool changed=_dirty;_dirty=false;
            var snapshot=report.Snapshot;
            if(changed&&snapshot is not null)
                foreach(var identity in snapshot.Positions.Select(p=>p.Label).Concat(snapshot.Pending.Select(p=>p.Label))
                    .Where(s=>s.StartsWith("MXM/",StringComparison.Ordinal)).Distinct(StringComparer.Ordinal))
                {
                    var request=NativeRecoveryOrderIdentity.Resolve(report,identity);
                    Print("Native order identity {0}; witnessed units {1}; repeat disabled.",request.Status,request.WitnessedOpeningFilledUnits);
                }
            if(snapshot is not null&&report.CurrentInventoryStable&&report.CurrentEquityIdentity&&report.CurrentFreeMarginIdentity)
            {
                var exposure=NativeRestartExposureReconciliation.Assess(report);
                if(changed)Print("Restart exposure {0}; held {1}; pending {2}; ambiguous identities {3}; no orders enabled.",
                    exposure.Status,exposure.Held.Length,exposure.Pending.Length,exposure.AmbiguousRequestIdentities.Length);
                if(changed&&exposure.ObservedMoney is { } history)Print("Observed money chronology {0}; transaction equity observations {1}; unadjusted drawdown lower bound {2}; peak upper bound unknown; orders disabled.",
                    history.Status,history.TransactionEquityObservations,history.CurrentUnadjustedDrawdownLowerBound);
                ObserveEconomic(snapshot,changed,exposure);
            }

        }
        catch(Exception){_dirty=true;Print("Native acquisition temporarily unavailable; timer will retry.");}
        finally{_observing=false;}
    }
}
#endif
