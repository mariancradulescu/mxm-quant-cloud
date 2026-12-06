using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    // The pinned funding recovery archive has a Target/Witness envelope;
    // it is not the newer NativeValuationPrefix serialization.
    internal static NativeReusableValuationRegistry AdaptFrozenFundingRegistry(JsonElement doc,string digest)
    {
        FrozenSourceNeed(doc.GetProperty("Orders").GetInt32()==0&&!doc.GetProperty("CloudActivated").GetBoolean()&&
            doc.GetProperty("OriginalPoliciesReplayed").GetInt32()==0,"EQ_REGISTRY_ARCHIVE_SCOPE");
        var seen=new HashSet<(string,long,string)>();
        var rows=new List<NativeValuationPrefix>();
        foreach(var row in doc.GetProperty("Rows").EnumerateArray())
        {
            var t=row.GetProperty("Target");var w=row.GetProperty("Witness");
            string symbol=t.GetProperty("Symbol").GetString()!,side=t.GetProperty("Side").GetString()!;
            long at=t.GetProperty("At").GetInt64();
            FrozenSourceNeed(!string.IsNullOrWhiteSpace(symbol)&&side is "BID" or "ASK"&&seen.Add((symbol,at,side)),"EQ_REGISTRY_ARCHIVE_ID");
            if(w.GetProperty("Status").GetString()!="AUTHENTIC_LATEST_PREFIX")continue;
            var witness=w.Deserialize<NativeHistoricalFundingPrefix>(Json)!;
            FrozenSourceNeed(witness.SearchThrough==at&&witness.SearchFrom==at-345600000L&&
                witness.PriceAtCharge(at,345600000L) is >0m,"EQ_REGISTRY_ARCHIVE_PREFIX");
            rows.Add(new(symbol,side,witness,digest));
        }
        FrozenSourceNeed(rows.Count>0,"EQ_REGISTRY_ARCHIVE_EMPTY");
        return new NativeReusableValuationRegistry(rows,compact:true);
    }
    public static void CheckFrozenRegistryEnvelope()
    {
        using var sample=JsonDocument.Parse("""
            {"Orders":0,"CloudActivated":false,"OriginalPoliciesReplayed":0,"Rows":[{"Target":{"Symbol":"X","Side":"BID","At":400000000},"Witness":{"Status":"AUTHENTIC_LATEST_PREFIX","SearchFrom":54400000,"SearchThrough":400000000,"At":399999999,"Price":12.5,"PrefixNewestFirst":true,"LeadingTimestampComplete":true}}]}
            """);
        var registry=AdaptFrozenFundingRegistry(sample.RootElement,new string('a',64));
        FrozenSourceNeed(registry.At("X",true,400000000)?.Price==12.5m&&registry.At("X",true,400000001) is null&&registry.At("X",false,400000000) is null,"EQ_REGISTRY_LITERAL_NO_EXTENSION");
    }

    // Frozen unknown equity clocks, no ledger mutation or execution permission.
    public static int RunFrozenEquityRegistryCause(string sourcePath,string tapePath,string registryPath,string queryDir,string output)
    {
        const string sh="6aff5270b394a4599ef64bd8531f861c5d540438dd93289046155ebd5810245d";
        const string rh="70b9584c73efa7ddad357a42346287356074c6c341c02e9642a8ae79575a007f";
        FrozenSourceNeed(FactorialFileSha(sourcePath)==sh&&FactorialFileSha(registryPath)==rh,"EQ_REGISTRY_SOURCE_SHA");
        EerInput input;using(var file=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(file,Json)!;
        var books=Directory.GetFiles(queryDir,"*-equity.json").OrderBy(x=>x,StringComparer.Ordinal)
            .Select(x=>JsonSerializer.Deserialize<FrozenEquityQueryFile>(File.ReadAllBytes(x),Json)!).ToArray();
        FrozenSourceNeed(books.Length==4&&books.Select(b=>(b.Id,b.Cost)).Distinct().Count()==4&&books.Sum(b=>b.OriginalUnknownCount)==17830&&
            books.All(b=>b.Queries.Length+b.HeldRosterMismatchCount==b.OriginalUnknownCount&&b.Cost is 0 or 2),"EQ_REGISTRY_BOOKS");
        using var tape=new EerProtectionTape(tapePath);
        using var registryDoc=JsonDocument.Parse(File.ReadAllBytes(registryPath));
        var registry=AdaptFrozenFundingRegistry(registryDoc.RootElement,rh);
        string[] env={"MXM_ECONOMIC_COMPOSE_HELD_SIDES","MXM_ECONOMIC_ALTERNATE_HELD_FX"};
        FrozenSourceNeed(env.All(k=>Environment.GetEnvironmentVariable(k) is null),"EQ_REGISTRY_BASELINE_ENV");
        var reports=new List<object>();var witnesses=new List<object>();
        var prior=new Dictionary<(string,string,int,long),(bool Supported,LedgerQuote? Quote)>();
        for(int mode=0;mode<3;mode++)
        {
            Environment.SetEnvironmentVariable(env[0],mode==2?"1":null);
            string label=new[]{"SOURCE_PREFIX","VERIFIED_REGISTRY","COMPOSED_OFFICIAL_FX"}[mode];
            var source=new EerEvidence(input){MarketTimeFx=true,ValuationTape=tape,HeldRegistry=mode==0?null:registry,RecoverAlternateOfficialFx=mode==2};
            foreach(var book in books)
            {
                var reasons=new Dictionary<string,long>(StringComparer.Ordinal);
                long supported=0,fresh=0,exact=0,positions=0,marks=0,missing=0;
                var cache=book.Queries.SelectMany(q=>q.Positions.Select(p=>(p.Symbol,q.At))).Distinct()
                    .OrderBy(x=>x.At).ThenBy(x=>x.Symbol,StringComparer.Ordinal).ToDictionary(x=>x,x=>{
                        source.BeginHistoricalClock();
                        var m=source.InspectHeldMark(x.Symbol,x.At,book.Cost/2m,includeQuote:true);
                        var key=(book.Id,x.Symbol,book.Cost,x.At);
                        if(mode>0&&prior.TryGetValue(key,out var old)&&old.Supported&&m.Quote!=old.Quote)
                            FrozenCount(reasons,"PRIOR_SUPPORTED_MARK_CHANGED");
                        prior[key]=(m.Quote is not null,m.Quote);
                        witnesses.Add(new{Mode=label,book.Id,book.Cost,Mark=m,Components=m.Quote is null?source.ValuationComponents(x.Symbol,x.At):null});
                        return m;
                    });
                foreach(var q in book.Queries)
                {
                    if(q.Positions.Length!=q.Held){FrozenCount(reasons,"ROSTER_MISMATCH");continue;}
                    var rows=q.Positions.Select(p=>cache[(p.Symbol,q.At)]).ToArray();
                    positions+=rows.Length;
                    foreach(var m in rows){FrozenCount(reasons,"POSITION/"+m.Status);if(m.Quote is not null)marks++;else missing++;}
                    if(rows.Length==0||rows.Any(m=>m.Quote is null))continue;
                    supported++;
                    if(rows.All(m=>m.BidAt==q.At&&m.AskAt==q.At))exact++;
                    if(rows.All(m=>m.Status is "AUTHENTIC_FRESH_PAIR" or "AUTHENTIC_COMPOSED_FRESH_SIDES"))fresh++;
                }
                reports.Add(new{Mode=label,book.Id,book.Cost,Requested=book.OriginalUnknownCount,book.HeldRosterMismatchCount,
                    PositionAppearances=positions,SupportedPositionAppearances=marks,MissingPositionAppearances=missing,
                    DistinctSymbolClocks=cache.Count,AllHeldMarksSupported=supported,AllFreshPairs=fresh,AllExactSourceBidAsk=exact,
                    Reasons=reasons,ConditionalValuationOnly=true,EquityRestated=0});
            }
            Environment.SetEnvironmentVariable(env[0],null);
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study="OWNER_FROZEN_EQUITY_REGISTRY_CAUSE_1",
            SourceSha256=sh,RegistrySha256=rh,Reports=reports,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,
            CloudActivated=false,IndependentConfirmation=false,EquityRestated=0,GlobalDrawdownCertified=false},Json));
        File.WriteAllBytes(output+".private",JsonSerializer.SerializeToUtf8Bytes(witnesses,Json));
        return 0;
    }
}
