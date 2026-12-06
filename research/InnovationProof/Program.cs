using System.Text.Json;
using Mxm.Core;
static void Need(bool b,string code){if(!b)throw new Exception(code);}
long start=1_780_000_000_000L;
NativeClosedMarketBar[] Bars(int k)=>Enumerable.Range(0,100).Select(i=>{
    decimal a=100m+k+i*.01m+(decimal)Math.Sin(i*.5+k)*.15m;
    decimal z=a+(decimal)Math.Sin(i*.7+k)*.1m;
    return new NativeClosedMarketBar(start+i*3_600_000L,start+(i+1)*3_600_000L,a,Math.Max(a,z)+.1m,Math.Min(a,z)-.1m,z,100+i);
}).ToArray();
var surfaceBars=Bars(0);
long surfaceAt=surfaceBars[^1].CloseAt+1;
decimal surfaceNow=surfaceBars[^1].Close;
var unconditionalSurface=NativeRealizableOpportunitySurface.FromBars(surfaceBars,surfaceAt,3600000,1,surfaceNow,1,1m,surfaceNow-.2m,surfaceNow+.3m,1m,1m,.02m,.01m,"UNCONDITIONAL",1m);
var contextualSurface=NativeRealizableOpportunitySurface.FromBars(surfaceBars,surfaceAt,3600000,1,surfaceNow,1,1m,surfaceNow-.2m,surfaceNow+.3m,1m,1m,.02m,.01m,"CONTEXT",1m);
Need(unconditionalSurface is not null&&contextualSurface is not null&&unconditionalSurface.ReconciledEpisodes==contextualSurface.ReconciledEpisodes&&unconditionalSurface.GrossMeanEur==contextualSurface.OpportunitySurface!.UnconditionalGrossMeanEur,"SURFACE_PAIRED_SUPPORT");
Need(Math.Abs(contextualSurface!.GrossMeanEur-contextualSurface.NetMeanEur-.03m)<.00000001m&&contextualSurface.OpportunitySurface!.OptimisticGrossMeanEur>=contextualSurface.GrossMeanEur,"SURFACE_COST_AND_ORDER");
Need(NativeRealizableOpportunitySurface.FromBars(surfaceBars,surfaceBars[^1].CloseAt,3600000,1,surfaceNow,1,1m,surfaceNow-.2m,surfaceNow+.3m,1m,1m,.02m,.01m,"CONTEXT",1m) is null,"SURFACE_CLOSED_BAR_CAUSAL");
Need(NativeOfficialAssetClasses.Captured.Count==61&&NativeOfficialAssetClasses.Captured.Values.Distinct().Count()==16,"OFFICIAL_CAPTURED_CLASS_COUNT");
Need(NativeOfficialAssetClasses.ResolveCaptured("XAUUSD")=="Metals (Spot)"&&NativeOfficialAssetClasses.ResolveCaptured("XAUUSD-F")=="Forwards - Commodities"&&NativeOfficialAssetClasses.ResolveCaptured("xauusd") is null,"OFFICIAL_EXACT_SYMBOL_NOT_INFERENCE");
Need(NativeOfficialAssetClasses.ResolveLiveDiagnostic("EURUSD","Pepperstone",true,"EUR",NativeOfficialAssetClasses.SourceAcquiredAt)=="Forex (Spot)"&&NativeOfficialAssetClasses.ResolveLiveDiagnostic("EURUSD","Other",true,"EUR",NativeOfficialAssetClasses.SourceAcquiredAt) is null&&NativeOfficialAssetClasses.ResolveLiveDiagnostic("EURUSD","Pepperstone",true,"EUR",NativeOfficialAssetClasses.SourceAcquiredAt-1) is null,"OFFICIAL_LIVE_SCOPE_AND_TIME");
var fourHour=NativeRealizableOpportunitySurface.FromBars(surfaceBars,surfaceAt,3600000,4,surfaceNow,1,1m,surfaceNow-.2m,surfaceNow+.3m,1m,1m,.02m,.01m,"CONTEXT",1m,true);
Need(fourHour?.OpportunitySurface?.Resolution=="H1x4"&&fourHour.LatestEligibleObservationAt<surfaceAt,"RELATIVE_FOUR_HOUR_MATURED");
// Synthetic independent selection witnesses, not economic results.
var nearNegative=contextualSurface! with {GrossLowerEur=.2m,NetLowerEur=-.1m};
var farPositive=fourHour! with {GrossLowerEur=.5m,NetLowerEur=.3m};
Need(NativeRealizableOpportunitySurface.SelectMatchedHorizon(nearNegative,farPositive,surfaceAt)?.NetLowerEur==.3m,
    "MATCHED_HORIZON_FAR_WITHOUT_NEAR_POSITIVITY");
