using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string RecoveredManagementStudy="OWNER_RECOVERED_HELD_ACTION_LABELS_1";
    sealed record RecoveredManagementManifest(string Study,SSource[] Sources,string BookDirectory,
        Dictionary<string,string> BookHashes,string RecoveredFxWitness,string RecoveredFxSha256);
    public static int RunRecoveredManagementLabels(string manifestPath,string output)
    {
        var m=JsonSerializer.Deserialize<RecoveredManagementManifest>(File.ReadAllBytes(manifestPath),Json)!;
        if(m.Study!=RecoveredManagementStudy||m.Sources.Length!=1||m.Sources[0].Label!="CURRENT_EXPOSED"||m.BookHashes.Count!=4)
            throw new InvalidDataException("RECOVERED_MANAGEMENT_SCOPE");
        var spec=m.Sources[0];
        if(FactorialFileSha(spec.Source)!=spec.SourceSha256)throw new InvalidDataException("RECOVERED_MANAGEMENT_SOURCE_HASH");
        var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
        using var tape=new EerProtectionTape(spec.TickDirectory);
        var evidence=new EerEvidence(input);
        evidence.RecoveredFxPoints=PCReadRecoveredFx(m.RecoveredFxWitness,m.RecoveredFxSha256,spec.SourceSha256);
        var funding=new EerEvidence(input){ValuationTape=tape,MarketTimeFx=true,RecoveredFxPoints=evidence.RecoveredFxPoints};
        var panel=new NativePartialPricePanel(input.Markets.Select(x=>
            new NativeSourceSeries(x.Market.Name,x.Market.OfficialAssetClass,x.Market.H1)),NativePriceFeatureAvailability.IndependentV2);
        var markets=input.Markets.ToDictionary(x=>x.Market.Name,StringComparer.Ordinal);
        long[] clocks=input.Tapes.SelectMany(t=>t.Quotes.Select(q=>q.At)).Distinct().OrderBy(x=>x).ToArray();
        Directory.CreateDirectory(output);Directory.CreateDirectory(Path.Combine(output,"raw"));
        var reports=new List<object>();var operands=new List<object>();
        foreach(string policy in new[]{"CONTEXT_EXPANDING_FLAT_UTILITY_RISK","CONTEXT_EXPANDING_REGIME_UTILITY_RISK"})
        foreach(int cost in new[]{0,2})
        {
            string name="book-"+policy+"-S"+cost+".json",path=Path.Combine(m.BookDirectory,name);
            if(!m.BookHashes.TryGetValue(name,out var expected)||FactorialFileSha(path)!=expected)
                throw new InvalidDataException("RECOVERED_MANAGEMENT_BOOK_HASH");
            var book=JsonSerializer.Deserialize<RBook>(File.ReadAllBytes(path),Json)!;
            if(book.Policy!=policy||book.Cost!=cost)throw new InvalidDataException("RECOVERED_MANAGEMENT_BOOK_ID");
            var closed=book.Fills.Where(f=>f.Kind=="CLOSE_FILL").ToDictionary(f=>f.Id,StringComparer.Ordinal);
            var unresolved=book.Unresolved.ToDictionary(f=>f.Id,StringComparer.Ordinal);
            var decisions=new List<RDecision>();int opens=0,reviews=0,pendingReviews=0;
            foreach(var open in book.Fills.Where(f=>f.Kind=="OPEN_FILL"))
            {
                opens++;
                if(!closed.TryGetValue(open.Id,out var prior)&&!unresolved.ContainsKey(open.Id))
                    throw new InvalidDataException("RECOVERED_MANAGEMENT_POSITION_ROSTER");
                var market=markets[open.Quote.Symbol];var contract=market.Market.DatedDevelopment?.Contract;
                long until=prior?.At??input.End;
                long pending=prior?.RequestedAt??unresolved.GetValueOrDefault(open.Id)?.CloseRequestedAt??0;
                foreach(var bar in market.Market.H1.Where(b=>b.CloseAt+EurOffset>open.At&&b.CloseAt+EurOffset<until))
                {
                    long at=bar.CloseAt+EurOffset;reviews++;
                    if(pending>0&&pending<=at){pendingReviews++;continue;}
                    var current=NCurrent(evidence,market,at,cost)??SCurrent(evidence,tape,market,at,cost,0,out _,valuationOnly:true);
                    var info=panel.State(open.Quote.Symbol,bar.CloseAt,at);
                    decimal? side=current is null?null:open.Side>0?current.Bid:current.Ask;
                    string? missing=contract is null?"CONTRACT_UNKNOWN":current is null?"CURRENT_MONEY_UNKNOWN":
                        info is null?"CLOSED_BAR_INFORMATION_UNKNOWN":
                        open.Side*(side!.Value-open.Stop)<=0m||open.Side*(open.Target-side.Value)<=0m?"PROTECTION_ALREADY_CROSSED":
                        contract.MinimumUnits<=0m||contract.VolumeStepUnits<=0m||open.Units<contract.MinimumUnits||
                        open.Units/contract.VolumeStepUnits!=decimal.Truncate(open.Units/contract.VolumeStepUnits)?"CONTRACT_VOLUME_UNKNOWN":null;
                    foreach(int h in new[]{1,2})
                    {
                        var actions=new List<RAction>();
                        if(missing is null)
                        {
                            var state=new NativeObservedHeldState(open.Id,open.Quote.Symbol,open.Side,open.Units,open.Price,
                                open.At,bar.CloseAt,at,current!,contract!.MinimumUnits,contract.VolumeStepUnits,spec.SourceSha256);
                            var first=RResolve(input,market,evidence,tape,clocks,open,at,at+h*InfoHour,cost,true);
                            var rest=RResolve(input,market,evidence,tape,clocks,open,at,at+h*InfoHour,cost,false);
                            string key=NativeActionTargets.Hash(new {Recipe=RemainingLabelStudy,state.Symbol,state.Side,state.Units,
                                Minimum=state.MinimumUnits,Step=state.UnitStep,HorizonHours=h,Cost=cost});
                            void Label(decimal close,decimal residual)
                            {
                                string identity=NativeActionTargets.Hash(new {Study=RecoveredManagementStudy,spec.SourceSha256,policy,cost,
                                    open.Id,At=at,HorizonHours=h,Close=close,Residual=residual});
                                var a=RLabel(state,open,market,funding,cost,h,close,residual,first,rest,key,identity);
                                actions.Add(a);
                                if(a.Label is not { } l)return;
                                (decimal Move,decimal Fee) Money(LedgerQuote? q,decimal units)
                                {
                                    if(units==0m)return(0m,0m);
                                    decimal exit=NativeExecutableEconomics.ExitPrice(open.Side>0?q!.Bid:q!.Ask,open.Side,q!.LiquidationSlippagePerSide!.Value);
                                    return(NativeFundedLedger.ConvertQuote(q,open.Side*units*(exit-open.Price)),NativeFundedLedger.Fee(q,units,-open.Side));
                                }
                                var now=Money(current,open.Units);var one=Money(first.Quote,close);var two=Money(rest.Quote,residual);
                                decimal incremental=one.Move-one.Fee+two.Move-two.Fee-now.Move+now.Fee;
                                if(Math.Abs(incremental-l.IncrementalPriceAndExitCosts)>1e-12m)
                                    throw new InvalidDataException("RECOVERED_MANAGEMENT_OPERAND_RECONCILIATION");
                                operands.Add(new {policy,Cost=cost,Symbol=state.Symbol,state.Side,HorizonHours=h,l.Identity,l.ComparisonKey,
                                    Position=NativeActionTargets.Hash(open.Id),l.Origin,l.DecisionAt,l.AvailableAt,l.Action,l.ClosedUnits,l.ResidualUnits,
                                    OriginalUnits=open.Units,l.FirstExitAt,l.ResidualExitAt,
                                    CurrentMovementEur=now.Move,CurrentExitFeeEur=now.Fee,
                                    FirstMovementEur=one.Move,FirstExitFeeEur=one.Fee,ResidualMovementEur=two.Move,ResidualExitFeeEur=two.Fee,
                                    l.CurrentLiquidationIncrement,l.IncrementalPriceAndExitCosts,l.FutureSignedFunding,l.IncrementalNet,
                                    l.FirstExitReason,l.ResidualExitReason,BookedEntryCostsRecharged=false,
                                    ConditionalModelLabel=true,CommonCompetingCapitalKnown=false,HistoricalBrokerMoneyCertified=false});
                            }
                            Label(open.Units,0m);Label(0m,open.Units);
                            decimal min=decimal.Ceiling(contract.MinimumUnits/contract.VolumeStepUnits)*contract.VolumeStepUnits;
                            for(decimal close=min;open.Units-close>=contract.MinimumUnits;close+=contract.VolumeStepUnits)
                                Label(close,open.Units-close);
                        }
                        decisions.Add(new(spec.Label,policy,cost,open.Id,open.Quote.Symbol,open.Side,open.At,bar.CloseAt,at,h,open.Units,
                            contract?.MinimumUnits,contract?.VolumeStepUnits,open.Price,open.Stop,open.Target,side,info?.Features,
                            missing??"ACTION_DOMAIN_EVALUATED",actions.ToArray()));
                    }
                }
            }
            var all=decisions.SelectMany(d=>d.Actions).ToArray();var learning=RLearn(decisions.ToArray());
            File.WriteAllBytes(Path.Combine(output,"raw",policy+"-S"+cost+".json"),JsonSerializer.SerializeToUtf8Bytes(decisions,Json));
            File.WriteAllBytes(Path.Combine(output,"raw",policy+"-S"+cost+"-prequential.json"),JsonSerializer.SerializeToUtf8Bytes(learning.Scores,Json));
            reports.Add(new{Policy=policy,Cost=cost,OpenedPositions=opens,HeldHourReviewStates=reviews,PendingReviewsExcluded=pendingReviews,
                DistinctPositionDecisionClocks=decisions.Select(d=>(d.PositionIdentity,d.At)).Distinct().Count(),
                DiagnosticHorizonRows=decisions.Count,ConditionalActions=all.Length,
                FundedLabels=all.Count(a=>a.Label?.IncrementalNet is not null),
                FundedReduceLabels=all.Count(a=>a.Label?.IncrementalNet is not null&&a.ClosedUnits>0m&&a.ResidualUnits>0m),
                PriceOnlyLabels=all.Count(a=>a.Label is not null&&a.Label.IncrementalNet is null),
                UnsupportedActions=all.Count(a=>a.Label is null),ByStatus=all.GroupBy(a=>a.Status).ToDictionary(g=>g.Key,g=>g.Count()),
                StateStatus=decisions.GroupBy(d=>d.Status).ToDictionary(g=>g.Key,g=>g.Count()),
                Prequential=learning.Metrics,OriginalAcceptedBookReplayed=false});
            File.WriteAllBytes(Path.Combine(output,"partial-books.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study=RecoveredManagementStudy,Books=reports,CompleteStudy=false},Json));
        }
        XWriteShards(output,"realized-operands",operands);
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{
            Study=RecoveredManagementStudy,SourceSha256=spec.SourceSha256,ManifestSha256=FactorialFileSha(manifestPath),Books=reports,
            CompleteStudy=true,ProjectionVersion="MXM_REALIZED_REMAINING_OPERANDS_V1",FeatureAvailability="INDEPENDENT_V2",
            LabelsAreConditionalNotForecasts=true,OriginalDecisionBooksReplayed=false,
            CapitalOpportunityPriceKnown=false,FullEconomicManagementEffectCertified=false,LegacyTwelveDomainsClosed=false,
            ContinuousDrawdownCertified=false,HistoricalBrokerConversionCertified=false,Orders=0,SourceBrokerRequests=0,
            CloudActivated=false,IndependentConfirmation=false},Json));
        return 0;
    }
}
