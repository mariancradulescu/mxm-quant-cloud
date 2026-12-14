using System.Security.Cryptography;
using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    // Restore the exact final states and recompute only the original terminal
    // market frame. No Advance, pilot, branch or policy call is made.
    public static int RunRemainingGapReadback(string inputFile,string stateFile,string outputFile)
    {
        using var input=File.OpenRead(inputFile);
        string digest=Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
        input.Position=0;
        var source=JsonSerializer.Deserialize<Source>(input,Json)??throw new InvalidDataException("GAP_READBACK_SOURCE");
        using var doc=JsonDocument.Parse(File.ReadAllBytes(stateFile));
        var root=doc.RootElement;
        if(root.GetProperty("InputSha256").GetString()!=digest||
            root.GetProperty("SourceRun").GetString()!=source.SourceRun||
            root.GetProperty("ProtocolSha256").GetString()!=source.ProtocolSha256||
            root.GetProperty("Start").GetInt64()!=source.Start||root.GetProperty("End").GetInt64()!=source.End||
            root.GetProperty("Stage").GetString()!="branches"||
            root.GetProperty("Orders").GetInt32()!=0||root.GetProperty("BrokerRequests").GetInt32()!=0||
            root.GetProperty("CloudActivated").GetBoolean())
            throw new InvalidDataException("GAP_READBACK_BINDING");
        var state=root.GetProperty("Result").Deserialize<NativeFundedActionResearch.RemainingWork>(Json)
            ??throw new InvalidDataException("GAP_READBACK_STATE");
        if(!state.Complete||state.Status!="REMAINING_FORK_EARLY_PATH_UNSUPPORTED"||state.Branches.Length!=0||
            !state.CaptureObservedPath||!state.Chunks.Any(c=>c.Gap)||state.Chunks.Any(c=>c.Risk))
            throw new InvalidDataException("GAP_READBACK_NOT_ORIGINAL_REFUSAL");
        var markets=source.Markets.Select(m=>new MarketStream(m)).ToArray();
        var currency=markets.Single(m=>m.Source.Name=="EURUSD");
        var evidence=new List<object>();int originalGuardWitnesses=0;
        foreach(var chunk in state.Chunks.Where(c=>c.Gap))
        {
            long at=checked(source.Start+NativeIntegratedEconomicPolicy.ClockOffsetMs+
                chunk.LastIndex*NativeIntegratedLifecycle.IntervalMs);
            if(at<state.Offer.At||at>=source.End||chunk.Checkpoints is null||chunk.ObservedPath is null||
                chunk.Checkpoints.Length!=chunk.Volumes.Length)
                throw new InvalidDataException("GAP_READBACK_TERMINAL_CLOCK");
            var fx=currency.At(at);
            bool fxReady=fx is not null&&NativeClosedMarketContext.QuoteWitness(at,fx.BidAt,fx.AskAt,30_000L) is not null;
            var observations=!fxReady?Array.Empty<Ucp1MarketFrame>():markets.Where(m=>m.Source.Contract.ObservedAtUtcMs>0)
                .Select(m=>m.Frame(at,fx!,closedContext:true)).OfType<Ucp1MarketFrame>().ToArray();
            for(int j=0;j<chunk.Volumes.Length;j++)
            {
                var residual=chunk.Volumes[j];
                var sample=chunk.ObservedPath.Last(x=>x.ResidualUnits==residual);
                var engine=NativeUnifiedPortfolioEngine.Restore(chunk.Checkpoints[j]);
                var summary=engine.ModelSummary;
                if(sample.At!=at||!sample.IntraframeEventRosterObserved||sample.IntervalExposureSymbols is null||
                    sample.Book.EventChainHash!=summary.EventChainHash||sample.Book.LiquidationEquityEur!=summary.LiquidationEquityEur||
                    sample.Book.OpenPositions!=summary.OpenPositions||sample.Book.PendingIntents!=summary.PendingIntents)
                    throw new InvalidDataException("GAP_READBACK_SAMPLE_BINDING");
                var active=engine.ActiveSymbols;
                var all=active.Concat(sample.IntervalExposureSymbols).Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal);
                var missing=new List<string>();
                var facts=new List<object>();
                foreach(string symbol in all)
                {
                    var market=markets.SingleOrDefault(x=>x.Source.Name==symbol);
                    var quote=market?.At(at);
                    var frame=observations.SingleOrDefault(x=>x.Symbol==symbol);
                    var reasons=new List<string>();
                    if(!fxReady)reasons.Add("EURUSD_CONVERSION_QUOTE_ABSENT_OR_STALE");
                    if(market is null)reasons.Add("SOURCE_MARKET_ABSENT");
                    else
                    {
                        var m=market.Source;
                        if(m.Contract.ObservedAtUtcMs<=0)reasons.Add("CONTRACT_OBSERVATION_ABSENT");
                        if(!m.CostTermsComplete)reasons.Add("COST_TERMS_INCOMPLETE");
                        if(m.TradingMode!=0||m.EnabledAtCapture is false)reasons.Add("TRADING_TERMS_DISABLED");
                        if(!m.Contract.OriginalBrokerAuthenticated||m.Contract.Symbol!=m.Name||m.Margin.Length==0)
                            reasons.Add("CONTRACT_OR_MARGIN_AUTHORITY_MISSING");
                        if(quote is null)reasons.Add("MARKET_QUOTE_ABSENT");
                        else
                        {
                            if(quote.BidAt>at||at-quote.BidAt>30000L)reasons.Add("BID_CLOCK_UNSUPPORTED");
                            if(quote.AskAt>at||at-quote.AskAt>30000L)reasons.Add("ASK_CLOCK_UNSUPPORTED");
                            if(quote.Path?.Complete!=true)reasons.Add("SOURCE_INTERVAL_PATH_INCOMPLETE");
                        }
                    }
                    if(frame?.Integrated?.Path?.Complete!=true)
                    {
                        missing.Add(symbol);
                        if(reasons.Count==0)reasons.Add(frame is null?"FRAME_NOT_MATERIALIZED":"INTEGRATED_PATH_INCOMPLETE");
                    }
                    facts.Add(new{Symbol=symbol,TerminalPlan=active.Contains(symbol,StringComparer.Ordinal),
                        IntervalExposure=sample.IntervalExposureSymbols.Contains(symbol,StringComparer.Ordinal),
                        MarketFramePresent=frame is not null,CompletePath=frame?.Integrated?.Path?.Complete==true,
                        BidAt=quote?.BidAt,AskAt=quote?.AskAt,Reasons=reasons});
                }
                bool unknownEquity=summary.OpenPositions>0&&summary.LiquidationEquityEur is null;
                string[] originalMissing=missing.Where(x=>active.Contains(x,StringComparer.Ordinal)).ToArray();
                bool originalGuard=unknownEquity||originalMissing.Length>0;
                if(originalGuard)originalGuardWitnesses++;
                evidence.Add(new{At=at,ResidualUnits=residual,TerminalPlanSymbols=active,
                    IntervalExposureSymbols=sample.IntervalExposureSymbols,OriginalGuardTriggered=originalGuard,
                    OriginalMissingPathSymbols=originalMissing,ExpandedMissingPathSymbols=missing,
                    HeldLiquidationEquityUnknown=unknownEquity,FundingChargeAuthorityKnown=sample.RecordedFundingChargeAuthorityKnown,
                    ObservedFundingCapitalPresent=sample.FundingCapital is not null,FxReady=fxReady,FxBidAt=fx?.BidAt,FxAskAt=fx?.AskAt,
                    SourceFacts=facts,OriginalEventChainHash=summary.EventChainHash});
            }
        }
        if(originalGuardWitnesses==0)throw new InvalidDataException("GAP_READBACK_ORIGINAL_GUARD_NOT_REPRODUCED");
        using var output=new FileStream(outputFile,FileMode.CreateNew);
        JsonSerializer.Serialize(output,new{SourceSha256=digest,OriginalStatus=state.Status,OriginalGuardWitnesses=originalGuardWitnesses,
            OriginalOfferAt=state.Offer.At,OriginalAdvancedFrames=state.AdvancedFrames,
            Evidence=evidence,OriginalPilotReplays=0,BranchAdvances=0,Orders=0,CloudActivated=false,
            ContinuousIntervalCertified=false,PortfolioQualified=false},Json);
        return 0;
    }
}