Need(NativeRealizableOpportunitySurface.SelectMatchedHorizon(nearNegative,null,surfaceAt)?.NetLowerEur==-.1m,
    "MATCHED_HORIZON_MISSING_FAR_NOT_FREE_FUNDING");
Need(NativeRealizableOpportunitySurface.SelectMatchedHorizon(null,farPositive,surfaceAt)?.NetLowerEur==.3m,
    "MATCHED_HORIZON_INDEPENDENT_SUPPORT");
Need(NativeRealizableOpportunitySurface.SelectMatchedHorizon(null,farPositive with {LatestEligibleObservationAt=surfaceAt},surfaceAt) is null,
    "MATCHED_HORIZON_NO_UNMATURED_PAYOFF");
var nearPositive=nearNegative with {NetLowerEur=.3m};
Need(NativeRealizableOpportunitySurface.SelectMatchedHorizon(nearPositive,farPositive,surfaceAt)?.Cohort?.EndsWith("/MATCHED_H1")==true,
    "MATCHED_HORIZON_FIXED_TIE_RULE");
Need(NativeHeldIncrementalValue.IncrementalConverted(-2m,3m,.8m,.9m)==2.6m&&
    NativeHeldIncrementalValue.IncrementalConverted(2m,-3m,.8m,.9m)==-2.5m,
    "HELD_INCREMENTAL_SIGN_CROSSING");
Need(NativeHeldIncrementalValue.IncrementalConverted(2m,0m,.8m,.9m)==0m,"HELD_NO_DOUBLE_COST");
var heldSurface=NativeRealizableOpportunitySurface.FromBars(surfaceBars,surfaceAt,3600000,1,surfaceNow,1,1m,surfaceNow-.2m,
    surfaceNow+.3m,1m,1m,0m,0m,"CONTEXT",1m,true,heldLiquidationQuotePnl:-.1m);
var plainSurface=NativeRealizableOpportunitySurface.FromBars(surfaceBars,surfaceAt,3600000,1,surfaceNow,1,1m,surfaceNow-.2m,
    surfaceNow+.3m,1m,1m,0m,0m,"CONTEXT",1m,true);
Need(heldSurface is not null&&plainSurface is not null&&heldSurface.GrossMeanEur==plainSurface.GrossMeanEur&&
    heldSurface.GrossLowerEur==plainSurface.GrossLowerEur,"HELD_EQUAL_FX_PRICE_PARITY");
var hv=new NativeHeldHorizonValue("M15x4",surfaceAt-1,12,3,-.4m,-.1m,.02m);
Need(NativeHeldIncrementalValue.Decision(new[]{hv},surfaceAt)=="CLOSE_NEGATIVE_OPTIMISTIC_PRICE_UPPER","HELD_SUPPORTED_NEGATIVE");
Need(NativeHeldIncrementalValue.Decision(new[]{hv,hv with {Resolution="M15x16",ConditionalOptimisticPriceUpperEur=.1m,FundingDebitCeilingEur=null}},surfaceAt)
    =="HOLD_NOT_DOMINATED","HELD_UNKNOWN_CARRY_DOES_NOT_HIDE_POSITIVE_PRICE");
Need(NativeHeldIncrementalValue.Decision(new[]{hv with {FundingDebitCeilingEur=null}},surfaceAt)=="NO_FUNDED_SUPPORT","HELD_UNKNOWN_FUNDING");
Need(NativeHeldIncrementalValue.Decision(new[]{hv with {Through=surfaceAt}},surfaceAt)=="NO_PRICE_SUPPORT","HELD_STRICT_CAUSALITY");
Need(NativeHeldIncrementalValue.Decision(new[]{hv with {ConditionalOptimisticPriceUpperEur=.01m,FundingDebitCeilingEur=10m}},surfaceAt)
    =="HOLD_NOT_DOMINATED","HELD_CEILING_NOT_CENTRAL_COST");
