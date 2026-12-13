using System.IO.Compression;
using Mxm.Core;
internal static partial class Program
{
    record PriorityHeld(string Id,string Symbol,int Side,decimal Units,decimal EntryPrice,decimal SlippagePerSide,
        decimal? OriginalFloating,bool RecoverCandidate,long EntryAt);
    record PriorityBookClock(string Book,long At,string Chain,decimal Cash,int PendingCount,
        bool FundingComplete,bool FundingAuthorityKnown,PriorityHeld[] Held);
    static int RecoverPriorityMoney(string work,string output)
    {
        var env=new EnvironmentData(work,true);
        Check(env.JointPolicy&&env.M.Resume is null&&env.M.From==1727740800000L&&env.M.Until==1733011200000L,"PRIORITY_MONEY_ORIGINAL_SCOPE");
        var rows=Read<PriorityBookClock[]>(Path.Combine(work,"priority-book-clocks.json"));
        Check(rows.Length==207&&rows.Select(x=>(x.Book,x.At)).Distinct().Count()==207&&
            rows.Sum(x=>x.Held.Count(p=>p.RecoverCandidate))==210&&
            rows.Count(x=>x.Held.All(p=>p.OriginalFloating.HasValue||p.RecoverCandidate))==198&&
            rows.All(x=>x.FundingComplete&&x.FundingAuthorityKnown&&x.Held.Length>0&&
                x.Held.Select(p=>p.Id).Distinct().Count()==x.Held.Length&&
                x.Held.All(p=>p.Units>0m&&p.EntryAt<=x.At&&p.EntryPrice>0m&&p.Side is 1 or -1&&
                    (!p.RecoverCandidate||p.OriginalFloating is null))),"PRIORITY_MONEY_AUTHENTIC_POPULATION");
        long scanned=0;int recovered=0,complete=0;var results=new List<object>();var values=new List<decimal>();
        using var raw=File.OpenRead(Path.Combine(work,env.M.Ticks));
        using var stream=new GZipStream(raw,CompressionMode.Decompress,true);
        using var reader=new BinaryReader(stream);Tick? next=Next(reader);
        foreach(var group in rows.GroupBy(x=>x.At).OrderBy(g=>g.Key))
        {
            long at=group.Key;
            while(next is not null&&next.At<=at){env.Update(next);next=Next(reader);scanned++;}
            foreach(var row in group.OrderBy(x=>x.Book,StringComparer.Ordinal))
            {
                var operands=new List<object>();var money=new List<decimal>();bool allKnown=true;
                foreach(var p in row.Held)
                {
                    decimal? value=p.OriginalFloating;decimal? fee=null;string status=value.HasValue?"ORIGINAL_KNOWN_FLOATING":"UNKNOWN_NOT_IN_PRIORITY_POPULATION";
                    long? observedAt=null;string[] route=Array.Empty<string>();
                    if(p.RecoverCandidate)
                    {
                        var a=env.DirectAuthorityAt(p.Symbol,at);
                        string stale=p.Side==1?"DIRECT_ASK_STALE":"DIRECT_BID_STALE";
                        var point=env.Points[p.Symbol][p.Side==1?0:1];
                        bool covered=p.Side==1?a.BidCoverage&&a.BidResponseAtDecisionCovered:a.AskCoverage&&a.AskResponseAtDecisionCovered;
                        if(a.Causes.SequenceEqual(new[]{stale})&&covered&&point.Value is decimal price&&
                            env.TermsBy.TryGetValue(p.Symbol,out var captured)&&captured.SourceAcquiredAt==captured.Terms.Contract.ObservedAtUtcMs&&
                            env.Fx(captured.Terms.Contract.QuoteAsset,at) is {} fx)
                        {
                            var c=captured.Terms.Contract;var usd=env.Fx("USD",at);
                            var minimum=c.MinimumCommissionAsset is string asset?env.Fx(asset,at):null;
                            try
                            {
                                var result=NativeBrokerContractCosts.DeclaredResearchSingleSideLiquidation(env.Scenario(p.Symbol),
                                    at,point.At,p.Side,p.Units,p.EntryPrice,price,p.SlippagePerSide,fx,usd?.DebitToEur??0m,minimum?.DebitToEur);
                                value=result.FloatingAfterExitCostsEur;fee=result.ExitFeeEur;observedAt=point.At;route=fx.RouteSymbols;
                                status="CONDITIONAL_ONE_SIDE_MONETARY_VALUE";recovered++;
                            }
                            catch(ArgumentException error){status=error.Message;}
                        }
                        else status="SOURCE_OR_FX_OPERAND_UNAVAILABLE";
                    }
                    if(value.HasValue)money.Add(value.Value);else allKnown=false;
                    operands.Add(new{p.Id,p.Symbol,p.Side,p.Units,p.EntryAt,p.RecoverCandidate,OriginalFloating=p.OriginalFloating,
                        ConditionalFloatingEur=value,ConditionalExitFeeEur=fee,ObservedSideAt=observedAt,FxRoute=route,Status=status});
                }
                decimal? equity=allKnown?row.Cash+money.Sum():null;
                if(equity.HasValue){complete++;values.Add(equity.Value);}
                results.Add(new{row.Book,row.At,row.Chain,row.Cash,row.PendingCount,row.FundingComplete,row.FundingAuthorityKnown,
                    Operands=operands,ConditionalSampledEquityEur=equity,HistoricalBrokerEquityCertified=false,ExecutionCertified=false,
                    FreeCapitalCertified=false,ContinuousPeakCertified=false});
            }
        }
        Write(Path.Combine(output,"book-clock-restatements.json"),results);
        Write(Path.Combine(output,"summary.json"),new{Study="OWNER_PRIORITY_SINGLE_SIDE_MONETARY_RESTATEMENT_1",
            CandidatePositions=210,RecoveredConditionalFloating=recovered,BookClocks=207,CompleteConditionalBookClocks=complete,
            RemainingUnknownBookClocks=207-complete,MinimumRecoveredEquity=values.Count>0?(decimal?)values.Min():null,
            MaximumRecoveredEquity=values.Count>0?(decimal?)values.Max():null,SourceTicksScanned=scanned,
            OriginalStrategyReplays=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,RealCredentialsUsed=false,
            HistoricalContractCertified=false,ContinuousDrawdownCertified=false,HistoricalPeakRestored=false,FreeMarginCertified=false,
            PriorRawFactsUnchanged=true,OppositeSideManufactured=false,SourcePriceAndRateValuesPublished=false});
        Console.WriteLine("PRIORITY_MONETARY_RESTATEMENT "+recovered+" positions; "+complete+" complete conditional book clocks");
        return 0;
    }
    static void CheckPrioritySingleSide()
    {
        foreach(int type in new[]{1,2,3,4})
        foreach(int side in new[]{1,-1})
        foreach(decimal entry in new[]{90m,110m})
        {
            var c=new NativeObservedContractTerms("X","USD",1000,1m,1m,100m,10m,type,100000000,1,100000000,"USD",20,
                null,null,null,null,null,null,null,null,null);
            var scenario=new NativeResearchMonetaryScenario(new string('a',64),new string('b',64),1000,2000,100000,c);
            var fx=new NativeOriginalFxRate(.9m,.91m,new[]{"EURUSD"});
            var q=NativeBrokerContractCosts.DeclaredResearchQuote(scenario,new(3000,99m,101m,.9m,.91m,.91m,.91m,1m,1m,0m)).Quote;
            var expected=NativeExecutableEconomics.LiquidationIncremental(q,side,2m,entry,.1m);
            var actual=NativeBrokerContractCosts.DeclaredResearchSingleSideLiquidation(scenario,3000,2999,side,2m,entry,
                side==1?99m:101m,.1m,fx,.91m,.91m);
            Check(actual.FloatingAfterExitCostsEur==expected&&!actual.HistoricalExecutionCertified,"SINGLE_SIDE_FULL_QUOTE_MONETARY_PARITY");
        }
    }
}
