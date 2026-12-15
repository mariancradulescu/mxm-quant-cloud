#if MXM_OPERATIONAL_RECOVERY
using System;
using System.Collections.Generic;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Internals;
using Mxm.Core;
namespace cAlgo.Robots;
public sealed partial class MxmCloud
{
    // Exact 61-symbol monetary research roster, not the broker's thousands of contracts.
    static readonly string[] EconomicUniverse=NativeOfficialAssetClasses.Captured.Keys.ToArray();
    string? OfficialClass(string name,long at)=>NativeOfficialAssetClasses.ResolveLiveDiagnostic(name,Account.BrokerName,Account.IsLive,Account.Asset.Name,at);
    int _sweep;
    bool _modelHistoryDirty=true;
    long _modelHour=-1,_modelAt=-1;
    string _modelRoster="";
    NativeSourceSeries[]? _predictiveSources;
    NativeWitnessedBar[][]? _h1Witnesses;
    NativeTimeframeSourceSeries[]? _informationalTimeframes;
    readonly Dictionary<string,NativeInformationalLaneCache> _informationLanes=new(StringComparer.Ordinal);
    readonly Dictionary<string,Action<SymbolTickEventArgs>> _tickSubscribed=new(StringComparer.Ordinal);
    readonly Dictionary<string,Action> _barUnsubscribe=new(StringComparer.Ordinal);
    readonly Dictionary<string,(int Count,string Reason,long At)> _marketDiagnostics=new(StringComparer.Ordinal);
    string[] _discovery=Array.Empty<string>();
    long _discoveryEpoch=-1;
    void MarketDiagnostic(string key,string reason,long at)
    {
        var old=_marketDiagnostics.GetValueOrDefault(key);
        _marketDiagnostics[key]=(old.Count+1,reason,at);
        if(old.Reason!=reason||at-old.At>300000L)Print("Economic lane {0}: {1}; occurrences {2}; other lanes continue.",key,reason,old.Count+1);
    }
    // Resource bounds control residency and acquisition cadence, not economic
    // eligibility or a permanent spread-ranked subset. All enabled symbols
    // rotate through the native information reader independently of quotes.
    const long DiscoveryResidenceMs=15*60_000L;
    const int DiscoveryAcquisitionBudget=16;
    IEnumerable<string> Discover(long at,HashSet<string> forced)
    {
        long epoch=at/DiscoveryResidenceMs;
        if(epoch!=_discoveryEpoch)
        {
            var active=NativeClosedInformationalHistory.InventoryWorkingSet(Symbols.Enabled,
                EconomicUniverse,at,DiscoveryResidenceMs,DiscoveryAcquisitionBudget);
            _discovery=active;
            _discoveryEpoch=epoch;
        }
        // Keep the entire permanent roster and every current Held/Pending
        // symbol, including a formerly discovered symbol after rotation.
        var keep=EconomicUniverse.Concat(_discovery).Concat(forced).ToHashSet(StringComparer.Ordinal);
        foreach(string name in _tickSubscribed.Keys.Where(n=>!keep.Contains(n)).ToArray())
        {
            if(_tickSubscribed.Remove(name,out var handler))
                try{Symbols.GetSymbol(name).Tick-=handler;}
                catch(Exception e){MarketDiagnostic(name,"TICK_RELEASE_"+e.GetType().Name+":"+e.Message,at);}
        }
        foreach(string key in _markets.Keys.Where(k=>!keep.Contains(k[..k.LastIndexOf('|')])).ToArray())
        {
            if(_barUnsubscribe.Remove(key,out var unsubscribe))unsubscribe();
            _markets.Remove(key);_loadingSince.Remove(key);_nextLoad.Remove(key);_informationLanes.Remove(key);
            _modelHistoryDirty=true;
        }
        return _discovery;
    }
        static NativeProtectionTake[] ReadTakes(AbsoluteTakeProfitProtections? a,RelativeTakeProfitProtections? r=null)
    {
        var rows=new List<NativeProtectionTake>();
        if(a is not null)
        {
            foreach(var p in new[]{a.FirstTakeProfit,a.SecondTakeProfit,a.ThirdTakeProfit,a.FourthTakeProfit})
                if(p is not null)rows.Add(new((decimal)p.Volume,(decimal)p.Price,false));
            if(a.LastTakeProfit is not null)rows.Add(new(null,(decimal)a.LastTakeProfit.Price,false));
        }
        else if(r is not null)
        {
            foreach(var p in new[]{r.FirstTakeProfit,r.SecondTakeProfit,r.ThirdTakeProfit,r.FourthTakeProfit})
                if(p is not null)rows.Add(new((decimal)p.Volume,(decimal)p.Distance,true));
            if(r.LastTakeProfit is not null)rows.Add(new(null,(decimal)r.LastTakeProfit.Distance,true));
        }
        return rows.ToArray();
    }
    static NativeProtectionBreakEven? BreakEven(StopLossBreakEven? b)
        =>b is null?null:new((decimal)b.TriggerDistance,(decimal)b.Offset);
    static NativeServerProtection ReadProtection(Position p,long at)
        =>new("POSITION",p.Id.ToString(),p.SymbolName,p.TradeType==TradeType.Buy?1:-1,(decimal)p.VolumeInUnits,at,
            Price(p.StopLoss),p.HasTrailingStop,BreakEven(p.StopLossBreakEven),p.StopLossTriggerMethod?.ToString(),
            ReadTakes(p.AbsoluteTakeProfitProtections),null,null,null,null,null,true);
    static NativeServerProtection ReadProtection(PendingOrder p,long at)
        =>new("PENDING",p.Id.ToString(),p.SymbolName,p.TradeType==TradeType.Buy?1:-1,(decimal)p.VolumeInUnits,at,
            Price(p.StopLoss),p.HasTrailingStop,BreakEven(p.StopLossBreakEven),p.StopLossTriggerMethod?.ToString(),
            ReadTakes(p.AbsoluteTakeProfitProtections,p.RelativeTakeProfitProtections),
            p.ExpirationTime.HasValue?Stamp(p.ExpirationTime.Value):null,p.OrderType.ToString(),p.ProtectionType.ToString(),
            Price(p.StopLimitRangePips),p.StopOrderTriggerMethod?.ToString(),true);
    static TimeFrame PlatformFrame(NativeBarTimeframe t)=>t switch{
        NativeBarTimeframe.M1=>TimeFrame.Minute,NativeBarTimeframe.M5=>TimeFrame.Minute5,
        NativeBarTimeframe.M15=>TimeFrame.Minute15,NativeBarTimeframe.M30=>TimeFrame.Minute30,
        NativeBarTimeframe.H1=>TimeFrame.Hour,NativeBarTimeframe.H4=>TimeFrame.Hour4,_=>TimeFrame.Daily};
    NativeBarWindow Window(string symbol,NativeBarRequirement req,long at,long? tick,bool mayAcquire)
    {
        string key=symbol+"|"+req.Timeframe;
        if(!_markets.TryGetValue(key,out var bars))
        {
            if(!mayAcquire)return NativeClosedMarketContext.History(req,at,tick,"CTRADER_ALGO_BARS_NOT_YET_ACQUIRED",null);
            bars=MarketData.GetBars(PlatformFrame(req.Timeframe),symbol);_markets.Add(key,bars);_modelHistoryDirty=true;
            Action<BarsHistoryLoadedEventArgs> reload=_=>{if(!_markets.TryGetValue(key,out var current)||!ReferenceEquals(current,bars))return;_loadingSince.Remove(key);_dirty=true;_historyDirty=true;_modelHistoryDirty=true;if(_informationLanes.TryGetValue(key,out var lane))lane.Invalidate();};
            Action<BarClosedEventArgs> closed=_=>{if(!_markets.TryGetValue(key,out var current)||!ReferenceEquals(current,bars))return;_dirty=true;if(req.Timeframe==NativeBarTimeframe.H1)_modelHistoryDirty=true;if(_informationLanes.TryGetValue(key,out var lane))lane.Invalidate();};
            bars.Reloaded+=reload;bars.BarClosed+=closed;
            _barUnsubscribe[key]=()=>{bars.Reloaded-=reload;bars.BarClosed-=closed;};
        }
        if(_loadingSince.TryGetValue(key,out long requested)&&at-requested>=120000L)_loadingSince.Remove(key);
        if(mayAcquire&&bars.Count<Math.Max(req.Count+1,req.Timeframe==NativeBarTimeframe.M5?98:0)&&
            !_loadingSince.ContainsKey(key)&&at>=_nextLoad.GetValueOrDefault(key))
        {
            _loadingSince[key]=at;_nextLoad[key]=at+60000L;
            try{bars.LoadMoreHistoryAsync(result=>{
                if(!_markets.TryGetValue(key,out var current)||!ReferenceEquals(current,bars))return;
                if(_loadingSince.GetValueOrDefault(key)==at)_loadingSince.Remove(key);
                // Zero history is retried later, rather than permanently disabling a lane.
                _dirty=true;_modelHistoryDirty=true;if(_informationLanes.TryGetValue(key,out var lane))lane.Invalidate();
            });}
            catch(Exception e){_loadingSince.Remove(key);_dirty=true;MarketDiagnostic(key,"LOAD_"+e.GetType().Name+":"+e.Message,at);}
        }
        long width=NativeClosedMarketContext.Duration(req.Timeframe);
        return NativeClosedMarketContext.Platform(req,at,tick,bars.Count,i=>Stamp(bars.OpenTimes[i]),
            i=>new(Stamp(bars.OpenTimes[i]),Stamp(bars.OpenTimes[i])+width,(decimal)bars.OpenPrices[i],
                (decimal)bars.HighPrices[i],(decimal)bars.LowPrices[i],(decimal)bars.ClosePrices[i],(long)bars.TickVolumes[i]));
    }
    long _fxClock=-1;
    long _fxTickReads,_fxTickReadElapsed;
    readonly NativeFxObservationCensus _fxCensus=new();
    readonly Dictionary<string,long> _fxConverterObserved=new(StringComparer.Ordinal);
    readonly Dictionary<string,NativeOriginalFxHop?> _fxObservations=new(StringComparer.Ordinal);
    NativeOriginalFxHop? CurrentFxObservation(string name,long at)
    {
        if(_fxClock!=at){_fxClock=at;_fxObservations.Clear();}
        if(_fxObservations.TryGetValue(name,out var cached))return cached;
        NativeOriginalFxHop? value=null;
        try
        {
            if(Symbols.Exists(name))
            {
                var s=Symbols.GetSymbol(name);
                var watch=System.Diagnostics.Stopwatch.StartNew();
                Ticks ticks;
                try{ticks=MarketData.GetTicks(name);}
                finally{watch.Stop();_fxTickReads++;_fxTickReadElapsed+=watch.ElapsedTicks;}
                var selected=ReadNativeAsOfTicks(ticks,at,NativeCurrentFxRoutes.MaximumAgeMs);
                if(selected.Tick is {} point)
                    value=new(name,s.BaseAsset.Name,s.QuoteAsset.Name,point.At,point.Bid,point.Ask,false);
                else MarketDiagnostic(name,"FX_"+selected.Status,at);
            }
        }
        catch(Exception e){MarketDiagnostic(name,"FX_SOURCE_"+e.GetType().Name,at);}
        _fxObservations[name]=value;return value;
    }
    NativeOriginalFxHop[]? CurrentRoute(string asset,long at)
    {
        if(asset=="EUR")return Array.Empty<NativeOriginalFxHop>();
        var direct=new[]{asset+"EUR","EUR"+asset}.Select(n=>CurrentFxObservation(n,at)).OfType<NativeOriginalFxHop>().ToArray();
        if(NativeCurrentFxRoutes.Resolve(asset,at,direct) is { } route){ObserveNativeFx(asset,at,route);return route;}
        // Discover alternatives from documented native base/quote identities
        // of the existing authenticated Forex (Spot) roster, scoped to the
        // matching account. Never infer a new CFD bridge from its name alone.
        // This is a conservative fallback candidate, not full universe coverage.
        var candidates=NativeOfficialAssetClasses.Captured.Keys.Where(n=>OfficialClass(n,at)=="Forex (Spot)")
            .Concat(new[]{asset+"USD","USD"+asset,"USDEUR","EURUSD"}).Distinct(StringComparer.Ordinal);
        var alternate=NativeCurrentFxRoutes.Resolve(asset,at,direct.Concat(candidates.Select(n=>CurrentFxObservation(n,at)).OfType<NativeOriginalFxHop>()));
        ObserveNativeFx(asset,at,alternate);return alternate;
    }
    // Observe the documented native provider converter in both directions
    // and both signs. The one-minute diagnostic cadence bounds extra calls;
    // it does not cap the route selection, economic universe or future policy.
    void ObserveNativeFx(string asset,long at,NativeOriginalFxHop[]? route)
    {
        if(_fxConverterObserved.TryGetValue(asset,out long previous)&&at>=previous&&at-previous<60000L){_fxCensus.Skip(asset);return;}
        _fxConverterObserved[asset]=at;
        var diagnosticWatch=System.Diagnostics.Stopwatch.StartNew();
        string censusStatus="DIAGNOSTIC_EXCEPTION";
        try
        {
            NativeOriginalFxRate? raw=route is null?null:NativeBrokerContractCosts.ComposeCurrentAlgoQuoteToEur(asset,at,route);
            var watch=System.Diagnostics.Stopwatch.StartNew();
            double Read(double amount,string from,string to)
            {
                try{return AssetConverter.Convert(amount,from,to);}
                catch(Exception){return double.NaN;}
            }
            long before=Stamp(Server.TimeInUtc);
            double forward=Read(1d,asset,"EUR"),negative=Read(-1d,asset,"EUR"),reverse=Read(1d,"EUR",asset);
            long after=Stamp(Server.TimeInUtc);watch.Stop();
            var value=NativeFxConverterParity.Compare(asset,at,before,after,forward,negative,reverse,raw);
            censusStatus=value.Status;
            Print("FX native comparison {0}: {1}; same clock {2}; raw legs {3}; credit delta bps {4}; signed debit delta bps {5}; reverse debit delta bps {6}; converter ms {7}. Observation only.",
                asset,value.Status,value.SameClock,value.RawLegs,value.CreditDifferenceBps,value.SignedDebitDifferenceBps,value.ReverseDebitDifferenceBps,watch.Elapsed.TotalMilliseconds);
        }
        catch(Exception e){MarketDiagnostic(asset,"FX_CONVERTER_DIAGNOSTIC_"+e.GetType().Name,at);}
        finally{diagnosticWatch.Stop();_fxCensus.Observe(asset,censusStatus,diagnosticWatch.Elapsed.TotalMilliseconds);}
    }
    static NativeObservedContractTerms? ReadNativeContract(Symbol market,long at)
    {
        int feeType=(int)market.CommissionType+1;
        if(feeType is <1 or >4)return null;
        int pipPosition=0;
        decimal pip=(decimal)market.PipSize;
        while(pip>0m&&pip<1m&&pipPosition<18){pip*=10m;pipPosition++;}
        if(pip!=1m)return null;
        string minimumAsset=market.MinCommissionType==SymbolMinCommissionType.QuoteAsset
            ?market.QuoteAsset.Name:market.MinCommissionAsset?.Name??"";
        int? triple=market.Swap3DaysRollover is DayOfWeek weekday?weekday==DayOfWeek.Sunday?7:(int)weekday:null;
        int? swapType=market.SwapCalculationType switch
        {
            SymbolSwapCalculationType.Pips=>0,
            SymbolSwapCalculationType.Percentage=>1,
            _ when market.SwapCalculationType.ToString()=="Points"=>2,
            _=>null
        };
        decimal? Rate(double value)
        {
            if(!double.IsFinite(value))return null;
            decimal rate=(decimal)value;
            return rate==0m&&value!=0d?null:rate;
        }
        return new(market.Name,market.QuoteAsset.Name,at,(decimal)market.VolumeInUnitsMin,
            (decimal)market.VolumeInUnitsStep,(decimal)market.VolumeInUnitsMax,(decimal)market.LotSize,
            feeType,checked((long)decimal.Round((decimal)market.Commission*(feeType==3?100_000m:100_000_000m))),
            (int)market.MinCommissionType+1,checked((long)decimal.Round((decimal)market.MinCommission*100_000_000m)),
            minimumAsset,checked((int)Math.Round(market.PnLConversionFeeRate*10_000d)),
            swapType,Rate(market.SwapLong),Rate(market.SwapShort),pipPosition,
            null,null,triple,null,null,false,false);
    }
    Ucp1MarketFrame? EconomicMarket(string name,long at,bool acquire,bool valuationOnly=false,NativeRecoverySnapshot? account=null)
    {
        var s=Symbols.GetSymbol(name);
        int mode=NativeDirectionalEligibility.FromAlgoTradingMode(s.TradingMode.ToString());
        if(!valuationOnly&&(mode!=0||!s.IsTradingEnabled||!s.MarketHours.IsOpened()))
        {MarketDiagnostic(name,"OPENING_MODE_UNAVAILABLE_INFORMATION_RETAINED",at);return null;}
        var ticks=MarketData.GetTicks(name);
        if(!_tickSubscribed.ContainsKey(name))
        {Action<SymbolTickEventArgs> handler=_=>_dirty=true;_tickSubscribed.Add(name,handler);s.Tick+=handler;}
        if(ticks.Count==0)
        {MarketDiagnostic(name,"NO_TICKS_OR_OPENING_MODE_UNAVAILABLE",at);return null;}
        var selected=ReadNativeAsOfTicks(ticks,at,60000L);
        if(selected.Tick is not {} last){MarketDiagnostic(name,"QUOTE_"+selected.Status,at);return null;}
        long witness=last.At;
        var terms=ReadNativeContract(s,at);if(terms is null)return null;
        var route=CurrentRoute(terms.QuoteAsset,at);if(route is null)return null;
        var fx=NativeBrokerContractCosts.ComposeCurrentAlgoQuoteToEur(terms.QuoteAsset,at,route);
        var usdRoute=CurrentRoute("USD",at);
        var feeRoute=terms.MinimumCommissionAsset is {Length:>0} a?CurrentRoute(a,at):null;
        decimal usd=usdRoute is null?0:NativeBrokerContractCosts.ComposeCurrentAlgoQuoteToEur("USD",at,usdRoute).DebitToEur;
        decimal? fee=feeRoute is null?null:NativeBrokerContractCosts.ComposeCurrentAlgoQuoteToEur(terms.MinimumCommissionAsset!,at,feeRoute).DebitToEur;
        // Held-only monetary observation must not query or fabricate the
        // new-entry margin. The normal opening lane still requires it.
        decimal margin=valuationOnly?0m:(decimal)Math.Max(s.GetEstimatedMargin(TradeType.Buy,s.VolumeInUnitsMin),
            s.GetEstimatedMargin(TradeType.Sell,s.VolumeInUnitsMin));
        if(!valuationOnly&&margin<=0)return null;
        var costContext=new NativeMarketCostContext(at,(decimal)last.Bid,(decimal)last.Ask,
            fx.CreditToEur,fx.DebitToEur,usd,fee,margin,terms.MinimumUnits,0);
        var q=valuationOnly?NativeBrokerContractCosts.QuoteCurrentAlgoHeldBothDirections(terms,costContext):
            NativeBrokerContractCosts.QuoteCurrentAlgoBothDirections(terms,costContext).Quote;
        var windows=NativeClosedMarketContext.CoverageWindows.Select(w=>Window(name,w,at,witness,acquire)).ToArray();
        var context=new NativeBarContext(at,windows);
        var market=new Ucp1MarketFrame(name,q,terms,context.For(NativeBarTimeframe.M5).Bars,context.For(NativeBarTimeframe.M15).Bars,0,
            valuationOnly?"NATIVE_CURRENT_HELD_MONETARY_ONLY_MARGIN_UNKNOWN_NOT_FILLS":
            "NATIVE_CURRENT_BID_ASK_TERMS_PLANNING_ZERO_ASSUMED_SLIPPAGE_NOT_FILLS")
            {ClosedBars=context,EurTickSize=(decimal)s.TickSize,OfficialAssetClass=OfficialClass(name,at)};
        if(account is null)return market;
        // Missing/unsupported admin charge does not disable the price lane.
        try{return NativeCurrentZeroTariffFunding.Attach(market,account,at,s.AdministrativeCharge==0d?0m:(decimal?)null);}
        catch(Exception e){MarketDiagnostic(name,"FUNDING_CURRENT_TERMS_"+e.GetType().Name,at);return market;}
    }
    NativeTimeframeSourceSeries InformationalSeries(string name,NativeBarTimeframe tf,long at)
    {
        try
        {
            if(!_markets.TryGetValue(name+"|"+tf,out var b))return new(name,tf,Array.Empty<NativeWitnessedBar>());
            long width=NativeClosedMarketContext.Duration(tf);
            string key=name+"|"+tf;
            if(!_informationLanes.TryGetValue(key,out var lane))_informationLanes.Add(key,lane=new());
            var rows=lane.Read(at,b.Count,i=>Stamp(b.OpenTimes[i]),i=>
                new(Stamp(b.OpenTimes[i]),Stamp(b.OpenTimes[i])+width,(decimal)b.OpenPrices[i],
                    (decimal)b.HighPrices[i],(decimal)b.LowPrices[i],(decimal)b.ClosePrices[i],(long)b.TickVolumes[i]),
                NativeComplementaryTimeframes.HistoryBars(tf));
            return new(name,tf,rows);
        }
        catch(Exception e){MarketDiagnostic(name+"|"+tf,"INFORMATIONAL_SERIES_"+e.GetType().Name+":"+e.Message,at);return new(name,tf,Array.Empty<NativeWitnessedBar>());}
    }
    void ObserveEconomic(NativeRecoverySnapshot account,bool changed,NativeRestartExposureReport exposure)
    {
        long at=Stamp(Server.TimeInUtc);
        var forced=account.Positions.Select(x=>x.Symbol).Concat(account.Pending.Select(x=>x.Symbol)).Append(SymbolName)
            .Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        var names=EconomicUniverse.Concat(Discover(at,forced)).Concat(forced).Distinct(StringComparer.Ordinal).Where(Symbols.Exists).ToArray();
        if(at<_modelAt){_modelHistoryDirty=true;_predictiveSources=null;_h1Witnesses=null;_informationalTimeframes=null;_informationLanes.Clear();_loadingSince.Clear();_nextLoad.Clear();}
        _modelAt=at;
        var acquire=NativeClosedInformationalHistory.NextAcquisitionBatch(names,8,ref _sweep)
            .Concat(forced.Where(Symbols.Exists)).ToHashSet(StringComparer.Ordinal);
        // Acquisition is not an executable decision. Request existing coverage
        // windows even when BID/ASK, FX, margin or commission are unavailable.
        // Null witness does not authorize an executable bar window. H1 price
        // learning later reads only native successor-witnessed closed bars.
        foreach(string name in acquire)
            foreach(var requirement in NativeClosedMarketContext.CoverageWindows)
            {
                var wanted=new NativeBarRequirement(requirement.Timeframe,
                    NativeComplementaryTimeframes.HistoryBars(requirement.Timeframe));
                try{Window(name,wanted,at,null,true);}
                catch(Exception e){MarketDiagnostic(name+"|"+wanted.Timeframe,"INFORMATION_ACQUIRE_"+e.GetType().Name,at);}
            }
        var markets=new List<Ucp1MarketFrame>();
        var heldMarks=new List<LedgerQuote>();
        var heldManagement=new List<Ucp1MarketFrame>();
        var heldSymbols=account.Positions.Select(p=>p.Symbol).ToHashSet(StringComparer.Ordinal);
        foreach(string name in names)
        {
            // An opening-only refusal or exception must not suppress the
            // independently eligible existing-position observation.
            try
            {
                if(EconomicMarket(name,at,acquire.Contains(name),account:account) is { } m)
                {markets.Add(m);continue;}
            }
            catch(Exception e){MarketDiagnostic(name,e.GetType().Name+":"+e.Message,at);}
            if(!heldSymbols.Contains(name))continue;
            try
            {
                if(EconomicMarket(name,at,false,valuationOnly:true,account:account) is not { } held)continue;
                var symbol=Symbols.GetSymbol(name);
                int mode=NativeDirectionalEligibility.FromAlgoTradingMode(symbol.TradingMode.ToString());
                bool closePermitted=symbol.MarketHours.IsOpened()&&account.Positions.Any(p=>p.Symbol==name&&
                    NativeDirectionalEligibility.AllowsHeldClose(mode,symbol.IsTradingEnabled,p.Side));
                if(closePermitted)heldManagement.Add(held);
                else heldMarks.Add(held.Quote);
            }
            catch(Exception e){MarketDiagnostic(name,"HELD_MONETARY_"+e.GetType().Name+":"+e.Message,at);}
        }
        string roster=string.Join("|",names.OrderBy(n=>n,StringComparer.Ordinal));
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var observed=names.OrderBy(n=>n,StringComparer.Ordinal).SelectMany(n=>NativeClosedMarketContext.CoverageWindows.Select(w=>InformationalSeries(n,w.Timeframe,at))).ToArray();
        if(_informationalTimeframes is null||observed.Length!=_informationalTimeframes.Length||
            !observed.Zip(_informationalTimeframes,(a,b)=>a.Symbol==b.Symbol&&a.Timeframe==b.Timeframe&&ReferenceEquals(a.Bars,b.Bars)).All(x=>x))
            _informationalTimeframes=observed;
        // Derive both H1 consumers from the same successor-witnessed lanes.
        var h1=observed.Where(s=>s.Timeframe==NativeBarTimeframe.H1).ToArray();
        if(_predictiveSources is null||_h1Witnesses is null||_modelHistoryDirty||_modelHour!=at/3600000L||_modelRoster!=roster||
            h1.Length!=_h1Witnesses.Length||!h1.Zip(_h1Witnesses,(a,b)=>ReferenceEquals(a.Bars,b)).All(x=>x))
        {
            _predictiveSources=h1.Select(s=>new NativeSourceSeries(s.Symbol,OfficialClass(s.Symbol,at),s.Bars.Select(b=>b.Bar).ToArray())).ToArray();
            _h1Witnesses=h1.Select(s=>s.Bars).ToArray();
            _modelHistoryDirty=false;_modelHour=at/3600000L;_modelRoster=roster;
        }
        // Stop observation is operation-specific: it must survive absence of
        // FX, fees, opening margin or the executable forecast frame. Read the
        // existing paired native as-of lane once per actually Held symbol.
        var protection=new List<NativeHeldTradeSideObservation>();
        foreach(string name in heldSymbols.OrderBy(x=>x,StringComparer.Ordinal))
        {
            try
            {
                var s=Symbols.GetSymbol(name);
                var tick=ReadNativeAsOfTicks(MarketData.GetTicks(name),at,30000L).Tick;
                int mode=NativeDirectionalEligibility.FromAlgoTradingMode(s.TradingMode.ToString());
                bool marketOpen=s.MarketHours.IsOpened();
                foreach(var p in account.Positions.Where(p=>p.Symbol==name))
                    protection.Add(new(p.Id,p.Symbol,p.Side,at,tick?.Bid,tick?.At??-1L,tick is not null,
                        tick?.Ask,tick?.At??-1L,tick is not null,
                        marketOpen&&NativeDirectionalEligibility.AllowsHeldClose(mode,s.IsTradingEnabled,p.Side)));
            }
            catch(Exception e)
            {
                MarketDiagnostic(name,"HELD_TRADE_SIDE_"+e.GetType().Name,at);
                foreach(var p in account.Positions.Where(p=>p.Symbol==name))
                    protection.Add(new(p.Id,p.Symbol,p.Side,at,null,-1L,false,null,-1L,false,false));
            }
        }
        var report=NativeAutonomousEconomicContext.Rebuild(account,new(at,markets.ToArray()){ContextualH1Sources=_predictiveSources,
            ConditionalHoldingValuations=heldMarks.Count==0?null:heldMarks.ToArray(),InformationalTimeframes=_informationalTimeframes},
            exposure:exposure,heldManagementMarkets:heldManagement.ToArray(),heldTradeSides:protection.ToArray());
        watch.Stop();
        if(changed&&report.RestartGate is { } gate)Print("Restart decision {0}; blockers {1}; protection review {2}; order authority {3}.",
            gate.Decision,string.Join("|",gate.Reasons),gate.ProtectionReviewRequired,gate.OrdersEnabled);
        if(changed)
        {
            var census=_fxCensus.Snapshot();
            Print("FX observation census: opportunities {0}; throttled {1}; sampled {2}; comparable {3}; clock changed {4}; no raw route {5}; direction unavailable {6}; diagnostic exception {7}; distinct assets {8}; sample ms {9}; max ms {10}. No money authority.",census.Opportunities,census.Throttled,census.Sampled,census.Comparable,census.ClockChanged,census.NoRawRoute,census.DirectionUnavailable,census.DiagnosticException,census.DistinctAssets,census.TotalMs,census.MaximumMs);
        }
        if(changed)Print("FX native tick acquisitions {0}; cumulative synchronous acquisition ms {1}.",_fxTickReads,1000d*_fxTickReadElapsed/System.Diagnostics.Stopwatch.Frequency);
        if(changed)Print("Economic model CPU ms {0}, native price models {1}, diagnostic lanes {2}; conditional forecasts; no order authority.",
            watch.Elapsed.TotalMilliseconds,report.ReconstructedPriceModels.Length,_marketDiagnostics.Count);
        if(changed)Print("Economic authority stages: informational symbols {0}; supported multiframe forecasts {1}; positive paired-loss improvements {2}; conditional price proxies {3}; positive executable gross lower {4}; known conditional net lower {5}; positive conditional net lower {6}. No future fill or realized advantage certified.",
            observed.Where(s=>s.Bars.Length>0).Select(s=>s.Symbol).Distinct(StringComparer.Ordinal).Count(),
            report.ComplementaryTimeframePredictions?.Length??0,
            report.ComplementaryTimeframePredictions?.Count(p=>p.SelectedLoss<p.BaselineLoss)??0,
            report.Candidates.Count(c=>c.ConditionalGrossLowerEur.HasValue),
            report.Candidates.Count(c=>c.ConditionalExecutableGrossLowerEur is >0m),
            report.Candidates.Count(c=>c.ConditionalNetLowerAfterFundingCeilingEur.HasValue),
            report.Candidates.Count(c=>c.ConditionalNetLowerAfterFundingCeilingEur is >0m));
        if(changed)Print("Shared Core economic observation: universe {0}, markets {1}, ready windows {2}, geometries {3}, held {4}, pending {5}, history reads {6}, history age ms {7}; expected value/peak unproven; orders disabled.",
            names.Length,report.Markets,report.ReadyWindows,report.Candidates.Length,account.Positions.Length,account.Pending.Length,
            _historyReads,at-_historyAt);
    }
}
#endif
