using System.Security.Cryptography;
using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record RemainingRequest(string Stage,string CostScenario,int FrameBudget,string Output,
        string? Previous=null,string? PreviousSha256=null,string? Seed=null,string? SeedSha256=null,
        int OfferIndex=0,int ConcurrentLimit=16,int TotalLimit=512,bool CaptureObservedPath=false);

    // Load authentic input and derive closed-bar frames once per worker. The
    // parent may conserve every acknowledged slice before asking for the next.
    // No broker or credential context is required by this research command.
    public static int RunRemainingWorkServer(string inputFile,string workRoot)
    {
        using var input=File.OpenRead(inputFile);
        string inputHash=Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();input.Position=0;
        var source=JsonSerializer.Deserialize<Source>(input,Json)??throw new InvalidDataException("REMAINING_WORK_SOURCE_MISSING");
        if(source.Start<=0||source.End<=source.Start||source.End>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()||
            source.SourceRun.Length==0||!source.SourceRun.All(char.IsAsciiDigit)||
            source.ProtocolSha256.Length!=64||!source.ProtocolSha256.All(Uri.IsHexDigit)||
            source.Markets.Select(m=>m.Name).Distinct(StringComparer.Ordinal).Count()!=source.Markets.Length)
            throw new InvalidDataException("REMAINING_WORK_SOURCE_SCOPE");
        var markets=source.Markets.Select(m=>new MarketStream(m)).ToArray();
        var currency=markets.Single(m=>m.Source.Name=="EURUSD");var frames=new List<Ucp1Frame>();
        for(long at=source.Start+NativeIntegratedEconomicPolicy.ClockOffsetMs;at<source.End;at+=NativeIntegratedLifecycle.IntervalMs)
        {
            var fx=currency.At(at);
            var observations=fx is null||NativeClosedMarketContext.QuoteWitness(at,fx.BidAt,fx.AskAt,30_000L) is null?
                Array.Empty<Ucp1MarketFrame>():markets.Where(m=>m.Source.Contract.ObservedAtUtcMs>0)
                    .Select(m=>m.Frame(at,fx,closedContext:true)).OfType<Ucp1MarketFrame>().ToArray();
            frames.Add(new(at,observations));
        }
        var all=frames.ToArray();var contracts=source.Markets.ToDictionary(m=>m.Name,m=>m.Contract,StringComparer.Ordinal);
        string root=Path.GetFullPath(workRoot);Directory.CreateDirectory(root);
        string Resolve(string name)
        {
            string path=Path.GetFullPath(Path.Combine(root,name));
            if(Path.IsPathRooted(name)||!path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.Ordinal))
                throw new InvalidDataException("REMAINING_WORK_RELATIVE_PATH");
            return path;
        }
        string Digest(string path)
        {using var file=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();}
        JsonDocument Bound(string name,string? expected,string stage,string cost)
        {
            string path=Resolve(name);
            if(expected is null||Digest(path)!=expected)throw new InvalidDataException("REMAINING_WORK_PREDECESSOR_HASH");
            var doc=JsonDocument.Parse(File.ReadAllBytes(path));var p=doc.RootElement;
            if(p.GetProperty("Study").GetString()!="OWNER_COMMON_BOOK_REMAINING_INCREMENTAL_1"||
                p.GetProperty("InputSha256").GetString()!=inputHash||p.GetProperty("SourceRun").GetString()!=source.SourceRun||
                p.GetProperty("ProtocolSha256").GetString()!=source.ProtocolSha256||
                p.GetProperty("Stage").GetString()!=stage||p.GetProperty("CostScenario").GetString()!=cost)
            {doc.Dispose();throw new InvalidDataException("REMAINING_WORK_PREDECESSOR_SOURCE");}
            return doc;
        }
        Console.WriteLine("REMAINING_WORK_SERVER_READY");Console.Out.Flush();
        while(Console.ReadLine() is string line)
        {
            var request=JsonSerializer.Deserialize<RemainingRequest>(line,Json)??throw new InvalidDataException("REMAINING_WORK_REQUEST");
            if(request.CostScenario is not ("CENTRAL" or "ADVERSE")||request.FrameBudget<1)
                throw new InvalidDataException("REMAINING_WORK_REQUEST_SCOPE");
            using var previous=request.Previous is null?null:Bound(request.Previous,request.PreviousSha256,request.Stage,request.CostScenario);
            object result;bool complete;int? next=null;int? offers=null;string status;LedgerSummary? pilotBook=null;
            if(request.Stage=="seeds")
            {
                var prior=previous?.RootElement.GetProperty("Result").Deserialize<NativeFundedActionResearch.RemainingSeedSlice>(Json);
                var slice=NativeFundedActionResearch.GenerateRemainingSeeds(all,source.Start,source.End,request.CostScenario,request.FrameBudget,prior);
                result=slice;complete=slice.Complete;next=slice.NextFrameIndex;offers=slice.Offers.Length;pilotBook=slice.PilotBook;
                status=complete?"OBSERVATION_COMPLETE":"OBSERVATION_PREFIX_CONSERVED";
            }
            else if(request.Stage=="branches"&&request.Seed is not null)
            {
                using var seed=Bound(request.Seed,request.SeedSha256,"seeds",request.CostScenario);
                var slice=seed.RootElement.GetProperty("Result").Deserialize<NativeFundedActionResearch.RemainingSeedSlice>(Json)
                    ??throw new InvalidDataException("REMAINING_WORK_SEED_SLICE");
                if(request.OfferIndex<0||request.OfferIndex>=slice.Offers.Length)throw new InvalidDataException("REMAINING_WORK_SEED_ROW");
                var offer=slice.Offers[request.OfferIndex];string checkpoint=slice.Seeds[offer.InitialBookIdentity];
                if(NativeActionTargets.Hash(checkpoint)!=offer.InitialBookIdentity)
                    throw new InvalidDataException("REMAINING_WORK_ORIGINAL_SEED_HASH");
                var state=previous is null?NativeFundedActionResearch.BeginRemainingWork(checkpoint,offer.Offer,all,
                    checked((int)((offer.Offer.At-source.Start-NativeIntegratedEconomicPolicy.ClockOffsetMs)/NativeIntegratedLifecycle.IntervalMs)),
                    source.End,request.ConcurrentLimit,request.TotalLimit,request.CaptureObservedPath):
                    previous.RootElement.GetProperty("Result").Deserialize<NativeFundedActionResearch.RemainingWork>(Json)
                        ??throw new InvalidDataException("REMAINING_WORK_BRANCH_CHECKPOINT");
                if(state.InitialBookIdentity!=offer.InitialBookIdentity||state.ConcurrentLimit!=request.ConcurrentLimit||
                    state.CaptureObservedPath!=request.CaptureObservedPath||
                    JsonSerializer.Serialize(state.Offer,Json)!=JsonSerializer.Serialize(offer.Offer,Json)||
                    previous is not null&&(previous.RootElement.GetProperty("SeedSha256").GetString()!=request.SeedSha256||
                        previous.RootElement.GetProperty("TotalLimit").GetInt32()!=request.TotalLimit||
                        previous.RootElement.GetProperty("OfferIndex").GetInt32()!=request.OfferIndex))
                    throw new InvalidDataException("REMAINING_WORK_BRANCH_IDENTITY");
                var advanced=NativeFundedActionResearch.AdvanceRemainingWork(state,all,contracts,request.FrameBudget);
                result=advanced;complete=advanced.Complete;status=advanced.Status;
            }
            else throw new InvalidDataException("REMAINING_WORK_STAGE");
            string target=Resolve(request.Output),temporary=target+".partial";
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(output,new{Study="OWNER_COMMON_BOOK_REMAINING_INCREMENTAL_1",request.Stage,
                    request.CostScenario,source.SourceRun,source.ProtocolSha256,InputSha256=inputHash,source.Start,source.End,
                    request.PreviousSha256,request.SeedSha256,request.OfferIndex,request.ConcurrentLimit,request.TotalLimit,
                    Result=result,Orders=0,BrokerRequests=0,CloudActivated=false,
                    CurrentDecisionAuthorityTransferQualified=false,ContinuousDrawdownCertified=false},Json);
                output.Flush(flushToDisk:true);
            }
            File.Move(temporary,target,overwrite:false);
            // stdout is a JSON-lines transport, independent of the human-
            // readable file serializer used elsewhere in Replay.
            Console.WriteLine(JsonSerializer.Serialize(new{Path=request.Output,Sha256=Digest(target),Complete=complete,
                NextFrameIndex=next,NewOffers=offers,Status=status,PilotBook=pilotBook},
                new JsonSerializerOptions(Json){WriteIndented=false}));Console.Out.Flush();
        }
        return 0;
    }
}
