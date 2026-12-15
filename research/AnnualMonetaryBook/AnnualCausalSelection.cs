using Mxm.Core;
internal static partial class Program
{
    const string CausalContinuityStudy="OWNER_ANNUAL_CAUSAL_COMPLEMENTARY_CONTINUITY_1";
    const string WaitSource="WAIT_NO_POSITIVE_PAIRED_GROSS_PROXY";
    static readonly string[] ContinuitySources={"ADAPTIVE_NATIVE","COMMON_H1","FIXED_M15","ADAPTIVE_CALIBRATED","PAST_DRIFT","LAST_BAR_DIRECTION"};
    sealed record CausalSelection(string Source,long Through,int Rows,int Days,decimal Probability,
        decimal BaselineValidationGross,decimal SelectedValidationGross);
    // Compare the same already-issued, matured price labels; no fitted new
    // prices or retrospective instrument winner roster. Equal day weights.
    // The gross direction proxy is NOT executable EUR or a confidence bound.
    static CausalSelection ChooseContinuitySource(IEnumerable<NativeRealizationOrigin> history,long cutoff)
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
        decimal value=selected==WaitSource?0m:Gross(validation,selected);
        return new(selected,days.SelectMany(g=>g).Max(r=>r.AvailableAt!.Value),days.Sum(g=>g.Length),
            days.Length,days.Average(g=>g.Average(r=>r.Outcome!.Value>0m?1m:0m)),baseline,value);
    }
    static Frozen[] SelectAnnualForecasts(Frozen[] original,Dictionary<(string Symbol,long At),NativeRealizationOrigin> issued,
        string privateRoot,string output)
    {
        var choices=new Dictionary<(string,long),CausalSelection>();
        var bySymbol=issued.Values.GroupBy(r=>r.Symbol).ToDictionary(g=>g.Key,g=>g.OrderBy(r=>r.At).ToArray());
        var changed=new List<Frozen>(original.Length);
        foreach(var f in original)
        {
            long cutoff=f.At/Day*Day;var key=(f.Symbol,cutoff);
            if(!choices.TryGetValue(key,out var choice))
            {
                choice=ChooseContinuitySource(bySymbol[f.Symbol],cutoff);choices.Add(key,choice);
            }
            var x=issued[(f.Symbol,f.At)];
            if(choice.Source=="ADAPTIVE_NATIVE"||choice.Source!=WaitSource&&!x.Forecasts.ContainsKey(choice.Source)){changed.Add(f);continue;}
            Check(choice.Through>=0&&choice.Through<cutoff&&cutoff<=f.At&&f.Adaptive is not null,
                "ANNUAL_CONTINUITY_CHOICE_CAUSAL");
            decimal selected=choice.Source==WaitSource?0m:x.Forecasts[choice.Source];
            changed.Add(f with {Adaptive=f.Adaptive! with{Mean=selected*x.Range/x.MonetaryScale,
                PositiveProbability=choice.Probability,LatestTrainingAt=Math.Max(f.Adaptive.LatestTrainingAt,choice.Through)},
                LatestFeedbackAt=Math.Max(f.LatestFeedbackAt,choice.Through)});
        }
        Write(Path.Combine(privateRoot,"annual-causal-selected-forecasts.json"),changed);
        Write(Path.Combine(output,"annual-causal-source-selection.json"),choices.OrderBy(x=>x.Key.Item2).ThenBy(x=>x.Key.Item1,StringComparer.Ordinal)
            .Select(x=>new{Symbol=x.Key.Item1,DayFrom=x.Key.Item2,Choice=x.Value}).ToArray());
        return changed.ToArray();
    }
    sealed partial class EnvironmentData
    {
        // Candidate eligibility compares prospective contractual exposure and
        // earlier actually observed fixing support, not past symbol P/L.
        // This is a conservative availability hypothesis, never authority
        // to book a future charge, never a guaranteed settlement or time exit.
        readonly Dictionary<(string,int,long),bool> continuityChargeSupport=new();
        public bool ProspectiveChargeSupport(string symbol,int side,decimal units,long at)
        {
            if(!M.AnnualContinuitySelection)return true;
            var c=TermsBy[symbol].Terms;long until=Math.Min(M.Until-1,at+7*Day);
            var clocks=NativeBrokerContractCosts.DeclaredResearchSwapClocks(Scenario(symbol),at,until,side,units,c.AccountSwapFree,at);
            if(clocks is null)return false;
            if(clocks.Length==0)return true;
            if(c.AccountType is not (0 or 1)||c.MoneyDigits is not (>=0 and <=18))return false;
            if(c.Contract.SwapCalculationType==0&&c.Contract.PipPosition is not (>=0 and <=18)||
               c.Contract.SwapCalculationType==2&&c.PriceDigits is not (>=0 and <=18)||
               c.Contract.SwapCalculationType is not (0 or 1 or 2))return false;
            if(c.Contract.SwapCalculationType!=1&&c.Contract.QuoteAsset=="EUR")return true;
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
                        NativeFundingOperandAuthority.NeedsBid(c.Contract.SwapCalculationType)&&evidence.Observation.Quote.Bid is not >0m)return false;
                }
                continuityChargeSupport[key]=true;
            }
            return true;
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
        VerifyProspectiveChargeSupport();
        Console.WriteLine("ANNUAL_CAUSAL_CONTINUITY_SELECTION_LITERAL_PASS");
    }
}
