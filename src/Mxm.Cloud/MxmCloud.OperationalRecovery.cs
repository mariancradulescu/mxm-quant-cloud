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
public sealed class MxmCloud : Robot,INativeRecoverySource
{
    readonly Dictionary<string,Bars> _markets=new(StringComparer.Ordinal);
    readonly Dictionary<string,long> _loadingSince=new(StringComparer.Ordinal);
    readonly Dictionary<string,long> _nextLoad=new(StringComparer.Ordinal);
    bool _dirty=true,_observing;
    string _binding="";
    static long Stamp(DateTime t)=>new DateTimeOffset(DateTime.SpecifyKind(t,DateTimeKind.Utc)).ToUnixTimeMilliseconds();
    static decimal? Price(double? p)=>p.HasValue?(decimal)p.Value:null;
    protected override void OnStart()
    {
        _binding=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("ctrader-native-account:"+Account.Number))).ToLowerInvariant();
        Positions.Opened+=_=>_dirty=true;Positions.Closed+=_=>_dirty=true;Positions.Modified+=_=>_dirty=true;
        PendingOrders.Created+=_=>_dirty=true;PendingOrders.Modified+=_=>_dirty=true;
        PendingOrders.Cancelled+=_=>_dirty=true;PendingOrders.Filled+=_=>_dirty=true;
        Timer.Start(15);Observe();
    }
    protected override void OnTimer()=>Observe();
    protected override void OnException(Exception exception){_loadingSince.Clear();_dirty=true;Print("Native source retry scheduled; no orders enabled.");}
    void INativeRecoverySource.Refresh()=>RefreshData();
    NativeRecoverySnapshot INativeRecoverySource.Read()
    {
        var positions=Positions.ToArray();var pending=PendingOrders.ToArray();var trades=History.ToArray();
        var orders=HistoricalOrders.ToArray();var cash=Transactions.ToArray();
        var queue=new Queue<Deal>(positions.SelectMany(p=>p.Deals).Concat(trades.Select(t=>t.ClosingDeal)));
        var visited=new Dictionary<long,NativeRecoveryDeal>();var deals=new List<NativeRecoveryDeal>();
        while(queue.Count>0)
        {
            var d=queue.Dequeue();
            var fact=new NativeRecoveryDeal(d.Id.ToString(),d.OrderId.ToString(),d.PositionId.ToString(),d.SymbolName,
                d.TradeType==TradeType.Buy?1:-1,(decimal)d.VolumeInUnits,Price(d.ExecutionPrice),Stamp(d.ExecutionTime),
                d.PositionImpact?.ToString(),d.Status.ToString(),d.Label??"",d.Comment??"");
            if(visited.TryGetValue(d.Id,out var prior)){if(prior!=fact)deals.Add(fact);continue;}
            visited.Add(d.Id,fact);deals.Add(fact);
            foreach(var linked in d.Closing.Concat(d.ClosedBy))queue.Enqueue(linked);
        }
        decimal? Estimate(PendingOrder p)
        {
            try{return (decimal)Symbols.GetSymbol(p.SymbolName).GetEstimatedMargin(p.TradeType,p.VolumeInUnits);}
            catch(Exception){return null;}
        }
        return new(_binding,Account.Asset.Name,Stamp(Server.TimeInUtc),(decimal)Account.Balance,(decimal)Account.Equity,
            (decimal)Account.Margin,(decimal)Account.FreeMargin,(decimal)Account.Credit,
            positions.Select(p=>new NativeRecoveryPosition(p.Id.ToString(),p.SymbolName,p.TradeType==TradeType.Buy?1:-1,
                (decimal)p.VolumeInUnits,Stamp(p.EntryTime),(decimal)p.EntryPrice,(decimal)p.NetProfit,(decimal)p.Margin,
                Price(p.StopLoss),Price(p.TakeProfit),p.Label??"",p.Comment??"")).ToArray(),
            pending.Select(p=>new NativeRecoveryPending(p.Id.ToString(),p.SymbolName,p.TradeType==TradeType.Buy?1:-1,
                (decimal)p.VolumeInUnits,(decimal)p.TargetPrice,Stamp(p.SubmittedTime),Estimate(p),
                Price(p.StopLoss),Price(p.TakeProfit),p.Label??"",p.Comment??"")).ToArray(),
            orders.Select(o=>new NativeRecoveryOrder(o.Id.ToString(),o.SymbolName,o.PositionId?.ToString()??"",
                o.TradeType==TradeType.Buy?1:-1,(decimal)o.VolumeInUnits,Price(o.FilledVolumeInUnits),
                Stamp(o.SubmittedTime),o.Status.ToString(),o.Label??"",o.Comment??"")).ToArray(),deals.ToArray(),
            trades.Select(t=>new NativeRecoverySettlement(t.ClosingDealId.ToString(),t.PositionId.ToString(),
                Stamp(t.ClosingTime),(decimal)t.GrossProfit,(decimal)t.Commissions,(decimal)t.Swap,
                (decimal)t.NetProfit,(decimal)t.Balance)).ToArray(),
            cash.Select(c=>new NativeRecoveryCashflow(c.Id.ToString(),Stamp(c.Time),c.Type.ToString(),
                (decimal)c.Amount,(decimal)c.Balance)).ToArray());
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
            var names=(snapshot?.Positions.Select(p=>p.Symbol)??Array.Empty<string>())
                .Concat(snapshot?.Pending.Select(p=>p.Symbol)??Array.Empty<string>()).Append(SymbolName)
                .Distinct(StringComparer.Ordinal).ToArray();
            foreach(string name in names)
            {
                if(!_markets.TryGetValue(name,out var bars))
                {
                    bars=MarketData.GetBars(TimeFrame.Minute5,name);_markets.Add(name,bars);
                    bars.Reloaded+=_=>{_loadingSince.Remove(name);_dirty=true;};bars.BarClosed+=_=>_dirty=true;
                }
                long at=Stamp(Server.TimeInUtc);
                // An absent callback must not leave the history lane latched
                // forever. Late callbacks may add authentic data but cannot
                // release a newer in-flight request.
                if(_loadingSince.TryGetValue(name,out long requested)&&at-requested>=120000L)
                    _loadingSince.Remove(name);
                if(bars.Count<NativeRestartPriceLearning.WindowBars+1&&!_loadingSince.ContainsKey(name)&&at>=_nextLoad.GetValueOrDefault(name))
                {
                    _loadingSince[name]=at;_nextLoad[name]=at+60000L;
                    try{bars.LoadMoreHistoryAsync(_=>{
                        if(_loadingSince.GetValueOrDefault(name)==at)_loadingSince.Remove(name);
                        _dirty=true;
                    });}
                    catch(Exception){_loadingSince.Remove(name);_dirty=true;}
                }
                var closed=new List<NativeClosedMarketBar>();
                // The forming bar is never a training or decision input.
                for(int i=bars.Count-2;i>=0&&closed.Count<NativeRestartPriceLearning.WindowBars;i--)
                {
                    long open=Stamp(bars.OpenTimes[i]);if(open+300000L>at)continue;
                    closed.Add(new(open,open+300000L,(decimal)bars.OpenPrices[i],(decimal)bars.HighPrices[i],
                        (decimal)bars.LowPrices[i],(decimal)bars.ClosePrices[i],(long)bars.TickVolumes[i]));
                }
                var forecast=NativeRestartPriceLearning.Rebuild(name,at,closed);
                if(forecast is not null&&changed)
                    Print("Rebuilt closed-price context {0}, matured {1}; monetary forecast and economic admission unqualified.",
                        name,forecast.MatureReturns);
            }
        }
        catch(Exception){_dirty=true;Print("Native acquisition temporarily unavailable; timer will retry.");}
        finally{_observing=false;}
    }
}
#endif