long day=86_400_000L;
NativeProductivityEpisode Fixture(string id,string family,long d,decimal net)=>new(id,family,1,d-3600000,d,d+1,net+.1m,net,1m,1m,1m);
var poor=new[]{Fixture("1","F",start,-1m),Fixture("2","G",start,1m)};
var improved=poor.Concat(new[]{Fixture("3","F",start+7*day,2m),Fixture("4","G",start+7*day,-1m)}).ToArray();
var beforeQuality=NativeEconomicProductivityFeedback.Estimate(improved,start+2).Single(x=>x.Family=="F");
var afterQuality=NativeEconomicProductivityFeedback.Estimate(improved,start+7*day+2).Single(x=>x.Family=="F");
Need(beforeQuality.RelativeAllocationFactor<1m&&afterQuality.RelativeAllocationFactor>1m&&beforeQuality.Episodes==1&&afterQuality.Episodes==2,"PRODUCTIVITY_CAUSAL_DEGRADATION_AND_RECOVERY");
var tape=Enumerable.Range(0,7).Select(k=>new NativeSourceSeries("S"+k,null,Bars(k))).ToArray();
long now=start+100*3_600_000L+1000L;
NativeSourceSeries[] Acquire()
{
    // An acquisition boundary, rather than a preassembled event prefix.
    // The local fixture pages model native LoadMoreHistory; Cloud acquisition is a separate adapter.
    var rows=new List<NativeSourceSeries>();
    foreach(var s in tape)
    {
        var pages=new List<NativeClosedMarketBar>();
        for(int end=s.Bars.Length;end>0&&pages.Count<72;end-=12)
            pages.InsertRange(0,s.Bars.Skip(Math.Max(0,end-12)).Take(Math.Min(12,end)));
        rows.Add(s with {Bars=pages.TakeLast(72).ToArray()});
    }
    return rows.ToArray();
}
if(args is ["--snapshot"])
{
    Console.WriteLine(JsonSerializer.Serialize(NativeReconstructibleInnovation.Forecast(Acquire(),"S0",now,NativeReconstructibleInnovation.Peer)));
    return;
}
string FreshProcess()
{
    using var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("dotnet")
    {ArgumentList={typeof(Program).Assembly.Location,"--snapshot"},RedirectStandardOutput=true,UseShellExecute=false})!;
    string result=process.StandardOutput.ReadToEnd();process.WaitForExit();Need(process.ExitCode==0,"FRESH_PROCESS_ACQUISITION");
    return result;
}
Need(FreshProcess()==FreshProcess(),"ISOLATED_PROCESS_MODEL_RECONSTRUCTION");
var first=Acquire();
var forecast=NativeReconstructibleInnovation.Forecast(first,"S0",now,NativeReconstructibleInnovation.Peer);
Need(forecast is {Samples:>=30,ValidationSamples:>=10},"MATURED_ALL_OPPORTUNITY_SUPPORT");
var before=JsonSerializer.Serialize(forecast);
var weak=new WeakReference(first);first=null!;forecast=null;
GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
var rebuilt=NativeReconstructibleInnovation.Forecast(Acquire(),"S0",now,NativeReconstructibleInnovation.Peer);
Need(before==JsonSerializer.Serialize(rebuilt),"REACQUIRED_DETERMINISTIC_MODEL");
bool future=false;try{NativeReconstructibleInnovation.Forecast(tape,"S0",start+90*3_600_000L,NativeReconstructibleInnovation.Peer);}catch(ArgumentException){future=true;}
Need(future,"FUTURE_BAR_REJECTED");
var duplicate=tape.Append(tape[0]).ToArray();bool dup=false;
try{NativeReconstructibleInnovation.Forecast(duplicate,"S0",now,NativeReconstructibleInnovation.Peer);}catch(ArgumentException){dup=true;}
Need(dup,"DUPLICATE_SYMBOL_REJECTED");
var truncated=tape.Select(s=>s with{Bars=s.Bars.TakeLast(12).ToArray()}).ToArray();
Need(NativeReconstructibleInnovation.Forecast(truncated,"S0",now,NativeReconstructibleInnovation.Peer) is null,"INSUFFICIENT_HISTORY_UNKNOWN");
// Session breaks are native missing intervals, not missing price values to interpolate.
var sessioned=Enumerable.Range(0,360).Select(i=>{
    long t=start+(i/6*24L+i%6)*3_600_000L;decimal p=100m+(decimal)Math.Sin(i*.4d);
    return new NativeClosedMarketBar(t,t+3_600_000L,p,p+.2m,p-.2m,p+.05m,100);
}).ToArray();
long resumed=sessioned[^1].CloseAt+3_600_000L;
var acquired=NativeClosedInformationalHistory.Read(resumed,sessioned.Length,i=>sessioned[i].OpenAt,i=>sessioned[i],
    NativeReconstructibleInnovation.MaximumNativeHistoryBars);
