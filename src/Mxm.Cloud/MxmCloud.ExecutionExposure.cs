#if !MXM_OPERATIONAL_RECOVERY
using System;
using System.Linq;
using System.Text.Json;
using cAlgo.API;
using Mxm.Core;
namespace cAlgo.Robots;
public partial class MxmCloud
{
    string _lastExecutionExposure="";
    void ObserveExecutionExposure(long at)
    {
        try{ObserveExecutionExposureCore(at);}
        catch(Exception)
        {
            const string missing="EXECUTION_EXPOSURE_REVIEW_UNAVAILABLE";
            if(_lastExecutionExposure!=missing){Print("MXM "+missing+"; native account risk observation continues.");_lastExecutionExposure=missing;}
        }
    }
    void ObserveExecutionExposureCore(long at)
    {
        // Current native surfaces are observed at their real clock. No historical
        // date is assigned and no order, cancellation or modification is sent.
        var positions=Positions.ToArray();var pending=PendingOrders.ToArray();
        var losses=positions.Select(p=>new NativeExposureLoss(p.Id.ToString(),p.SymbolName,false,
            (decimal)p.VolumeInUnits,null,null,null,null,false,at))
            .Concat(pending.Select(p=>new NativeExposureLoss("pending/"+p.Id,p.SymbolName,true,
                (decimal)p.VolumeInUnits,null,null,null,null,false,at))).ToArray();
        var budget=new NativePortfolioLossBudget(at,(decimal)Account.Equity,null,losses,true,false);
        var rows=positions.Select(p=>
        {
            var symbol=Symbols.GetSymbol(p.SymbolName);
            bool marketOpen=symbol.MarketHours.IsOpened();
            int mode=NativeDirectionalEligibility.FromAlgoTradingMode(symbol.TradingMode.ToString());
            bool closePermitted=NativeDirectionalEligibility.AllowsHeldClose(mode,symbol.IsTradingEnabled,p.TradeType==TradeType.Buy?1:-1);
            long? close=marketOpen?at+(long)symbol.MarketHours.TimeTillClose().TotalMilliseconds:null;
            var execution=new NativeExecutabilityEvidence(p.SymbolName,at,at,marketOpen&&closePermitted,close,null,
                5000L,"CTRADER_NATIVE_MARKET_HOURS_CURRENT",true,true);
            var held=losses.Single(x=>x.Identity==p.Id.ToString());
            var verdict=NativeExecutionExposureControl.Manage(budget,held,execution,at+5000L,
                (decimal)symbol.VolumeInUnitsMin,(decimal)symbol.VolumeInUnitsStep,Array.Empty<NativeResidualExposureAlternative>());
            return new {Position=held.Identity,MarketOpen=marketOpen,ClosePermitted=closePermitted,
                TradingMode=mode,execution.OpenNow,execution.SessionClosesAt,
                verdict.Action,verdict.Reason,verdict.EconomicDominanceDemonstrated};
        }).ToArray();
        var pendingModes=pending.Select(p=>{
            var symbol=Symbols.GetSymbol(p.SymbolName);
            int mode=NativeDirectionalEligibility.FromAlgoTradingMode(symbol.TradingMode.ToString());
            return new{Mode=mode,MayExecute=NativeDirectionalEligibility.AllowsAcceptedPendingExecution(mode),
                CancellationMode=NativeDirectionalEligibility.CancelsAcceptedPending(mode)};
        }).GroupBy(x=>x).Select(g=>new{g.Key.Mode,g.Key.MayExecute,g.Key.CancellationMode,Count=g.Count()})
            .OrderBy(x=>x.Mode).ToArray();
        string status=JsonSerializer.Serialize(new{Positions=rows.Select(x=>new{x.Position,x.MarketOpen,x.ClosePermitted,x.TradingMode,x.OpenNow,SessionClosesSecond=x.SessionClosesAt/1000L,x.Action,x.Reason,x.EconomicDominanceDemonstrated}).ToArray(),Pending=pending.Length,PendingModeObservation=pendingModes,
            PeakKnown=false,LossComponentsPriced=false,OrdersTransmitted=0});
        if(status!=_lastExecutionExposure){Print("MXM native execution exposure review (observation only): "+status);_lastExecutionExposure=status;}
    }
}
#endif
