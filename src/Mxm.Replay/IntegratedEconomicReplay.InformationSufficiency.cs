using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    const string InformationStudy="OWNER_INFORMATION_SUFFICIENCY_1";
    const long InfoHour=3_600_000L,InfoDay=86_400_000L;
    // Forecast competition uses ONLY already matured chronological validation.
    // Zero is a price predictor, not WAIT or a funded portfolio. No economic gate.
    internal static string ChooseInformation(decimal zero,decimal local,decimal full)
        =>zero<=local&&zero<=full?"ZERO":local<=full?"LOCAL":"FULL";
    public static int InformationProof()
    {
        if(ChooseInformation(1m,2m,3m)!="ZERO"||ChooseInformation(3m,1m,2m)!="LOCAL"||
           ChooseInformation(3m,2m,1m)!="FULL"||ChooseInformation(1m,1m,1m)!="ZERO")
            throw new InvalidDataException("INFORMATION_REFERENCE_SELECTION");
        Console.WriteLine("INFORMATION_REFERENCE_SELECTION_OK");return 0;
    }
    sealed class InformationScore
    {
        public int N,PathN,Directional,Correct,ZeroSelected,LocalSelected,FullSelected;
        public decimal Mse,Mae,Brier,FavorableMae,AdverseMae,Signed,Observed;
        public void Add(decimal prediction,decimal probability,decimal y,decimal? favorable,decimal? adverse,
            decimal up,decimal down,string? selected=null)
        {
            N++;decimal err=prediction-y;Mse+=err*err;Mae+=Math.Abs(err);
            decimal pe=probability-(y>0m?1m:0m);Brier+=pe*pe;
            int side=Math.Sign(prediction);Signed+=side*y;Observed+=y;
            if(side!=0){Directional++;if(side*y>0m)Correct++;}
            if(favorable.HasValue&&adverse.HasValue){PathN++;FavorableMae+=Math.Abs(up-favorable.Value);AdverseMae+=Math.Abs(down-adverse.Value);}
            if(selected=="ZERO")ZeroSelected++;else if(selected=="LOCAL")LocalSelected++;else if(selected=="FULL")FullSelected++;
        }
    }
    public static int RunInformationSufficiency(string planPath,string sourcePath,string output)
    {
        var p=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(planPath),Json)!;
        EerInput input;using(var f=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(f,Json)!;
        if(p.Study!=InformationStudy||p.Start!=input.Start||p.End!=input.End||
           p.SourceProtocolSha256!=input.ProtocolSha256||p.EvidenceManifestSha256!=input.EvidenceManifestSha256||
           !(p.Start<p.SelectionFrom&&p.SelectionFrom<p.EvaluationFrom&&p.EvaluationFrom<p.End))
            throw new InvalidDataException("INFORMATION_SOURCE_BINDING");
        var series=input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)).ToArray();
        var index=series.ToDictionary(s=>s.Symbol,s=>s.Bars.ToDictionary(b=>b.CloseAt),StringComparer.Ordinal);
        var daily=new Dictionary<(string Phase,int Horizon,string Model,long Day,string Symbol),InformationScore>();
        var missing=new Dictionary<string,int>(StringComparer.Ordinal);
        var coverage=new Dictionary<(string Phase,int Horizon,string Status),int>();
        void Miss(string k)=>missing[k]=missing.GetValueOrDefault(k)+1;
        void Cover(string phase,int h,string k)
        {var key=(phase,h,k);coverage[key]=coverage.GetValueOrDefault(key)+1;}
        int clocks=0;
        var origins=series.SelectMany(s=>s.Bars.Select(b=>b.CloseAt)).Distinct()
            .Where(t=>t+EurOffset>=p.SelectionFrom&&t+EurOffset<p.End).OrderBy(t=>t);
        foreach(long origin in origins)
        {
            long at=origin+EurOffset;
            string phase=at<p.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
            var prefix=NativeComplementarySources.ClosedSeries(series,at);
            foreach(var local in prefix)
            {
                if(local.Bars.Length<2||local.Bars[^1].CloseAt!=origin)continue; // no stale repeated anchor
                var b=local.Bars[^1];var prior=local.Bars[^2];
                if(prior.CloseAt!=b.OpenAt||b.Close<=0m){Miss("INVALID_LOCAL_ANCHOR");continue;}
                decimal range=Math.Max(b.High-b.Low,Math.Max(Math.Abs(b.High-prior.Close),Math.Abs(b.Low-prior.Close)));
                if(range<=0m){Miss("ZERO_RANGE");continue;}
                foreach(int h in new[]{1,2})
                {
                    long target=origin+h*InfoHour;
                    if(target>=p.End||at<p.EvaluationFrom&&target>=p.EvaluationFrom){Cover(phase,h,"RIGHT_CENSORED_OR_CROSS_PHASE");continue;}
                    // Fit and freeze all candidate values before reading target label.
                    // This existing native model supplies the identical aligned history to both masks.
                    var data=NativeComplementarySources.Observations(prefix,local.Symbol,at,h);
                    NativeSourceForecast? own=null,full=null;
                    decimal zeroLoss=0m,probability=0m,up=0m,down=0m,drift=0m;
                    string? selected=null;
                    if(data is { } d)
                    {
                        own=NativeComplementarySources.Estimate(d.Rows,d.Target,at,0,h,d.Range);
                        full=NativeComplementarySources.Estimate(d.Rows,d.Target,at,7,h,d.Range);
                        if(own is not null&&full is not null)
                        {
                            var maturedRows=d.Rows.Where(x=>x.At<x.AvailableAt&&x.AvailableAt<at).OrderBy(x=>x.At).TakeLast(72).ToArray();
                            var dates=maturedRows.Select(x=>x.AvailableAt/InfoDay).Distinct().OrderBy(x=>x).ToArray();
                            long split=dates[^2]*InfoDay;
                            var val=maturedRows.Where(x=>x.At>=split&&x.AvailableAt>=split).GroupBy(x=>x.AvailableAt/InfoDay).ToArray();
                            zeroLoss=val.Average(g=>g.Average(x=>x.Outcome*x.Outcome))/h;
                            probability=val.Average(g=>g.Average(x=>x.Outcome>0m?1m:0m));
                            up=val.Average(g=>g.Average(x=>x.Favorable));down=val.Average(g=>g.Average(x=>x.Adverse));
                            drift=maturedRows.GroupBy(x=>x.AvailableAt/InfoDay).Average(g=>g.Average(x=>x.Outcome));
                            if(own.LatestAvailableAt>=at||full.LatestAvailableAt>=at||d.Range!=range)
                                throw new InvalidDataException("INFORMATION_CAUSAL_OR_SCALE_BINDING");
                            selected=ChooseInformation(zeroLoss,own.ValidationLoss,full.ValidationLoss);
                        }
                    }
                    if(!index[local.Symbol].TryGetValue(target,out var terminal)||terminal.OpenAt!=target-InfoHour||terminal.Close<=0m)
                    {Cover(phase,h,"ENDPOINT_UNKNOWN");continue;}
                    decimal y=(terminal.Close-b.Close)/range;
                    var path=Enumerable.Range(1,h).Select(j=>index[local.Symbol].GetValueOrDefault(origin+j*InfoHour)).ToArray();
                    bool complete=path.Select((v,j)=>v is not null&&v.OpenAt==origin+j*InfoHour&&v.CloseAt==origin+(j+1)*InfoHour&&v.Low>0m&&v.High>=v.Low).All(x=>x);
                    decimal? favorable=complete?Math.Max(0m,(path.Max(v=>v!.High)-b.Close)/range):null;
                    decimal? adverse=complete?Math.Max(0m,(b.Close-path.Min(v=>v!.Low))/range):null;
                    Cover(phase,h,complete?"ENDPOINT_AND_PATH_KNOWN":"ENDPOINT_KNOWN_PATH_UNKNOWN");
                    if(selected is null||own is null||full is null)
                    {Cover(phase,h,"ENDPOINT_KNOWN_MODEL_UNSUPPORTED");continue;}
                    Cover(phase,h,"COMMON_MODEL_ENDPOINT_SUPPORT");
                    void Add(string name,decimal mean,decimal prob,decimal f,decimal a,string? chosen=null)
                    {
                        var key=(phase,h,name,at/InfoDay,local.Symbol);
                        if(!daily.TryGetValue(key,out var score))daily.Add(key,score=new());
                        score.Add(mean,prob,y,favorable,adverse,f,a,chosen);
                    }
                    Add("ZERO_MOVEMENT_PRIOR_FREQUENCY",0m,probability,up,down);
                    Add("PAST_DRIFT",drift,probability,up,down);
                    Add("LOCAL",own.Mean,own.PositiveFraction,own.Favorable,own.Adverse);
                    Add("FULL",full.Mean,full.PositiveFraction,full.Favorable,full.Adverse);
                    if(selected=="ZERO")Add("CAUSAL_REFERENCE_COMPETITION",0m,probability,up,down,selected);
                    else
                    {
                        var chosen=selected=="LOCAL"?own:full;
                        Add("CAUSAL_REFERENCE_COMPETITION",chosen.Mean,chosen.PositiveFraction,chosen.Favorable,chosen.Adverse,selected);
                    }
                }
            }
            if(++clocks%96==0)Console.WriteLine("INFORMATION_CLOCKS "+clocks);
        }
        var rows=daily.Select(x=>new{x.Key.Phase,x.Key.Horizon,x.Key.Model,x.Key.Day,x.Key.Symbol,
            x.Value.N,x.Value.PathN,x.Value.Directional,x.Value.Correct,
            Mse=x.Value.Mse/x.Value.N,Mae=x.Value.Mae/x.Value.N,Brier=x.Value.Brier/x.Value.N,
            Signed=x.Value.Signed/x.Value.N,Observed=x.Value.Observed/x.Value.N,
            FavorableMae=x.Value.PathN>0?x.Value.FavorableMae/x.Value.PathN:(decimal?)null,
            AdverseMae=x.Value.PathN>0?x.Value.AdverseMae/x.Value.PathN:(decimal?)null,
            x.Value.ZeroSelected,x.Value.LocalSelected,x.Value.FullSelected}).ToArray();
        var summaries=rows.GroupBy(x=>(x.Phase,x.Horizon,x.Model)).Select(g=>
        {
            var days=g.GroupBy(x=>x.Day).ToArray();
            return new{g.Key.Phase,g.Key.Horizon,g.Key.Model,Days=days.Length,Observations=g.Sum(x=>x.N),
                PathObservations=g.Sum(x=>x.PathN),DayBalancedMse=days.Average(d=>d.Average(x=>x.Mse)),
                DayBalancedMae=days.Average(d=>d.Average(x=>x.Mae)),DayBalancedBrier=days.Average(d=>d.Average(x=>x.Brier)),
                DayBalancedSignedPriceR=days.Average(d=>d.Average(x=>x.Signed)),
                FavorableMae=days.Average(d=>d.Average(x=>x.FavorableMae)),
                AdverseMae=days.Average(d=>d.Average(x=>x.AdverseMae)),
                ZeroSelected=g.Sum(x=>x.ZeroSelected),LocalSelected=g.Sum(x=>x.LocalSelected),FullSelected=g.Sum(x=>x.FullSelected)};
        }).ToArray();
        foreach(var g in summaries.GroupBy(x=>(x.Phase,x.Horizon)))
            if(g.Count()!=5||g.Select(x=>x.Observations).Distinct().Count()!=1||g.Select(x=>x.PathObservations).Distinct().Count()!=1)
                throw new InvalidDataException("INFORMATION_PAIRED_LABEL_SUPPORT");
        // Source-schedule coverage, independent of price forecasts/selection.
        // No new offer is emitted and no future charge quote is read.
        var funding=new Dictionary<(string Symbol,string Phase,string Status),int>();
        foreach(var market in input.Markets)
        {
            var stream=new EerStream(market);
            foreach(long at in (market.ScheduledClocks??Array.Empty<long>()).Where(t=>t>=p.SelectionFrom&&t<p.End))
            {
                string phase=at<p.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
                void Count(string status){var key=(market.Market.Name,phase,status);funding[key]=funding.GetValueOrDefault(key)+1;}
                if(market.Market.DatedDevelopment is not { } terms||terms.Contract.ObservedAtUtcMs>at)
                {Count("TERMS_MISSING_OR_FUTURE");continue;}
                if(terms.TradingMode!=0||terms.Margin.Length==0){Count("TRADING_TERMS_OR_MARGIN_UNSUPPORTED");continue;}
                if(stream.Next(at) is not long next){Count("NEXT_MANAGEMENT_UNKNOWN");continue;}
                long through=stream.AtOrAfter(at+InfoHour,at)??next;
                long? fullClock=stream.AtOrAfter(at+4*InfoHour,at);
                foreach(int side in terms.ShortAllowed?new[]{1,-1}:new[]{1})
                {
                    Count("ELIGIBLE_SOURCE_SIDE_CLOCK");
                    if(through>=at+4*InfoHour)Count("ORIGINAL_ADAPTER_SPAN_COVERS_H4");
                    else Count("ORIGINAL_ADAPTER_SPAN_SHORTER_THAN_H4");
                    if(fullClock is not long end){Count("H4_CALENDAR_COVERAGE_UNKNOWN");continue;}
                    long[]? charge;
                    try{charge=NativeBrokerContractCosts.ObservedDailySwapChargeClocks(terms.Contract,at,end,side,terms.Contract.MinimumUnits,terms.AccountSwapFree);}
                    catch(ArgumentException){Count("H4_CONTRACT_OR_VOLUME_INVALID");continue;}
                    if(charge is null)Count("H4_CHARGE_SCHEDULE_UNKNOWN");
                    else if(charge.Length==0)
                    {
                        Count("H4_CONDITIONAL_NO_NONZERO_CHARGE");
                        if(through<at+4*InfoHour)Count("SHORT_ADAPTER_SPAN_BUT_CONDITIONAL_H4_NO_CHARGE");
                    }
                    else Count("H4_NONZERO_CHARGE_REQUIRES_TERMS_AND_VALUATION");
                }
            }
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=InformationStudy,SourceSha256=FactorialFileSha(sourcePath),
            ProtocolSha256=FactorialFileSha(planPath),UniqueOriginClocks=clocks,Missing=missing,
            Coverage=coverage.Select(x=>new{x.Key.Phase,x.Key.Horizon,x.Key.Status,Count=x.Value}).ToArray(),
            Summaries=summaries,Daily=rows,FundingCoverage=funding.Select(x=>new{x.Key.Symbol,x.Key.Phase,x.Key.Status,Count=x.Value}).ToArray(),
            FundingScope="SCHEDULED_CONTRACT_SIDE_CLOCKS_NOT_ACTUAL_ADMISSION_OFFERS; CONDITIONAL_ARCHIVED_TERMS_AND_CALENDAR_NOT_CERTIFIED_HISTORICAL_RUNTIME",
            PriceScope="UNIQUE_EXACT_CLOSED_ANCHOR; H1/H2 ENDPOINT_COMPONENT_SEPARATE_FROM PATH; MATCHED MODELS BEFORE ECONOMIC FILTER",
            FullOpportunityPopulationCertified=false,IndependentConfirmation=false,PortfolioEvaluated=false,
            OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false},Json));
        return 0;
    }
}
