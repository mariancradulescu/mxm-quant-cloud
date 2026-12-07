using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed partial class EerEvidence
    {
        // Compare only clocks covered by new alternative evidence. A complete
        // latest-prefix contradiction can involve unequal observed times.
        public bool AlternateValuationConflict(string name,long at,NativeReusableValuationRegistry alternative)
        {
            foreach(bool bid in new[]{true,false})
            {
                var added=alternative.InspectAt(name,bid,at,out bool altConflict);
                if(altConflict)return true;
                if(added is null)continue;
                var merged=HeldRegistry?.InspectAt(name,bid,at,out bool registryConflict);
                // HeldRegistry is always nonnull for this registered probe.
                if(HeldRegistry is null||merged is null)return true;
                bool tapeConflict=false;
                var tick=ValuationTape?.InspectPrefix(name,bid,at,345600000L,out tapeConflict);
                if(tapeConflict)return true;
                var point=FundingAt(name,at);
                var funding=bid?point?.LatestBidPrefix:point?.LatestAskPrefix;
                foreach(var prior in new[]{merged,tick,funding})
                    if(prior?.PriceAtCharge(at,345600000L) is decimal price&&
                        (prior.At!=added.At||price!=added.Price))return true;
                var grid=At(name,at);
                if(grid is not null)
                {
                    long observed=bid?grid.BidAt:grid.AskAt;decimal price=bid?grid.Bid:grid.Ask;
                    if(observed<=at&&(observed>added.At||observed==added.At&&price!=added.Price))return true;
                }
            }
            return false;
        }
    }
    public static int RunAlternateMonetaryRestatement(string sourcePath,string tapePath,string registryPath,string alternatePath,
        string priorPath,string queryDir,string output)
    {
        const string sh="6aff5270b394a4599ef64bd8531f861c5d540438dd93289046155ebd5810245d";
        const string rh="70b9584c73efa7ddad357a42346287356074c6c341c02e9642a8ae79575a007f";
        FrozenSourceNeed(FactorialFileSha(sourcePath)==sh&&FactorialFileSha(registryPath)==rh,"EQ_ALTERNATE_SOURCE_BINDING");
        EerInput input;using(var file=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(file,Json)!;
        using var doc=JsonDocument.Parse(File.ReadAllBytes(registryPath));var original=doc.RootElement;
        // Adapt the original exact Target/Witness envelope identically to #47713334172.
        _=AdaptFrozenFundingRegistry(original,rh);
        var rows=original.GetProperty("Rows").EnumerateArray().Where(x=>x.GetProperty("Witness").GetProperty("Status").GetString()=="AUTHENTIC_LATEST_PREFIX")
            .Select(x=>new NativeValuationPrefix(x.GetProperty("Target").GetProperty("Symbol").GetString()!,
                x.GetProperty("Target").GetProperty("Side").GetString()!,x.GetProperty("Witness").Deserialize<NativeHistoricalFundingPrefix>(Json)!,rh)).ToArray();
        using var altDoc=JsonDocument.Parse(File.ReadAllBytes(alternatePath));
        var alt=altDoc.RootElement.Deserialize<NativeValuationPrefix[]>(Json)!;
        FrozenSourceNeed(alt.Length>0,"EQ_ALTERNATE_EMPTY");
        var alternative=new NativeReusableValuationRegistry(alt,true);
        var registry=new NativeReusableValuationRegistry(rows.Concat(alt),true);
        using var tape=new EerProtectionTape(tapePath);
        var books=Directory.GetFiles(queryDir,"*-equity.json").OrderBy(x=>x,StringComparer.Ordinal)
            .Select(x=>JsonSerializer.Deserialize<FrozenEquityQueryFile>(File.ReadAllBytes(x),Json)!).ToArray();
        FrozenSourceNeed(books.Length==4&&books.Sum(b=>b.OriginalUnknownCount)==17830&&books.All(b=>b.HeldRosterMismatchCount==0),"EQ_ALTERNATE_BOOKS");
        using var oldDoc=JsonDocument.Parse(File.ReadAllBytes(priorPath));
        var old=oldDoc.RootElement.EnumerateArray().ToDictionary(x=>(x.GetProperty("Id").GetString()!,x.GetProperty("Cost").GetInt32(),
            x.GetProperty("Mark").GetProperty("Symbol").GetString()!,x.GetProperty("Mark").GetProperty("At").GetInt64()),
            x=>x.GetProperty("Mark").Deserialize<EerEvidence.HeldMarkReceipt>(Json)!);
        FrozenSourceNeed(Environment.GetEnvironmentVariable("MXM_ECONOMIC_COMPOSE_HELD_SIDES") is null&&
            Environment.GetEnvironmentVariable("MXM_ECONOMIC_ALTERNATE_HELD_FX") is null,"EQ_ALTERNATE_ENV");
        Environment.SetEnvironmentVariable("MXM_ECONOMIC_COMPOSE_HELD_SIDES","1");
        var source=new EerEvidence(input){MarketTimeFx=true,ValuationTape=tape,HeldRegistry=registry,RecoverAlternateOfficialFx=true};
        var reports=new List<object>();var witness=new List<object>();var usedOld=new HashSet<(string,int,string,long)>();
        var altNames=alt.Select(a=>a.Symbol).Distinct(StringComparer.Ordinal).ToArray();
        long priorMarks=0,allPositions=0;
        foreach(var b in books)
        {
            long recovered=0,marks=0,exact=0,fresh=0,conditional=0,conflicts=0,priorChanged=0;
            decimal sampledPeak=300m,lower=0m;decimal? minimum=null;var reasons=new Dictionary<string,long>();
            foreach(var q in b.Queries.OrderBy(q=>q.At))
            {
                FrozenSourceNeed(q.Held==q.Positions.Length&&q.Positions.All(p=>p.EntryAt<=q.At&&p.Units>0m&&p.EntryPrice>0m)&&
                    q.Positions.Select(p=>p.PositionId).Distinct().Count()==q.Held,"EQ_ALTERNATE_QUERY_ID");
                source.BeginHistoricalClock();
                bool conflict=altNames.Any(name=>source.AlternateValuationConflict(name,q.At,alternative));
                if(conflict)conflicts++;
                var cache=q.Positions.Select(p=>p.Symbol).Distinct(StringComparer.Ordinal).ToDictionary(n=>n,n=>source.InspectHeldMark(n,q.At,b.Cost/2m,true));
                bool valid=!conflict;
                foreach(var p in q.Positions)
                {
                    allPositions++;var k=(b.Id,b.Cost,p.Symbol,q.At);var before=old[k];usedOld.Add(k);
                    var after=cache[p.Symbol];if(before.Quote is not null){priorMarks++;if(before.Quote!=after.Quote){priorChanged++;valid=false;}}
                    if(after.Quote is not null)marks++;else{valid=false;FrozenCount(reasons,after.Status);}
                }
                if(!valid||q.FundingCeilingEur is not decimal ceiling||ceiling<0m||q.Positions.Length==0)continue;
                decimal raw=q.CashEur+q.Positions.Sum(p=>FrozenFloating(p,cache[p.Symbol].Quote!));
                if(q.OriginalRawEquityEur is decimal originalRaw&&originalRaw!=raw)
                {FrozenCount(reasons,"ORIGINAL_RAW_EQUITY_CONFLICT");continue;}
                decimal value=raw-ceiling;recovered++;
                bool allExact=cache.Values.All(m=>m.BidAt==q.At&&m.AskAt==q.At);
                bool allFresh=cache.Values.All(m=>m.Status is "AUTHENTIC_FRESH_PAIR" or "AUTHENTIC_COMPOSED_FRESH_SIDES");
                if(allExact)exact++;if(allFresh)fresh++;else conditional++;
                sampledPeak=Math.Max(sampledPeak,value);lower=Math.Max(lower,1m-value/sampledPeak);
                minimum=minimum is null?value:Math.Min(minimum.Value,value);
                witness.Add(new{b.Id,b.Cost,q.At,q.CashEur,q.Positions,Marks=cache.Values,RawLiquidationEur=raw,
                    FundingCeilingEur=ceiling,ConditionalEquityEur=value,AllExact=allExact,AllFresh=allFresh,ExecutionCertified=false});
            }
            reports.Add(new{b.Id,b.Cost,Requested=b.OriginalUnknownCount,SupportedMarkAppearancesBeforeConflictGate=marks,
                RecoveredConditionalModelEquity=recovered,RemainingUnknown=b.OriginalUnknownCount-recovered,AllExact=exact,AllFresh=fresh,
                IncludesClosedOrOtherConditionalMark=conditional,ClocksWithAnyNewSourceConflict=conflicts,PriorSupportedMarkChanged=priorChanged,
                MinimumRecoveredEquity=minimum,OriginalKnownSampledPeak=b.KnownSampledPeak,
                MaximumKnownSampledPeak=b.KnownSampledPeak is decimal knownPeak?Math.Max(knownPeak,sampledPeak):sampledPeak,
                DrawdownOnRecoveredSubsequenceFromInitialCapital=lower,GlobalDrawdownCertified=false,Reasons=reasons});
        }
        FrozenSourceNeed(usedOld.Count==old.Count&&priorMarks==1175&&allPositions==22321,"EQ_ALTERNATE_PRIOR_ROSTER");
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study="OWNER_EQ_ALTERNATE_MONETARY_RESTATEMENT_1",
            SourceSha256=sh,OriginalRegistrySha256=rh,AlternateRegistrySha256=FactorialFileSha(alternatePath),AlternateRows=alt.Length,
            PriorSupportedMarkAppearances=priorMarks,PositionAppearances=allPositions,Reports=reports,
            OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,PolicyUnchanged=true,
            ExecutableLiquidityCertified=false,HistoricalTariffCertified=false,GlobalDrawdownCertified=false,IndependentConfirmation=false},Json));
        File.WriteAllBytes(output+".private",JsonSerializer.SerializeToUtf8Bytes(witness,Json));
        return 0;
    }
}
