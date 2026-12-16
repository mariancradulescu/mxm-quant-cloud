using Mxm.Core;
internal static partial class Program
{
    const string CausalContinuityStudy="OWNER_ANNUAL_CAUSAL_COMPLEMENTARY_CONTINUITY_1";
    const string PeerSource="INFORMATIONAL_INTERMARKET_DISPLACEMENT";
    const string WaitSource="WAIT_NO_POSITIVE_PAIRED_GROSS_PROXY";
    static readonly string[] ContinuitySources={"ADAPTIVE_NATIVE","COMMON_H1","FIXED_M15","ADAPTIVE_CALIBRATED","PAST_DRIFT","LAST_BAR_DIRECTION"};
    sealed record CausalSelection(string Source,long Through,int Rows,int Days,decimal Probability,
        decimal BaselineValidationGross,decimal SelectedValidationGross);
    // Compare the same already-issued, matured price labels; no fitted new
    // prices or retrospective instrument winner roster. Equal day weights.
    // The gross direction proxy is NOT executable EUR or a confidence bound.
    static CausalSelection ChooseContinuitySource(IEnumerable<NativeRealizationOrigin> history,long cutoff,bool allowPeer=false)
    {
        var days=history.Where(r=>r.At<cutoff&&r.AvailableAt is long m&&r.At<m&&m<cutoff&&
            r.Outcome.HasValue&&r.At>=cutoff-28*Day&&ContinuitySources.All(k=>r.Forecasts.ContainsKey(k)))
            .GroupBy(r=>r.At/Day).OrderBy(g=>g.Key).Select(g=>g.ToArray()).ToArray();
        if(days.Length<10||days.Sum(g=>g.Length)<24)return new("ADAPTIVE_NATIVE",-1,0,0,.5m,0,0);
        int split=days.Length-5;
        var train=days.Take(split).ToArray();var validation=days.Skip(split).ToArray();
        decimal Gross(NativeRealizationOrigin[][] rows,string source)=>rows.Average(g=>g.Average(r=>Math.Sign(r.Forecasts[source])*r.Outcome!.Value));
        decimal Error(NativeRealizationOrigin[][] rows,string source)=>rows.Average(g=>g.Average(r=>
        {decimal e=r.Forecasts[source]-r.Outcome!.Value;return e*e;}));
        string selected=ContinuitySources.OrderByDescending(k=>Gross(train,k)).ThenBy(k=>Error(train,k)).ThenBy(k=>Array.IndexOf(ContinuitySources,k)).First();
        decimal baseline=Gross(validation,"ADAPTIVE_NATIVE"),proposed=Gross(validation,selected);
        if(Gross(train,selected)<=0m||proposed<=0m||proposed<=baseline)
            selected=baseline>0m?"ADAPTIVE_NATIVE":WaitSource;
        // Compare new peer information only on identical matured support;
        // it must beat the selected incumbent in both older and validation
        // days. Absence of the extra lane must not veto existing sources.
        if(allowPeer)
        {
            var paired=days.Select(g=>g.Where(r=>r.Forecasts.ContainsKey(PeerSource)).ToArray())
                .Where(g=>g.Length>0).ToArray();
            if(paired.Length>=10&&paired.Sum(g=>g.Length)>=24)
            {
                var old=paired.Take(paired.Length-5).ToArray();var recent=paired.Skip(paired.Length-5).ToArray();
                decimal prior=selected==WaitSource?0m:Gross(old,selected);
                decimal recentPrior=selected==WaitSource?0m:Gross(recent,selected);
                decimal peerOld=Gross(old,PeerSource),peerRecent=Gross(recent,PeerSource);
                if(peerOld>Math.Max(0m,prior)&&peerRecent>Math.Max(0m,recentPrior))
                    return new(PeerSource,paired.SelectMany(g=>g).Max(r=>r.AvailableAt!.Value),paired.Sum(g=>g.Length),
                        paired.Length,paired.Average(g=>g.Average(r=>r.Outcome!.Value>0m?1m:0m)),recentPrior,peerRecent);
            }
        }
        decimal value=selected==WaitSource?0m:Gross(validation,selected);
        return new(selected,days.SelectMany(g=>g).Max(r=>r.AvailableAt!.Value),days.Sum(g=>g.Length),
            days.Length,days.Average(g=>g.Average(r=>r.Outcome!.Value>0m?1m:0m)),baseline,value);
    }
    static Frozen[] SelectAnnualForecasts(Frozen[] original,Dictionary<(string Symbol,long At),NativeRealizationOrigin> issued,
        string privateRoot,string output)
    {
        var choices=new Dictionary<(string,long,bool),CausalSelection>();
        var bySymbol=issued.Values.GroupBy(r=>r.Symbol).ToDictionary(g=>g.Key,g=>g.OrderBy(r=>r.At).ToArray());
        var changed=new List<Frozen>(original.Length);
        foreach(var f in original)
        {
            var x=issued[(f.Symbol,f.At)];
            long cutoff=f.At/Day*Day;bool peer=x.Forecasts.ContainsKey(PeerSource);var key=(f.Symbol,cutoff,peer);
            if(!choices.TryGetValue(key,out var choice))
            {
                choice=ChooseContinuitySource(bySymbol[f.Symbol],cutoff,peer);choices.Add(key,choice);
            }
            if(choice.Source=="ADAPTIVE_NATIVE"||choice.Source!=WaitSource&&!x.Forecasts.ContainsKey(choice.Source)){changed.Add(f with{SelectionSource="ADAPTIVE_NATIVE"});continue;}
            Check(choice.Through>=0&&choice.Through<cutoff&&cutoff<=f.At&&f.Adaptive is not null,
                "ANNUAL_CONTINUITY_CHOICE_CAUSAL");
            decimal selected=choice.Source==WaitSource?0m:x.Forecasts[choice.Source];
            changed.Add(f with {Adaptive=f.Adaptive! with{Mean=selected*x.Range/x.MonetaryScale,
                PositiveProbability=choice.Probability,LatestTrainingAt=Math.Max(f.Adaptive.LatestTrainingAt,choice.Through)},
                LatestFeedbackAt=Math.Max(f.LatestFeedbackAt,choice.Through),SelectionSource=choice.Source});
        }
        Write(Path.Combine(privateRoot,"annual-causal-selected-forecasts.json"),changed);
        Write(Path.Combine(output,"annual-causal-source-selection.json"),choices.OrderBy(x=>x.Key.Item2).ThenBy(x=>x.Key.Item1,StringComparer.Ordinal)
            .Select(x=>new{Symbol=x.Key.Item1,DayFrom=x.Key.Item2,PeerAvailable=x.Key.Item3,Choice=x.Value}).ToArray());
        Write(Path.Combine(output,"annual-selected-source-census.json"),changed.GroupBy(x=>x.SelectionSource).OrderBy(g=>g.Key).Select(g=>new{Source=g.Key,Issued=g.Count()}).ToArray());
        return changed.ToArray();
    }
    // Reconstruct only new information from the same authenticated H1 bars,
    // with successor witnesses. Original six forecasts remain byte-identical.
    // The later captured official class map is a declared research taxonomy,
    // not proof of broker classification at the historical decision clock.
    static void AddAnnualInformationalPeers(string work,string output,Manifest manifest,
        Dictionary<(string Symbol,long At),NativeRealizationOrigin> issued)
    {
        var annual=Read<NativeEconomicSource>(Path.Combine(work,"h1/source.json"));
        Check(annual.Study=="OWNER_ANNUAL_H1_ADAPTIVE_PREDICTION_1"&&
            annual.SourceSha256=="e88f0ea330db424c3d4d40ce1237f758eb622a5e1dbc43475ae92b922f2845d9"&&
            annual.From==manifest.From&&annual.Until==manifest.Until&&annual.Series.Length==13&&
            annual.Series.Sum(x=>x.Bars.Length)==78605,"ANNUAL_SHARED_INFORMATION_SOURCE_BINDING");
        var classification=annual.Series.Select(x=>new NativeSourceSeries(x.Symbol,
            NativeOfficialAssetClasses.ResolveCaptured(x.Symbol),Array.Empty<NativeClosedMarketBar>())).ToArray();
        int supported=0,nonzero=0,unknownClass=0,missing=0;
        var coverage=new Dictionary<string,(int Supported,int Nonzero)>(StringComparer.Ordinal);
        int n=NativeClosedMarketContext.CoverageWindows.Single(x=>x.Timeframe==NativeBarTimeframe.H1).Count;
        foreach(var group in issued.Values.GroupBy(x=>x.At).OrderBy(g=>g.Key))
        {
            long at=group.Key;
            var lanes=annual.Series.Select(x=>new NativeTimeframeSourceSeries(x.Symbol,NativeBarTimeframe.H1,
                NativeClosedInformationalHistory.ReadWitnessed(at,x.Bars.Length,i=>x.Bars[i].OpenAt,i=>x.Bars[i],n))).ToArray();
            foreach(var x in group)
            {
                var asset=classification.SingleOrDefault(c=>c.Symbol==x.Symbol)?.AssetClass;
                if(asset is null){unknownClass++;continue;}
                var lane=lanes.SingleOrDefault(l=>l.Symbol==x.Symbol);
                if(lane is null||lane.Bars.Length!=n||!NativeComplementaryTimeframes.Valid(lane,at)||
                    lane.Bars[^1].Bar.CloseAt!=at-15000L){missing++;continue;}
                var bars=lane.Bars.Select(v=>v.Bar).ToArray();
                var relative=new NativeBarWindow(NativeBarTimeframe.H1,n,bars[^1].CloseAt,null,
                    "HISTORICAL_SUCCESSOR_WITNESSED_INFORMATION",NativeBarStatus.Ready,bars);
                var peers=NativeEconomicMechanisms.AlignedInformationalPeerBars(x.Symbol,asset,relative,classification,lanes,at);
                var signal=NativeEconomicMechanisms.IntermarketDisplacement(bars,peers);
                if(signal is null){missing++;continue;}
                decimal value=signal.Value.Side==0?0m:(signal.Value.Destination-bars[^1].Close)/x.Range;
                if(signal.Value.Side!=0&&Math.Sign(value)!=signal.Value.Side){missing++;continue;}
                x.Forecasts.Add(PeerSource,value);supported++;if(value!=0m)nonzero++;
                var c=coverage.GetValueOrDefault(x.Symbol);coverage[x.Symbol]=(c.Supported+1,c.Nonzero+(value!=0m?1:0));
            }
        }
        Check(supported+unknownClass+missing==issued.Count,"ANNUAL_SHARED_INFORMATION_CENSUS");
        Write(Path.Combine(output,"annual-informational-peer-coverage.json"),new{Issued=issued.Count,Supported=supported,
            Nonzero=nonzero,UnknownClass=unknownClass,MissingAlignedSupport=missing,SourceBars=78605,SourceSymbols=13,
            ClassSourceSha256=NativeOfficialAssetClasses.SourceSha256,HistoricalClassCertified=false,
            AdditionalNativeInventoryHistoricallyCovered=false,ExecutionAuthorityFromPeers=false,
            BySymbol=coverage.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>new{Symbol=x.Key,x.Value.Supported,x.Value.Nonzero}).ToArray()});
    }

    sealed partial class EnvironmentData
    {
        // Candidate eligibility compares prospective contractual exposure and
        // earlier actually observed fixing support, not past symbol P/L.
        // This is a conservative availability hypothesis, never authority
        // to book a future charge, never a guaranteed settlement or time exit.
        readonly Dictionary<(string,int,long),bool> continuityChargeSupport=new();
        readonly HashSet<(string Symbol,int Side,long At,string Reason)> continuitySupportObservations=new();
        public object[] ContinuitySupportCensus()=>continuitySupportObservations
            .GroupBy(x=>(x.Symbol,x.Side,x.Reason)).OrderBy(g=>g.Key.Symbol,StringComparer.Ordinal)
            .ThenBy(g=>g.Key.Side).ThenBy(g=>g.Key.Reason,StringComparer.Ordinal)
            .Select(g=>(object)new{g.Key.Symbol,g.Key.Side,g.Key.Reason,DistinctDecisionObservations=g.Count()}).ToArray();
        public object[] ContinuitySupportMonthlyCensus()=>continuitySupportObservations
            .GroupBy(x=>(Month:DateTimeOffset.FromUnixTimeMilliseconds(x.At).ToString("yyyy-MM",System.Globalization.CultureInfo.InvariantCulture),x.Symbol,x.Side,x.Reason))
            .OrderBy(g=>g.Key.Month,StringComparer.Ordinal).ThenBy(g=>g.Key.Symbol,StringComparer.Ordinal)
            .ThenBy(g=>g.Key.Side).ThenBy(g=>g.Key.Reason,StringComparer.Ordinal)
            .Select(g=>(object)new{g.Key.Month,g.Key.Symbol,g.Key.Side,g.Key.Reason,DistinctDecisionObservations=g.Count(),
                ActualAdmissionRejectionCertified=false}).ToArray();
        bool ContinuitySupportResult(string symbol,int side,long at,bool allowed,string reason)
        {
            continuitySupportObservations.Add((symbol,side,at,reason));return allowed;
        }
        public bool ProspectiveChargeSupport(string symbol,int side,decimal units,long at)
        {
            if(!M.AnnualContinuitySelection)return true;
            var c=TermsBy[symbol].Terms;long until=Math.Min(M.Until-1,at+7*Day);
            var clocks=NativeBrokerContractCosts.DeclaredResearchSwapClocks(Scenario(symbol),at,until,side,units,c.AccountSwapFree,at);
            if(clocks is null)return ContinuitySupportResult(symbol,side,at,false,"SCHEDULE_UNKNOWN");
            if(clocks.Length==0)return ContinuitySupportResult(symbol,side,at,true,"NO_DECLARED_CHARGE");
            if(c.AccountType is not (0 or 1)||c.MoneyDigits is not (>=0 and <=18))return ContinuitySupportResult(symbol,side,at,false,"ACCOUNT_TERMS_UNKNOWN");
            if(c.Contract.SwapCalculationType==0&&c.Contract.PipPosition is not (>=0 and <=18)||
               c.Contract.SwapCalculationType==2&&c.PriceDigits is not (>=0 and <=18)||
               c.Contract.SwapCalculationType is not (0 or 1 or 2))return ContinuitySupportResult(symbol,side,at,false,"TARIFF_TYPE_UNKNOWN");
            if(c.Contract.SwapCalculationType!=1&&c.Contract.QuoteAsset=="EUR")return ContinuitySupportResult(symbol,side,at,true,"DECLARED_FIXED_EUR_OPERANDS");
            // Each relevant slot needs three preceding weekly observations of
            // that exact UTC schedule. These observations exist independently
            // of actual held exposure. Future/current equal-clock rows excluded.
            foreach(long clock in clocks)
            {
                var key=(symbol,side,clock);
                // Only cache successful decisions after all source clocks mature.
                if(continuityChargeSupport.GetValueOrDefault(key))continue;
                for(int week=1;week<=3;week++)
                {
                    long prior=clock-week*7*Day;
                    if(prior<M.From||prior>=at||FundingEvidenceAt(symbol,prior,at) is not {} evidence||
                        evidence.AvailableAt>=at||
                        evidence.Observation.Quote.QuoteToEur is not {CreditToEur:>0m,DebitToEur:>0m} fx||
                        fx.DebitToEur<fx.CreditToEur||
                        NativeFundingOperandAuthority.NeedsBid(c.Contract.SwapCalculationType)&&evidence.Observation.Quote.Bid is not >0m)return ContinuitySupportResult(symbol,side,at,false,"PRIOR_EXACT_SLOT_SUPPORT_INCOMPLETE");
                }
                continuityChargeSupport[key]=true;
            }
            return ContinuitySupportResult(symbol,side,at,true,"PRIOR_EXACT_SLOT_SUPPORT_AVAILABLE");
        }
    }
    sealed partial class Book
    {
        readonly Dictionary<(string Source,string Action),int> continuityConsumption=new();
        readonly Dictionary<string,string> continuityFilledSources=new(StringComparer.Ordinal);
        void RecordContinuityConsumption(Offer offer,string action,string id)
        {
            string source=env.Forecasts.GetValueOrDefault((offer.Symbol,offer.H,offer.ForecastOrigin,"Endpoint"))?.SelectionSource??
                "NO_EXACT_SELECTED_ORIGIN";
            if(action=="OPEN_FILL")continuityFilledSources.Add(id,source);
            var key=(source,action);
            continuityConsumption[key]=continuityConsumption.GetValueOrDefault(key)+1;
        }
        void SaveContinuityConsumption()
        {
            string prefix=env.AnnualConsolidation?name+"-":"";
            Write(Path.Combine(output,prefix+"annual-source-consumption.json"),continuityConsumption.OrderBy(x=>x.Key.Source,StringComparer.Ordinal)
                .ThenBy(x=>x.Key.Action,StringComparer.Ordinal).Select(x=>new{x.Key.Source,x.Key.Action,Count=x.Value}).ToArray());
            Write(Path.Combine(output,prefix+"annual-prospective-charge-support.json"),env.ContinuitySupportCensus());
            Write(Path.Combine(output,prefix+"annual-prospective-charge-support-monthly.json"),env.ContinuitySupportMonthlyCensus());
            var fragments=ledger.ClosedFragments();
            Check(fragments.All(f=>continuityFilledSources.ContainsKey(f.PositionId)),"ANNUAL_ACTUAL_SOURCE_CLOSED_IDENTITY");
            var report=ledger.ClosedReport(f=>continuityFilledSources[f.PositionId]);
            Write(Path.Combine(output,prefix+"annual-source-net-reconciliation.json"),report);
            Write(Path.Combine(output,prefix+"annual-closed-by-selected-source.json"),report.Groups.Select(g=>new{
                Source=g.Key,g.CompleteEpisodes,g.Fragments,g.GrossEur,g.ConditionalReconciledNetEur,
                g.ExactFragmentNetEur,g.ExactGrossEur}).ToArray());
        }
    }
    static void VerifyProspectiveChargeSupport()
    {
        string root=Path.Combine(Path.GetTempPath(),"mxm-causal-charge-support-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            long from=Day,until=70*Day,at=40*Day+Hour;
            string[] symbols={"PCT","ZERO","EUR_FIXED"};
            Write(Path.Combine(root,"manifest.json"),new Manifest(Study,from,until,101*Day,new string('a',64),new string('b',64),
                "h1.json",new string('c',64),symbols,Policy:"DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1",
                ReconcileFundingCharges:true,NativeAnnualJointOpening:true,AnnualContinuitySelection:true));
            Write(Path.Combine(root,"terms.json"),symbols.Select(symbol=>
            {
                bool eur=symbol=="EUR_FIXED";var c=new NativeObservedContractTerms(symbol,eur?"EUR":"USD",100*Day,1,1,100,1,4,0,1,0,
                    eur?"EUR":"USD",0,eur?0:1,symbol=="ZERO"?0m:-365m,symbol=="ZERO"?0m:365m,2,24,0,3,false,0);
                return new Captured(symbol,from,100*Day,new Terms(c,new[]{new Margin(1,1,1)},true,0,false,0,2,2,new string('d',64),"FIXTURE"));
            }).ToArray());
            Write(Path.Combine(root,"frozen.json"),Array.Empty<Frozen>());
            Write(Path.Combine(root,"h1.json"),new Input(Array.Empty<NativeSourceSeries>()));
            Write(Path.Combine(root,"coverage.json"),symbols.SelectMany(s=>new[]{"BID","ASK"}.Select(side=>
                new Coverage(s,side,from,new[]{new[]{from,until-1}}))).ToArray());
            var env=new EnvironmentData(root);
            Check(env.ProspectiveChargeSupport("ZERO",1,1,at)&&env.ProspectiveChargeSupport("EUR_FIXED",1,1,at)&&
                !env.ProspectiveChargeSupport("PCT",1,1,at),"CONTINUITY_CONTRACT_SPECIFIC_AUTHORITY_NO_BLANKET_QUOTE_GATE");
            var clocks=NativeBrokerContractCosts.DeclaredResearchSwapClocks(env.Scenario("PCT"),at,at+7*Day,1,1,false,at)!;
            Check(clocks.Length>0,"CONTINUITY_FIXTURE_NONZERO_CHARGES");
            var past=clocks.SelectMany(t=>Enumerable.Range(1,3).Select(w=>t-w*7*Day)).Distinct().Order().ToArray();
            foreach(long clock in past)
                env.RestoreFundingEvidence(new[]{new FundingEvidence("PCT",clock,clock,new string('e',64),
                    new NativeResearchRolloverObservation(clock,new NativeObservedRolloverQuote(100m,
                        new NativeOriginalFxRate(1m,1m,new[]{"FIXTURE"}))))},at);
            Check(env.ProspectiveChargeSupport("PCT",1,1,at),"CONTINUITY_PRIOR_EXACT_SLOT_SUPPORT");
        }
        finally{Directory.Delete(root,true);}
    }
    static void VerifyAnnualCausalSelection()
    {
        const long cutoff=40*Day;
        NativeRealizationOrigin Row(int day,int j,decimal raw,decimal good,decimal outcome)=>
            new("X",day*Day+j*Hour,1m,1m,ContinuitySources.ToDictionary(k=>k,k=>k=="FIXED_M15"?good:raw),
                outcome,day*Day+(j+1)*Hour,raw);
        var rows=Enumerable.Range(20,15).SelectMany(d=>Enumerable.Range(0,3).Select(j=>Row(d,j,-1,1,1))).ToArray();
        var choice=ChooseContinuitySource(rows,cutoff);
        Check(choice.Source=="FIXED_M15"&&choice.Through<cutoff&&choice.SelectedValidationGross==1m,
            "ANNUAL_CONTINUITY_CAUSAL_COMPLEMENT_SELECTION");
        var future=Row(40,0,1,-1,999);
        Check(ChooseContinuitySource(rows.Append(future),cutoff)==choice,"ANNUAL_CONTINUITY_FUTURE_EXCLUDED");
        var adverse=rows.Select(x=>x with{Forecasts=ContinuitySources.ToDictionary(k=>k,k=>-1m)}).ToArray();
        Check(ChooseContinuitySource(adverse,cutoff).Source==WaitSource,"ANNUAL_CONTINUITY_NO_FORCED_SIGN");
        Check(ChooseContinuitySource(rows.Take(3),cutoff).Source=="ADAPTIVE_NATIVE","ANNUAL_CONTINUITY_INSUFFICIENT_SUPPORT_PRESERVES_BASE");
        var peers=adverse.Select(x=>x with{Forecasts=x.Forecasts.Concat(new[]{new KeyValuePair<string,decimal>(PeerSource,1m)}).ToDictionary(y=>y.Key,y=>y.Value)}).ToArray();
        Check(ChooseContinuitySource(peers,cutoff,true).Source==PeerSource&&
            ChooseContinuitySource(peers,cutoff,false).Source==WaitSource,
            "ANNUAL_SHARED_PEER_CONSUMED_ONLY_ON_MATCHED_POSITIVE_SUPPORT");
        VerifyProspectiveChargeSupport();
        Console.WriteLine("ANNUAL_CAUSAL_CONTINUITY_SELECTION_LITERAL_PASS");
    }
}