Need(acquired.Length>200&&acquired.Zip(acquired.Skip(1),(a,b)=>a.CloseAt!=b.OpenAt).Any(x=>x),"SESSION_GAPS_PRESERVED");
Need(acquired.All(b=>b.CloseAt<resumed)&&!acquired.Contains(sessioned[^1]),"NO_FORMING_OR_FUTURE_BAR");
var stock=NativeReconstructibleInnovation.Forecast(new[]{new NativeSourceSeries("STOCK",null,acquired)},"STOCK",acquired[^1].CloseAt+1000L,NativeReconstructibleInnovation.Shock);
Need(stock is {Samples:>=30},"SESSIONED_MODEL_RECONSTRUCTIBLE_WITHOUT_INTERPOLATION");
var restored=rebuilt!;
Need(NativeReconstructibleInnovation.Forecast(tape,"S0",restored.ValidUntil,NativeReconstructibleInnovation.Peer) is null,"EXACT_EXPIRY_IN_SHARED_CACHE");
Need(NativeReconstructibleInnovation.Forecast(tape,"S0",restored.ValidUntil+1000L,NativeReconstructibleInnovation.Peer) is null,"EXPIRED_FORECAST_NOT_REDATED");
var shortContext=tape.Select(s=>s with{Bars=s.Bars.TakeLast(72).ToArray()}).ToArray();
var shortForecast=NativeReconstructibleInnovation.Forecast(shortContext,"S0",now,NativeReconstructibleInnovation.Peer)!;
var longForecast=NativeReconstructibleInnovation.Forecast(tape,"S0",now,NativeReconstructibleInnovation.Peer)!;
Need(shortForecast.Samples<72&&longForecast.Samples==72,"SOURCE_BARS_ARE_NOT_MATURED_OBSERVATION_COUNT");
Need(longForecast.ResidualStandardDeviation>=longForecast.MeanUncertainty,"RESIDUAL_DISPERSION_SEPARATE_FROM_MEAN_SEM");
var olderLocal=tape.Select(s=>s.Symbol=="S0"?s with{Bars=s.Bars[..^3]}:s).ToArray();
Need(NativeReconstructibleInnovation.Forecast(olderLocal,"S0",now,NativeReconstructibleInnovation.Peer) is null,"STALE_LOCAL_WITH_FRESH_PEERS_REJECTED");
var remaining=NativeInnovationRemainingValue.Estimate(longForecast with{AnchorPrice=100m,MeanPriceChange=1m},now,105m,1,1m,1m,1m,2m)!;
Need(remaining.GrossIncrementEur==-4m&&remaining.NetAfterDebitCeilingEur==-6m,"REMAINING_VALUE_USES_CURRENT_LIQUIDATION_AND_DEBIT");
Need(NativeInnovationRemainingValue.Estimate(longForecast,now,100m,1,1m,1m,1m,null) is null,"MISSING_CARRY_NOT_ZERO");
Need(NativeInnovationRemainingValue.Estimate(longForecast,longForecast.ValidUntil,100m,1,1m,1m,1m,0m) is null,"MANAGEMENT_EXPIRY_SHARED");
// Separate point-estimate economics from conservative funding planning.
var diagnosticForecast=longForecast with {AnchorPrice=100m,MeanPriceChange=1m};
var hypotheticalCosts=new NativeInnovationContinuationCosts(diagnosticForecast.Symbol,1,1m,now,
    diagnosticForecast.ValidUntil,now,new string('a',64),.25m,.1m,.05m);
var comparison=NativeInnovationRemainingValue.Compare(diagnosticForecast,now,100m,1,1m,1m,1m,2m,hypotheticalCosts)!;
Need(comparison.ConditionalNetIncrementEur==.65m&&comparison.ConditionalNetAfterOpportunityEur==.6m&&
    comparison.GrossLessFundingCeilingEur==-1m,"EXPECTED_COST_AND_CEILING_SEPARATED");
var unknown=NativeInnovationRemainingValue.Compare(diagnosticForecast,now,100m,1,1m,1m,1m,2m,null)!;
Need(unknown.ConditionalNetIncrementEur is null&&unknown.GrossLessFundingCeilingEur==-1m,
    "UNKNOWN_COST_NOT_ZERO");
var credit=NativeInnovationRemainingValue.Compare(diagnosticForecast,now,100m,1,1m,1m,1m,2m,
    hypotheticalCosts with {ExpectedFundingDebitEur=-.25m})!;
