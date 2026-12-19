using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record RecentEstateItem(string Symbol,string Timeframe,string File,string Sha256,int Rows);
    sealed record RecentEstateBars(string Symbol,string Timeframe,NativeClosedMarketBar[] Bars);
    sealed record RecentEstateCategory(string Symbol,JsonElement Category);
    // Keep official category IDs opaque. No numeric-to-text coercion or new taxonomy.
    static long? RecentCategoryId(RecentEstateCategory row)
    {
        RecentNeed(!string.IsNullOrWhiteSpace(row.Symbol),"RECENT_ABC_CATEGORY_SYMBOL");
        if(row.Category.ValueKind==JsonValueKind.Null)return null;
        RecentNeed(row.Category.ValueKind==JsonValueKind.Number&&row.Category.TryGetInt64(out _),
            "RECENT_ABC_CATEGORY_TOKEN");
        long id=row.Category.GetInt64();
        RecentNeed(id>=0,"RECENT_ABC_CATEGORY_NEGATIVE");
        return id;
    }
    static Dictionary<string,long?> RecentCategoryRoster(RecentEstateCategory[] rows,string[] symbols)
    {
        RecentNeed(rows.Length==symbols.Length&&rows.Select(x=>x.Symbol).Distinct(StringComparer.Ordinal).Count()==rows.Length&&
            rows.Select(x=>x.Symbol).Order(StringComparer.Ordinal).SequenceEqual(symbols.Order(StringComparer.Ordinal)),
            "RECENT_ABC_CATEGORY_ROSTER");
        return rows.ToDictionary(x=>x.Symbol,RecentCategoryId,StringComparer.Ordinal);
    }
    static Dictionary<long,string> RecentCategoryClasses(Dictionary<string,long?> categories)
        =>categories.Where(x=>x.Value.HasValue&&NativeOfficialAssetClasses.ResolveCaptured(x.Key) is not null)
            .GroupBy(x=>x.Value!.Value)
            .Select(g=>new{Category=g.Key,Classes=g.Select(x=>NativeOfficialAssetClasses.ResolveCaptured(x.Key)!).Distinct().ToArray()})
            .Where(x=>x.Classes.Length==1).ToDictionary(x=>x.Category,x=>x.Classes[0]);
    static void RecentBarContract(RecentEstateItem item,RecentEstateBars bars)
    {
        var tf=Enum.Parse<NativeBarTimeframe>(item.Timeframe);
        long width=NativeClosedMarketContext.Duration(tf);
        RecentNeed(bars.Symbol==item.Symbol&&bars.Timeframe==item.Timeframe&&bars.Bars.Length==item.Rows&&
            bars.Bars.All(b=>b.CloseAt-b.OpenAt==width&&b.OpenAt>=0&&b.Low>0m&&b.Low<=Math.Min(b.Open,b.Close)&&
                b.High>=Math.Max(b.Open,b.Close)&&b.TickVolume>=0)&&
            bars.Bars.Zip(bars.Bars.Skip(1),(a,b)=>a.CloseAt<=b.OpenAt).All(x=>x),"RECENT_ABC_EXACT_BAR_SERIES");
    }
    sealed record RecentContractFixture(RecentEstateCategory[] Categories,RecentEstateItem[] Manifest,RecentEstateBars[] Series,
        NativeEurDevelopmentProfile Profile);
    public static int VerifyRecentEstateContract(string path)
    {
        var f=ReadRecent<RecentContractFixture>(path);
        var ids=RecentCategoryRoster(f.Categories,new[]{"EURUSD","GBPUSD","AAPL.US","BTCUSD","UNKNOWN","UNMAPPED","NULL"});
        var classes=RecentCategoryClasses(ids);
        RecentNeed(ids["EURUSD"]==17&&ids["UNKNOWN"]==17&&ids["NULL"] is null&&ids["UNMAPPED"]==999999&&
            classes[17]=="Forex (Spot)"&&!classes.ContainsKey(18)&&!classes.ContainsKey(999999),"RECENT_ABC_CATEGORY_FIXTURE");
        RecentNeed(f.Manifest.Length==3&&f.Series.Length==3&&f.Profile.UseRecentComplementaryTimeframes&&
            f.Profile.ComponentProfiles is {Length:2},"RECENT_ABC_FIXTURE_PROFILE");
        foreach(var item in f.Manifest)RecentBarContract(item,f.Series.Single(s=>s.Symbol==item.Symbol&&s.Timeframe==item.Timeframe));
        foreach(string bad in new[]{"true","\"17\"","17.5","{}","-1","9223372036854775808"})
        {
            var row=JsonSerializer.Deserialize<RecentEstateCategory>("{\"Symbol\":\"X\",\"Category\":"+bad+"}",RecentEstateJson)!;
            try{RecentCategoryId(row);}
            catch(InvalidDataException){continue;}
            throw new InvalidDataException("RECENT_ABC_INVALID_CATEGORY_ACCEPTED");
        }
        try{RecentCategoryRoster(f.Categories,new[]{"OTHER"});}
        catch(InvalidDataException){return 0;}
        throw new InvalidDataException("RECENT_ABC_WRONG_ROSTER_ACCEPTED");
    }
    sealed record RecentEstateAbcPlan(string Study,string SourceSha256,string ManifestSha256,string CategoriesSha256,string RegistrySha256,
        long From,long SelectionFrom,long EvaluationFrom,long Until,string[] ReferenceSymbols,string[] InformationSymbols,string[] MonetarySymbols,
        NativeEurDevelopmentProfile Profile);
    sealed class RecentLane(RecentEstateItem item,NativeBarTimeframe timeframe,NativeClosedMarketBar[] bars)
    {
        public RecentEstateItem Item{get;}=item;
        public NativeBarTimeframe Timeframe{get;}=timeframe;
        readonly NativeInformationalLaneCache cache=new();
        public NativeTimeframeSourceSeries At(long at)=>new(Item.Symbol,Timeframe,
            cache.Read(at,bars.Length,i=>bars[i].OpenAt,i=>bars[i],NativeComplementaryTimeframes.HistoryBars(Timeframe)));
    }
    static readonly JsonSerializerOptions RecentEstateJson=new(){NumberHandling=JsonNumberHandling.AllowReadingFromString};
    static T ReadRecent<T>(string path)
    {using var f=File.OpenRead(path);return JsonSerializer.Deserialize<T>(f,RecentEstateJson)??throw new InvalidDataException("RECENT_ABC_JSON");}
    static void RecentNeed(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
    static readonly string[] RecentReference="AAPL.US,BTCUSD,ETHUSD,EURJPY,EURUSD,GBPUSD,GER40-F,SpotBrent,SpotCrude,US500,USDJPY,XAGUSD,XAUUSD".Split(',');
    static string[] RecentScope(string arm,string[] reference,string[] expanded)=>arm=="C"?expanded:reference;
    public static int VerifyRecentEstateAbc()
    {
        VerifyPavPathEvidence();
        var all=RecentReference.Concat(new[]{"ADDITIONAL"}).ToArray();
        RecentNeed(RecentReference.Length==13&&RecentReference.Distinct().Count()==13&&
            RecentScope("A",RecentReference,all).SequenceEqual(RecentScope("B",RecentReference,all))&&
            RecentScope("C",RecentReference,all).Length==14,"RECENT_ABC_MONETARY_SCOPE");
        return 0;
    }
    public static int RunRecentEstateAbc(string planPath,string sourcePath,string work,string output,string tapePath,string registryPath)
    {
        var p=ReadRecent<RecentEstateAbcPlan>(planPath);
        var manifestPath=Path.Combine(work,"cross-manifest.json");var categoryPath=Path.Combine(work,"abc-categories.json");
        // New recovery is opt-in to a distinct future registration only.
        bool closedPrefixRecovery=p.Study=="OWNER_RECENT_ESTATE_ABC_HELD_AUTHORITY_3";
        RecentNeed((p.Study=="OWNER_RECENT_ESTATE_ABC_NATIVE_1"||p.Study=="OWNER_RECENT_ESTATE_ABC_NATIVE_CONTRACT_RECOVERY_2"||closedPrefixRecovery)&&p.SourceSha256==FactorialFileSha(sourcePath)&&
            p.ManifestSha256==FactorialFileSha(manifestPath)&&p.CategoriesSha256==FactorialFileSha(categoryPath)&&
            p.RegistrySha256==FactorialFileSha(registryPath)&&p.From==1786320000000L&&p.Until==1795651200000L&&
            p.From<p.SelectionFrom&&p.SelectionFrom<p.EvaluationFrom&&p.EvaluationFrom<p.Until&&
            p.ReferenceSymbols.Order(StringComparer.Ordinal).SequenceEqual(RecentReference)&&p.InformationSymbols.Length==111&&
            p.InformationSymbols.Distinct().Count()==111&&p.MonetarySymbols.Length==61&&p.MonetarySymbols.Distinct().Count()==61&&
            p.ReferenceSymbols.All(p.MonetarySymbols.Contains)&&p.MonetarySymbols.All(p.InformationSymbols.Contains)&&
            p.Profile.UseRecentComplementaryTimeframes&&p.Profile.ComponentProfiles is {Length:2}&&
            p.Profile.UseStandaloneEconomicProtection&&p.Profile.UseWitnessedPortfolioDrawdownGuard&&
            p.Profile.ReservePreventiveDrawdownHeadroom&&p.Profile.PersistWitnessedPortfolioCloseUntilExecutable&&
            p.Profile.ReserveMarginForStopRisk&&p.Profile.KeepAdmissionRiskAtFill&&p.Profile.ResizeWithinAdmissionRiskAtFill,
            "RECENT_ABC_PLAN_BINDING");
        EerInput input;using(var f=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(f,Json)!;
        RecentNeed(input.Start==p.From&&input.End==p.Until&&input.ExtendedEconomicContext&&
            input.Markets.Select(m=>m.Market.Name).Order(StringComparer.Ordinal).SequenceEqual(p.MonetarySymbols.Order(StringComparer.Ordinal)),
            "RECENT_ABC_MONETARY_SOURCE_DOMAIN");
        var roster=ReadRecent<RecentEstateItem[]>(manifestPath);
        RecentNeed(roster.Length==709&&roster.Select(x=>(x.Symbol,x.Timeframe)).Distinct().Count()==709&&
            roster.Select(x=>x.Symbol).Distinct().Order(StringComparer.Ordinal).SequenceEqual(p.InformationSymbols.Order(StringComparer.Ordinal)),
            "RECENT_ABC_INFORMATION_ROSTER");
        var categories=ReadRecent<RecentEstateCategory[]>(categoryPath);
        var categoryBy=RecentCategoryRoster(categories,p.InformationSymbols);
        // Only a unique captured class witness can extend the existing scoped grouping.
        // An unknown ID or null never becomes a known class by default.
        var categoryClass=RecentCategoryClasses(categoryBy);
        string? Class(string symbol)=>NativeOfficialAssetClasses.ResolveCaptured(symbol)??
            (categoryBy.GetValueOrDefault(symbol) is long category?categoryClass.GetValueOrDefault(category):null);
        var lanes=new List<RecentLane>();var coverage=new List<object>();
        foreach(var item in roster)
        {
            string root=Path.GetFullPath(work).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            string file=Path.GetFullPath(Path.Combine(work,item.File));
            RecentNeed(!Path.IsPathRooted(item.File)&&file.StartsWith(root,StringComparison.Ordinal)&&
                FactorialFileSha(file)==item.Sha256,"RECENT_ABC_MEMBER_HASH");
            if(item.Timeframe is not ("H1" or "M15" or "M5"))continue;
            var bars=ReadRecent<RecentEstateBars>(file);var tf=Enum.Parse<NativeBarTimeframe>(item.Timeframe);
            RecentBarContract(item,bars);
            lanes.Add(new(item,tf,bars.Bars));
            var inDomain=bars.Bars.Where(b=>b.OpenAt>=p.From&&b.CloseAt<=p.Until).ToArray();
            coverage.Add(new{item.Symbol,item.Timeframe,item.Sha256,item.Rows,InMonetaryDomain=inDomain.Length,
                FirstClose=inDomain.Length==0?(long?)null:inDomain[0].CloseAt,LastClose=inDomain.Length==0?(long?)null:inDomain[^1].CloseAt});
        }
        Directory.CreateDirectory(output);
        // Independent source cursors, valuation tape state and diagnostics per arm.
        // Input data and closed-bar frames are read-only by construction here.
        using var tapeA=new EerProtectionTape(tapePath);
        using var tapeB=new EerProtectionTape(tapePath);
        using var tapeC=new EerProtectionTape(tapePath);
        EerEvidence CreateSource(EerProtectionTape tape)=>new EerEvidence(input){MarketTimeFx=true,ValuationTape=tape,MinimumFundingHorizonMs=3_600_000L,
            CaptureFamilyBarrierWindows=true,CaptureHoldingValuationGaps=true,RecoverFreshHoldingMarks=true,
            CaptureBetweenDecisionValuationGaps=true,RecoverFreshRegistryHoldingMarks=true,
            RecoverClosedFundingPrefixHoldingMarks=closedPrefixRecovery,HeldRegistry=LoadValuationRegistry(registryPath)};
        var sources=new Dictionary<string,EerEvidence>{{"A",CreateSource(tapeA)},{"B",CreateSource(tapeB)},{"C",CreateSource(tapeC)}};
        var tapes=new Dictionary<string,EerProtectionTape>{{"A",tapeA},{"B",tapeB},{"C",tapeC}};
        var armStreams=sources.Keys.ToDictionary(id=>id,id=>input.Markets.ToDictionary(m=>m.Market.Name,m=>new EerStream(m),StringComparer.Ordinal));
        string scenario=EerHash(GeneralSha(File.ReadAllBytes(planPath))+"|0");
        var cases=new[]{"A","B","C"}.Select(id=>(Id:id,Book:new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralProbe,
            fundingScenarioId:scenario,eurDevelopmentProfile:p.Profile))).ToArray();
        RecentNeed(cases.All(c=>c.Book.ModelSummary.CashEur==300m),"RECENT_ABC_INITIAL_CAPITAL");
        var reference=p.ReferenceSymbols.ToHashSet(StringComparer.Ordinal);
        var frameCounts=cases.ToDictionary(c=>c.Id,c=>new Dictionary<string,long>(StringComparer.Ordinal));
        var informationCounts=new Dictionary<(string Arm,string Tf),long>();
        long clocks=0;var timer=System.Diagnostics.Stopwatch.StartNew();
        for(long at=p.From+EurOffset;at<p.Until;at+=EurStep)
        {
            // Exactly the same clock and source frames for each alternative. Only roster axes differ.
            var full=lanes.Select(l=>l.At(at)).Where(l=>l.Bars.Length>0).ToArray();
            var limited=full.Where(l=>reference.Contains(l.Symbol)).ToArray();
            RecentNeed(full.All(l=>l.Bars.All(b=>b.Bar.CloseAt<at&&b.SuccessorAt<at)),"RECENT_ABC_NO_FUTURE_INFORMATION");
            NativeSourceSeries[] H1(NativeTimeframeSourceSeries[] fs)=>fs.Where(l=>l.Timeframe==NativeBarTimeframe.H1)
                .Select(l=>new NativeSourceSeries(l.Symbol,Class(l.Symbol),l.Bars.Select(b=>b.Bar).ToArray())).ToArray();
            var fullH1=H1(full);var limitedH1=H1(limited);
            foreach(var c in cases)
            {
                var source=sources[c.Id];var streams=armStreams[c.Id];var tape=tapes[c.Id];
                source.BeginHistoricalClock();
                var markets=streams.Values.Select(m=>source.Frame(m,at,scenario,0m,general:true)).OfType<Ucp1MarketFrame>().ToArray();
                var monetary=c.Id=="C"?markets:markets.Where(m=>reference.Contains(m.Symbol)).ToArray();
                var info=c.Id=="A"?limited:full;
                foreach(var m in monetary)frameCounts[c.Id][m.Symbol]=frameCounts[c.Id].GetValueOrDefault(m.Symbol)+1;
                foreach(var g in info.GroupBy(l=>l.Timeframe.ToString()))
                    informationCounts[(c.Id,g.Key)]=informationCounts.GetValueOrDefault((c.Id,g.Key))+g.Count();
                var frame=new Ucp1Frame(at,monetary){ContextualH1Sources=c.Id=="A"?limitedH1:fullH1,InformationalTimeframes=info};
                tape.Between(c.Book,at-1,source,streams,scenario,0m);
                source.Advance(c.Book,frame with{Protection=tape.GridCoverage(c.Book,at)},streams,scenario,0m);
            }
            clocks++;
            if(clocks%288==0)Console.WriteLine("RECENT_ABC_PROGRESS clock="+at+" clocks="+clocks);
        }
        string checkpoints=Path.Combine(work,"recent-abc-private");Directory.CreateDirectory(checkpoints);
        foreach(var c in cases)
        {
            RecentNeed(c.Book.CompleteModelTrips.All(t=>c.Id=="C"?p.MonetarySymbols.Contains(t.Symbol):reference.Contains(t.Symbol)),
                "RECENT_ABC_CLOSED_MONETARY_ROSTER");
            c.Book.WriteHistoricalEurCheckpoint(Path.Combine(checkpoints,c.Id+".json"));
        }
        // File presence is source provenance only, never executable coverage.
        var protectionFileRoster=p.MonetarySymbols.Select(symbol=>new{Symbol=symbol,
            Sides=new[]{true,false}.Select(bid=>new{Side=bid?"BID":"ASK",
                Lanes=new[]{"eer1","full-session"}.Select(lane=>
                {
                    string prefix=Path.Combine(tapePath,GeneralSha(System.Text.Encoding.UTF8.GetBytes(symbol))+(bid?"-bid-":"-ask-")+lane);
                    return new{Lane=lane,TicksFilePresent=File.Exists(prefix+".ticks"),CoverageFilePresent=File.Exists(prefix+".coverage")};
                }).ToArray()}).ToArray()}).ToArray();
        var result=new{p.Study,ProtocolSha256=FactorialFileSha(planPath),p.SourceSha256,p.ManifestSha256,p.CategoriesSha256,p.RegistrySha256,
            p.From,p.SelectionFrom,p.EvaluationFrom,p.Until,MonetarySourceEnd=input.End,SourceMarketCount=input.Markets.Length,
            InformationMarkets=p.InformationSymbols.Length,VerifiedSeries=roster.Length,ConsumedTimeframes=new[]{"H1","M15","M5"},
            ConsumedLaneCount=lanes.Count,Coverage=coverage,ClassKnown=p.InformationSymbols.Count(s=>Class(s) is not null),
            HistoricalTaxonomyCertified=false,SeparateSourceTapeAndStreams=true,OrderInvarianceCertified=false,Clocks=clocks,InitialCapitalEurPerAlternative=300,CapitalResets=0,
            SharedPortfolioEvaluations=cases.Length,AlternativeProfitsSummed=false,Orders=0,SourceBrokerRequests=0,CloudActivated=false,
            AnnualQualification=false,IndependentConfirmationCertified=false,ContinuousDrawdownCertified=false,
            AdaptiveMonetaryAuthorityAtEachClock=true,AllPotentialMarketsExecutableCertified=false,OriginalPolicyReplayed=false,
            InformationLaneOccurrences=informationCounts.Select(x=>new{x.Key.Arm,Timeframe=x.Key.Tf,Count=x.Value}).ToArray(),
            InformationLaneOccurrenceScope="SUPPLIED_NONEMPTY_LANES_BEFORE_ADVANCE_NOT_ACTUAL_PREDICTOR_USE",
            ActualPredictiveConsumptionCertified=false,ProtectionFileRoster=protectionFileRoster,
            ProtectionFilePresenceCertifiesExecutableCoverage=false,ClosedFundingPrefixRecoveryEnabled=closedPrefixRecovery,
            Books=cases.Select(c=>new{c.Id,InformationSymbols=c.Id=="A"?p.ReferenceSymbols:p.InformationSymbols,
                MonetaryCandidateSymbols=RecentScope(c.Id,p.ReferenceSymbols,p.MonetarySymbols),MarketFrameCounts=frameCounts[c.Id],
                Result=HistoricalBook(c.Book,new[]{p.From,p.SelectionFrom,p.EvaluationFrom,p.Until}),
                WholePeriodMonetary=PavCashScore(c.Book,p.From,p.Until),LaterMonetary=PavCashScore(c.Book,p.EvaluationFrom,p.Until),
                Details=EconomicStudyDetails(c.Book,sources[c.Id],armStreams[c.Id])}).ToArray(),ElapsedMilliseconds=timer.ElapsedMilliseconds};
        File.WriteAllBytes(Path.Combine(output,"result.json"),JsonSerializer.SerializeToUtf8Bytes(result,Json));
        File.WriteAllBytes(Path.Combine(output,"holding-valuation-gaps.json"),JsonSerializer.SerializeToUtf8Bytes(sources.Select(x=>new{Arm=x.Key,Gaps=x.Value.HoldingValuationGapReport()}).ToArray(),Json));
        File.WriteAllBytes(Path.Combine(output,"holding-valuation-lane-provenance.json"),JsonSerializer.SerializeToUtf8Bytes(sources.Select(x=>new{Arm=x.Key,Lanes=x.Value.HoldingValuationLaneProvenance()}).ToArray(),Json));
        return 0;
    }
}
