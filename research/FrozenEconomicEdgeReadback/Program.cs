using System.Text.Json;
using Mxm.Core;

// Read-only original ledger/receipt observer. No Advance, alternative orders,
// broker access, refit, or policy replay. All sums use System.Decimal.
static void Need(bool b,string code){if(!b)throw new InvalidDataException(code);}
static void Count(Dictionary<string,long> d,string key)=>d[key]=d.GetValueOrDefault(key)+1;
static object Distribution(IEnumerable<decimal> values)
{
    var a=values.OrderBy(x=>x).ToArray();int n=a.Length;
    var wins=a.Where(x=>x>0m).ToArray();var losses=a.Where(x=>x<0m).ToArray();
    decimal gain=wins.Sum(),loss=-losses.Sum();
    return new{N=n,Sum=a.Sum(),Mean=n==0?(decimal?)null:a.Average(),Wins=wins.Length,Losses=losses.Length,Zero=n-wins.Length-losses.Length,
        WinRate=n==0?(decimal?)null:(decimal)wins.Length/n,MeanWin=wins.Length==0?(decimal?)null:wins.Average(),
        MeanLoss=losses.Length==0?(decimal?)null:losses.Average(),ProfitFactor=loss>0m?gain/loss:(decimal?)null,
        RealizedWinLossRatio=wins.Length>0&&losses.Length>0?wins.Average()/-losses.Average():(decimal?)null,
        Median=n==0?(decimal?)null:(a[(n-1)/2]+a[n/2])/2m,P10=n==0?(decimal?)null:a[(n-1)/10],P90=n==0?(decimal?)null:a[(n-1)*9/10],
        Minimum=n==0?(decimal?)null:a[0],Maximum=n==0?(decimal?)null:a[^1]};
}
static decimal Mid(LedgerQuote q)=>(q.Ask+q.Bid)/2m;
static decimal SignedBps(LedgerQuote a,LedgerQuote b,int side)=>side*(Mid(b)-Mid(a))/Mid(a)*10000m;
if(args is ["--check"])
{
    var q=new LedgerQuote("X",100,99m,101m,1m,1m,.25m,1m,1m);
    var exit=q with{At=200,Bid=109m,Ask=111m};
    var p=NativeExecutableEconomics.ClosedPriceMoney(q,exit,1,2m,102m,108m,1m,1m);
    Need(p.Gross==20m&&p.Spread==4m&&p.Slippage==4m&&p.Converted==12m&&p.Conversion==0m,"EDGE_LITERAL_PRICE_COST");
    Need(NativeFundedLedger.Fee(q,2m,1)==1m&&NativeFundedLedger.Fee(exit,1m,-1)==1m,"EDGE_LITERAL_FEE_FLOOR");
    Need(SignedBps(q,exit,1)==1000m,"EDGE_LITERAL_SIGNED_BPS");
    Console.WriteLine("FROZEN_EDGE_LITERAL_OK");return;
}
if(args.Length!=4)throw new ArgumentException("FROZEN_EDGE_ARGS");
try
{
    var id=args[1];var cost=int.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture);
    using var file=File.OpenRead(args[0]);
    var book=NativeUnifiedPortfolioEngine.RestoreHistoricalEurCheckpoint(file);
    var core=book.CaptureCoreState(includeTrace:false,includeOriginalArchive:false);
    var ledger=NativeFundedSession.Restore(core.Session,"UCP1_MODEL_EUR300_"+core.Policy).Ledger;
    Need(ledger.Summary().EventChainHash==book.ModelSummary.EventChainHash,"EDGE_ORIGINAL_LEDGER_BINDING");
    var facts=book.OriginalModelEvents;
    var trips=book.CompleteModelTrips;
    var settled=book.ReconciledModelEpisodes.ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
    var fragments=ledger.ClosedFragments();
    var fragmentMap=fragments.ToDictionary(f=>(f.PositionId,f.ClosedAt));
    var quotes=new Dictionary<string,LedgerQuote>(StringComparer.Ordinal);
    var requests=new Dictionary<string,(LedgerEvent Fact,LedgerQuote? Quote)>(StringComparer.Ordinal);
    var fills=new Dictionary<string,(LedgerEvent Fact,LedgerQuote Quote)>(StringComparer.Ordinal);
    var positions=new Dictionary<string,LedgerPosition>(StringComparer.Ordinal);
    var counts=new Dictionary<string,long>();
    var residuals=new List<object>();var closeWitnesses=new List<object>();
    var seen=new HashSet<string>(StringComparer.Ordinal);long previous=-1;
    decimal reconstructedCash=300m;
    LedgerQuote? Quote(LedgerEvent f)=>quotes.TryGetValue(f.Symbol,out var q)&&q.At<=f.At&&f.At-q.At<=1000L?q:null;
    void Equal(string field,decimal actual,decimal expected,LedgerEvent f)
    {
        Count(counts,field+"/CHECKED");
        if(actual==expected){Count(counts,field+"/EXACT");return;}
        Count(counts,field+"/MISMATCH");
        residuals.Add(new{Field=field,f.EventId,f.PositionId,f.At,Actual=actual,Expected=expected,Delta=actual-expected});
    }
    foreach(var f in facts)
    {
        Need(f.At>=previous&&seen.Add(f.EventId),"EDGE_ORIGINAL_EVENT_ORDER");previous=f.At;
        Count(counts,"EVENT/"+f.Kind);
        foreach(var q in f.Quotes)
        {
            Need(q.At<=f.At&&q.Bid>0m&&q.Ask>=q.Bid&&q.EurCredit>0m&&q.EurDebit>=q.EurCredit&&
                q.ExitFeePerUnit>=0m&&q.ExitFeeFloor>=0m&&q.SellFeePerUnit is not <0m,"EDGE_QUOTE_DOMAIN");
            if(quotes.TryGetValue(q.Symbol,out var prior))Need(q.At>prior.At||q==prior,"EDGE_PREFIX_CONFLICT");
            quotes[q.Symbol]=q;
        }
        var mark=Quote(f);
        if(f.Kind=="REQUEST_OPEN"){requests.Add(f.PositionId,(f,mark));continue;}
        if(f.Kind=="OPEN_FILL")
        {
            Need(mark is not null&&requests.ContainsKey(f.PositionId),"EDGE_ENTRY_PREFIX");
            var q=mark!;
            Equal("ENTRY_PRICE",f.ExecutionPrice,NativeExecutableEconomics.EntryPrice(q,f.Side,f.SlippagePerSide),f);
            Equal("ENTRY_FEE",f.FeeEur,NativeFundedLedger.Fee(q,f.Units,f.Side),f);
            Count(counts,q.At==f.At?"ENTRY_EXACT_CLOCK":"ENTRY_NATIVE_FRESH_CLOCK");
            Count(counts,f.Quotes.Any(x=>x.Symbol==f.Symbol)?"ENTRY_ATTACHED":"ENTRY_PREFIX_ONLY");
            if(f.Units!=requests[f.PositionId].Fact.Units)Count(counts,"ENTRY_RESIZED");
            fills.Add(f.PositionId,(f,q));
            positions.Add(f.PositionId,new(f.PositionId,f.Symbol,f.Side,f.Units,f.ExecutionPrice,f.At,f.FeeEur,f.MarginPerUnit,f.SlippagePerSide,q,0m));
            reconstructedCash-=f.FeeEur;continue;
        }
        if(f.Kind=="FINANCING")
        {
            var p=positions[f.PositionId];positions[f.PositionId]=p with{FinancingRemaining=p.FinancingRemaining+f.SignedFinancingEur};
            reconstructedCash+=f.SignedFinancingEur;continue;
        }
        if(f.Kind=="CLOSED_FUNDING_SETTLEMENT"){reconstructedCash+=f.SignedFinancingEur;continue;}
        if(f.Kind!="CLOSE_FILL")continue;
        Need(mark is not null&&positions.ContainsKey(f.PositionId)&&fragmentMap.ContainsKey((f.PositionId,f.At)),"EDGE_EXIT_PREFIX");
        var old=positions[f.PositionId];var qx=mark!;var orig=fragmentMap[(f.PositionId,f.At)];
        Need(old.Side==f.Side&&old.Symbol==f.Symbol&&f.Units>0m&&f.Units<=old.Units&&orig.Units==f.Units,"EDGE_EXIT_IDENTITY");
        decimal slip=f.ObservedExitSlippagePerSide??old.SlippagePerSide;
        decimal execution=NativeExecutableEconomics.ExitPrice(f.Side>0?qx.Bid:qx.Ask,f.Side,slip);
        decimal fee=NativeFundedLedger.Fee(qx,f.Units,-f.Side);
        Equal("EXIT_PRICE",f.ExecutionPrice,execution,f);Equal("EXIT_FEE",f.FeeEur,fee,f);
        decimal frac=f.Units/old.Units,entryFee=old.EntryFeeRemaining*frac,fin=old.FinancingRemaining*frac;
        var parts=NativeExecutableEconomics.ClosedPriceMoney(old.EntryQuote!,qx,old.Side,f.Units,old.EntryPrice!.Value,execution,old.SlippagePerSide,slip);
        Equal("FRAGMENT_GROSS",orig.GrossEur,parts.Gross,f);
        Equal("FRAGMENT_SPREAD",orig.SpreadEur!.Value,parts.Spread,f);
        Equal("FRAGMENT_SLIPPAGE",orig.SlippageEur!.Value,parts.Slippage,f);
        Equal("FRAGMENT_CONVERSION",orig.ConversionEur!.Value,parts.Conversion,f);
        Equal("FRAGMENT_COMMISSION",orig.CommissionsEur,entryFee+f.FeeEur,f);
        Equal("FRAGMENT_FINANCING",orig.FinancingEur,-fin,f);
        Equal("FRAGMENT_NET",orig.NetEur,parts.Converted-entryFee-f.FeeEur+fin,f);
        // Distinct exact operation order: the decomposition may have a
        // System.Decimal rounding/clamp residual, never a second cash charge.
        decimal arithmetic=parts.Gross-parts.Spread-parts.Slippage-parts.Conversion;
        Equal("CONVERTED_VS_COMPONENT_BRIDGE",parts.Converted,arithmetic,f);
        Count(counts,qx.At==f.At?"EXIT_EXACT_CLOCK":"EXIT_NATIVE_FRESH_CLOCK");
        Count(counts,f.Quotes.Any(x=>x.Symbol==f.Symbol)?"EXIT_ATTACHED":"EXIT_PREFIX_ONLY");
        Count(counts,f.Units==old.Units?"FINAL_CLOSE":"PARTIAL_CLOSE");
        reconstructedCash+=parts.Converted-f.FeeEur;
        closeWitnesses.Add(new{f.PositionId,f.EventId,f.At,Original=orig,EntryQuote=old.EntryQuote,ExitQuote=qx,ExitFill=f,
            ExpectedFee=fee,EntryFeeAllocated=entryFee,FinancingAllocated=fin,Converted=parts.Converted,ComponentResidual=parts.Converted-arithmetic});
        if(f.Units==old.Units)positions.Remove(f.PositionId);
        else positions[f.PositionId]=old with{Units=old.Units-f.Units,EntryFeeRemaining=old.EntryFeeRemaining-entryFee,FinancingRemaining=old.FinancingRemaining-fin};
    }
    Need(counts.GetValueOrDefault("EVENT/CLOSE_FILL")==fragments.Length,"EDGE_FRAGMENT_ROSTER");
    var rows=new List<EdgeRow>();
    foreach(var t in trips)
    {
        var e=t.EconomicEntry;var outcome=settled.GetValueOrDefault(t.PositionId)?.Evidence;
        var fi=fills[t.PositionId];var ad=requests[t.PositionId];
        var net=outcome?.ClosedNetEur;var integ=t.Integrated;
        decimal? explicitCost=integ is null?null:integ.SpreadEur+integ.SlippageEur+integ.ConversionEur+integ.CommissionsEur;
        decimal? finance=net.HasValue&&explicitCost.HasValue?net.Value-t.GrossEur+explicitCost.Value:null;
        var original=ledger.ReconciledFragments(t.PositionId,core.LastAt);
        decimal ledgerNet=original.Sum(x=>x.NetEur);
        decimal? rr=e is {ReservedRiskEur:>0m}?e.ProjectedRewardEur/e.ReservedRiskEur:null;
        decimal? adrr=e?.AdmissionReservedRiskEur is >0m&&e.AdmissionProjectedRewardEur.HasValue?e.AdmissionProjectedRewardEur.Value/e.AdmissionReservedRiskEur.Value:null;
        var p=e?.FundedFillForecast?.Payoff;
        if(p is not null&&NativeOriginalPrediction.TargetOf(p,requireExplicitTarget:true)!="WHOLE_EPISODE")p=null;
        rows.Add(new(t.PositionId,t.Symbol,t.Family,t.Side,t.OpenAt,t.CloseAt,t.Units,ad.Fact.Units,t.GrossEur,net,
            explicitCost,finance,e?.ReservedRiskEur,rr,adrr,t.SampledMfeEur,t.SampledMaeEur,t.CrossedUnknownHistory,
            integ?.PartialReduction??false,t.ExitReason,ad.Quote is { } aq&&aq.At==ad.Fact.At&&fi.Quote.At==fi.Fact.At?SignedBps(aq,fi.Quote,t.Side):null,
            fi.Fact.At-ad.Fact.At,p?.GrossMeanEur,p?.NetMeanEur,p?.ObservedPositiveNetFraction,net-ledgerNet,
            outcome?.MarkCoverageComplete==true,outcome?.SampledMfeEur,outcome?.SampledMaeEur));
    }
    object Summarize(EdgeRow[] rs)
    {
        var known=rs.Where(x=>x.Net.HasValue).ToArray();var comparable=known.Where(x=>x.Risk is >0m).ToArray();
        // Preserve separate domains: sampled engine MFE is not automatically
        // whole-episode gross or achievable cash after partial reductions.
        var path=known.Where(x=>x.JointMarkComplete&&!x.UnknownPath&&!x.Partial&&x.JointMfe is >0m).ToArray();
        var positive=known.Where(x=>x.Mfe>0m).ToArray();
        decimal gross=known.Sum(x=>x.Gross),net=known.Sum(x=>x.Net!.Value);
        return new{Closed=rs.Length,KnownNet=known.Length,UnknownNet=rs.Length-known.Length,
            GrossAll=Distribution(rs.Select(x=>x.Gross)),GrossCommon=Distribution(known.Select(x=>x.Gross)),NetCommon=Distribution(known.Select(x=>x.Net!.Value)),
            GrossNetQuadrants=new{GrossPositiveNetPositive=known.Count(x=>x.Gross>0m&&x.Net>0m),GrossPositiveNetNonpositive=known.Count(x=>x.Gross>0m&&x.Net<=0m),
                GrossNonpositiveNetPositive=known.Count(x=>x.Gross<=0m&&x.Net>0m),GrossNonpositiveNetNonpositive=known.Count(x=>x.Gross<=0m&&x.Net<=0m)},
            GrossMinusNetEur=gross-net,BreakEvenGrossMultipleAtFrozenFriction=gross>0m?(gross-net)/gross:(decimal?)null,
            ExplicitCost=Distribution(known.Where(x=>x.Cost.HasValue).Select(x=>x.Cost!.Value)),
            FundingSignedResidual=Distribution(known.Where(x=>x.Funding.HasValue).Select(x=>x.Funding!.Value)),
            AdmissionRR=Distribution(rs.Where(x=>x.AdmissionRR.HasValue).Select(x=>x.AdmissionRR!.Value)),
            FillRR=Distribution(rs.Where(x=>x.FillRR.HasValue).Select(x=>x.FillRR!.Value)),
            GrossR=Distribution(comparable.Select(x=>x.Gross/x.Risk!.Value)),NetR=Distribution(comparable.Select(x=>x.Net!.Value/x.Risk!.Value)),
            ExplicitCostR=Distribution(comparable.Where(x=>x.Cost.HasValue).Select(x=>x.Cost!.Value/x.Risk!.Value)),
            PrefillBps=Distribution(rs.Where(x=>x.PrefillBps.HasValue).Select(x=>x.PrefillBps!.Value)),FillDelayMs=Distribution(rs.Select(x=>(decimal)x.FillDelay)),
            SampledEngineMfe=Distribution(rs.Select(x=>x.Mfe)),SampledEngineMae=Distribution(rs.Select(x=>x.Mae)),
            PositiveSampledMfe=positive.Length,NegativeNetAfterPositiveSampledMfe=positive.Count(x=>x.Net<0m),
            CompleteNonpartialPositiveJointMfe=path.Length,JointGrossCapture=Distribution(path.Select(x=>x.Gross/x.JointMfe!.Value)),
            JointGrossGiveback=Distribution(path.Select(x=>x.JointMfe!.Value-x.Gross)),
            CostToJointMfe=Distribution(path.Where(x=>x.Cost.HasValue).Select(x=>x.Cost!.Value/x.JointMfe!.Value)),
            UnknownPath=rs.Count(x=>x.UnknownPath),PartialReduction=rs.Count(x=>x.Partial),
            ForecastGrossError=Distribution(known.Where(x=>x.ForecastGross.HasValue).Select(x=>x.Gross-x.ForecastGross!.Value)),
            ForecastNetError=Distribution(known.Where(x=>x.ForecastNet.HasValue).Select(x=>x.Net!.Value-x.ForecastNet!.Value)),
            // Explicit whole-episode target only. Label compatibility and maturity
            // are separately scored by OriginalForecastErrors, not inferred here.
            ForecastTargetParityCertified=false,LedgerNetResiduals=Distribution(known.Select(x=>x.LedgerNetResidual!.Value))};
    }
    var management=book.OriginalManagementLabels();
    var actions=new Dictionary<long,string>();
    foreach(var receipt in book.ReadOriginalDecisions())
    {
        var d=NativeOriginalDecisionMemory.Read(receipt);
        if(d.Stage=="MANAGEMENT")actions.Add(receipt.Sequence,d.Decision.Split('/')[0]);
    }
    var managementGroups=management.GroupBy(x=>(Action:actions.GetValueOrDefault(x.DecisionSequence,"UNKNOWN"),x.Status,x.Target))
        .Select(g=>new{g.Key.Action,g.Key.Status,g.Key.Target,Rows=g.Count(),KnownRemaining=g.Count(x=>x.RemainingNetVsLiquidateEur.HasValue),
            TargetMatched=g.Count(x=>x.PredictionTargetMatched),PredictionErrorKnown=g.Count(x=>x.PredictionErrorEur.HasValue),
            Remaining=Distribution(g.Where(x=>x.RemainingNetVsLiquidateEur.HasValue).Select(x=>x.RemainingNetVsLiquidateEur!.Value))}).ToArray();
    var report=new{Id=id,Cost=cost,TerminalLedgerEventHash=book.ModelSummary.EventChainHash,
        Accounting=new{Counters=counts,OriginalFragments=fragments.Length,OriginalEvents=facts.Length,OriginalCash=book.ModelSummary.CashEur,ReconstructedCash=reconstructedCash,
            CashResidual=book.ModelSummary.CashEur-reconstructedCash,OriginalHeld=book.ModelSummary.OpenPositions,ReconstructedHeld=positions.Count,
            ExactMismatchRows=residuals.Count,HistoricalTariffCertified=false,TaxCoverageCertified=false,NativeMonetaryFormulaOnly=true},
        Economics=Summarize(rows.ToArray()),
        Groups=rows.GroupBy(x=>x.ExitReason).Select(g=>new{ExitReason=g.Key,Metrics=Summarize(g.ToArray())}).ToArray(),
        CloseClockPhases=rows.GroupBy(x=>x.CloseAt>=1789344000000L?"LATER_EXPOSED":"EARLIER_EXPOSED").Select(g=>new{Phase=g.Key,Metrics=Summarize(g.ToArray())}).ToArray(),
        Management=new{Rows=management.Length,KnownRemaining=management.Count(x=>x.RemainingNetVsLiquidateEur.HasValue),TargetMatched=management.Count(x=>x.PredictionTargetMatched),
            PredictionErrorKnown=management.Count(x=>x.PredictionErrorEur.HasValue),Groups=managementGroups,CounterfactualCertified=false},
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,IndependentConfirmation=false,GlobalDrawdownCertified=false};
    File.WriteAllBytes(args[3],JsonSerializer.SerializeToUtf8Bytes(report));
    File.WriteAllBytes(args[3]+".private",JsonSerializer.SerializeToUtf8Bytes(new{Episodes=rows,FragmentWitnesses=closeWitnesses,Residuals=residuals,
        ManagementRecovered=management.Where(x=>x.RemainingNetVsLiquidateEur.HasValue).ToArray(),
        RiskTrips=trips.Where(t=>t.EconomicEntry is not null&&settled.GetValueOrDefault(t.PositionId)?.Evidence.ClosedNetEur is decimal n&&-n>t.EconomicEntry.ReservedRiskEur).ToArray()}));
}
catch(Exception e){Console.Error.WriteLine("FROZEN_EDGE_FAILED "+e.GetType().Name);Environment.ExitCode=1;}
record EdgeRow(string PositionId,string Symbol,string Family,int Side,long OpenAt,long CloseAt,decimal Units,decimal RequestedUnits,
    decimal Gross,decimal? Net,decimal? Cost,decimal? Funding,decimal? Risk,decimal? FillRR,decimal? AdmissionRR,decimal Mfe,decimal Mae,
    bool UnknownPath,bool Partial,string ExitReason,decimal? PrefillBps,long FillDelay,decimal? ForecastGross,decimal? ForecastNet,
    decimal? ForecastPositiveNetProbability,decimal? LedgerNetResidual,bool JointMarkComplete,decimal? JointMfe,decimal? JointMae);