Need(credit.ConditionalNetIncrementEur==1.15m,"EXPECTED_CREDIT_NOT_ERASED");
bool futureCostRejected=false;
try{NativeInnovationRemainingValue.Compare(diagnosticForecast,now,100m,1,1m,1m,1m,2m,
    hypotheticalCosts with {AvailableAt=now+1});}catch(ArgumentException){futureCostRejected=true;}
Need(futureCostRejected,"FUTURE_COST_EVIDENCE_REJECTED");
bool capRejected=false;
try{NativeInnovationRemainingValue.Compare(diagnosticForecast,now,100m,1,1m,1m,1m,2m,
    hypotheticalCosts with {ExpectedFundingDebitEur=3m});}catch(ArgumentException){capRejected=true;}
Need(capRejected,"EXPECTED_COST_CONTRADICTS_CEILING");
var repeated=NativeReconstructibleInnovation.Forecast(tape.ToArray(),"S0",now+1000L,NativeReconstructibleInnovation.Peer)!;
Need(NativeReconstructibleInnovation.CompareObservation(longForecast,repeated)=="REPEATED_FORECAST_OUTPUT",
    "GLOBAL_CONTEXT_REOBSERVATION_NOT_NEW_OUTPUT");
Need(NativeReconstructibleInnovation.CompareObservation(longForecast,repeated with {MeanPriceChange=repeated.MeanPriceChange+.01m})=="REVISED_FORECAST_OUTPUT",
    "SAME_OPPORTUNITY_REVISED_OUTPUT");
Need(NativeReconstructibleInnovation.CompareObservation(longForecast,repeated with {OriginAt=repeated.OriginAt+3600000L})=="DISTINCT_OPPORTUNITY",
    "NEW_LOCAL_ANCHOR_IS_DISTINCT");
var persistent=NativeReconstructibleInnovation.Forecast(tape,"S0",now,NativeReconstructibleInnovation.Persistence);
Need(persistent is {HorizonBars:4}&&persistent.ValidUntil-persistent.OriginAt==4*3_600_000L,"PERSISTENCE_HORIZON_IS_NOT_TIME_EXIT");
var ranked=tape.Select(s=>s with {AssetClass="SYNTHETIC_CLASS"}).ToArray();
var rf=NativeReconstructibleInnovation.Forecast(ranked,"S0",now,NativeReconstructibleInnovation.RankTransition);
var ra=NativeReconstructibleInnovation.Forecast(ranked,"S0",now,NativeReconstructibleInnovation.RankAdaptive);
Need(rf is {HorizonBars:2,RankDiagnostic.ContextWeight:1m}&&ra is {RankDiagnostic.ContextWeight:>=0m and <=1m},"ORDINAL_PAIRED_ADAPTIVE_MODEL");
Need(JsonSerializer.Serialize(ra)==JsonSerializer.Serialize(NativeReconstructibleInnovation.Forecast(ranked.Select(s=>s with {Bars=s.Bars.ToArray()}).ToArray(),"S0",now,NativeReconstructibleInnovation.RankAdaptive)),"ORDINAL_REBUILD");
Need(NativeReconstructibleInnovation.Forecast(tape,"S0",now,NativeReconstructibleInnovation.RankAdaptive) is null,"ORDINAL_UNKNOWN_CLASS");
var shortValue=NativeInnovationRemainingValue.CompareLiquidation(diagnosticForecast,now,100m,101m,-1,1m,1m,1m,2m,null)!;
Need(shortValue.GrossIncrementEur==-1m&&shortValue.ConditionalNetIncrementEur is null,"SHORT_ASK_LIQUIDATION_CONSTANT_SPREAD");
var watch=System.Diagnostics.Stopwatch.StartNew();
for(int i=0;i<20;i++)foreach(var s in tape)
    NativeReconstructibleInnovation.Forecast(tape,s.Symbol,now,NativeReconstructibleInnovation.Peer);
watch.Stop();
Console.WriteLine(JsonSerializer.Serialize(new{Checks=17,ContinuationAndIdentityChecks=8,OrdinalAndLiquidationChecks=4,Model=rebuilt,PagedHistoryAcquisition=true,
    PriorChildProcessTerminated=true,SeparateProcessReacquisitionParity=true,ModelRebuildParity=true,FullPolicyRamLossMonetaryRecovery=false,
    ActualCloudHistoryExecuted=false,Repeated140ForecastMilliseconds=watch.Elapsed.TotalMilliseconds,Orders=0,CloudActivated=false}));
