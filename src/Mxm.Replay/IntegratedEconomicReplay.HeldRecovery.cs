using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record HeldDemand(string Symbol,long At,string[] Studies);
    sealed record RecoveryGroup(string Symbol,string Mode,long Session,long From,long Through,long[] Clocks);
    sealed record FrozenCore(LedgerEvent[] Events,Ucp1CurvePoint[] Curve,string Session);
    sealed record FrozenWrapper(string CoreCheckpoint);

    sealed record ValuationRegistryEnvelope(NativeValuationPrefix[] Rows);

    // Exact bounded view of the registered {"Rows":[...]} newline envelope.
    sealed class RegistryArrayStream:Stream
    {
        readonly Stream source;readonly long length;long position;
        public RegistryArrayStream(Stream source,long length){this.source=source;this.length=length;}
        public override bool CanRead=>true;public override bool CanSeek=>false;public override bool CanWrite=>false;
        public override long Length=>length;public override long Position{get=>position;set=>throw new NotSupportedException();}
        public override int Read(byte[] buffer,int offset,int count)
        {int n=source.Read(buffer,offset,(int)Math.Min(count,length-position));position+=n;return n;}
        public override int Read(Span<byte> buffer)
        {int n=source.Read(buffer[..(int)Math.Min(buffer.Length,length-position)]);position+=n;return n;}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken cancellationToken=default)
        {int n=await source.ReadAsync(buffer[..(int)Math.Min(buffer.Length,length-position)],cancellationToken).ConfigureAwait(false);position+=n;return n;}
        public override void Flush()=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    }
    static NativeReusableValuationRegistry? LoadValuationRegistry(string? path)
    {
        if(path is null)return null;
        using var stream=File.OpenRead(path);
        if(Environment.GetEnvironmentVariable("MXM_ECONOMIC_STREAM_REGISTRY")=="1")
        {
            byte[] prefix=System.Text.Encoding.UTF8.GetBytes("{\"Rows\":");
            var header=new byte[prefix.Length];
            if(stream.Length<prefix.Length+4)throw new InvalidDataException("STREAM_REGISTRY_ENVELOPE");
            stream.ReadExactly(header);stream.Position=stream.Length-3;
            var tail=new byte[3];stream.ReadExactly(tail);
            if(!header.SequenceEqual(prefix)||!tail.SequenceEqual(new byte[]{93,125,10}))
                throw new InvalidDataException("STREAM_REGISTRY_ENVELOPE");
            stream.Position=prefix.Length;
            using var array=new RegistryArrayStream(stream,stream.Length-prefix.Length-2);
            return NativeReusableValuationRegistry.FromArrayStream(array,Json);
        }
        // Deserialize the typed envelope directly: do not retain a multi-million
        // row JSON DOM while allocating the typed rows and building their index.
        var envelope=JsonSerializer.Deserialize<ValuationRegistryEnvelope>(stream,Json);
        if(envelope?.Rows is null)throw new InvalidDataException("VALUATION_REGISTRY_ROWS_REQUIRED");
        return new(envelope.Rows,compact:Environment.GetEnvironmentVariable("MXM_ECONOMIC_COMPACT_REGISTRY")=="1");
    }

    public static int RunHeldRecoveryPlan(string sourcePath,string tapePath,string demandsPath,string output,string? registryPath=null)
    {
        var bytes=File.ReadAllBytes(sourcePath);var input=JsonSerializer.Deserialize<EerInput>(bytes,Json)!;
        var demands=JsonSerializer.Deserialize<HeldDemand[]>(File.ReadAllBytes(demandsPath),Json)!;
        var source=new EerEvidence(input){MarketTimeFx=true,ValuationTape=new(tapePath),HeldRegistry=LoadValuationRegistry(registryPath)};
        var markets=input.Markets.ToDictionary(m=>m.Market.Name,StringComparer.Ordinal);
        var targets=new Dictionary<(string Symbol,string Mode,long Session),HashSet<long>>();
        int resolved=0;var assessments=new List<EerEvidence.HeldMarkReceipt>();
        foreach(var d in demands)
        {
            source.BeginHistoricalClock();
            var mark=source.InspectHeldMark(d.Symbol,d.At);
            if(registryPath is not null)assessments.Add(mark);
            if(mark.EvidenceSha256 is not null){resolved++;continue;}
            if(!markets.TryGetValue(d.Symbol,out var market)||market.Market.DatedDevelopment is not { } terms)continue;
            var names=new HashSet<string>(StringComparer.Ordinal){d.Symbol};
            foreach(var asset in new[]{terms.Contract.QuoteAsset,"USD",terms.Contract.MinimumCommissionAsset}.OfType<string>())
                if(input.Routes.TryGetValue(asset,out var route))foreach(var h in route)names.Add(h.Symbol);
            foreach(var name in names)
            {
                if(source.HasValuationPair(name,d.At))continue;
                bool closed=source.VerifiedClosedNow(name,d.At);
                long session=d.At/900_000L;
                if(closed&&markets[name].ScheduledClocks is { } clocks)
                {int i=Array.BinarySearch(clocks,d.At);i=i<0?~i:i;if(i>0)session=clocks[i-1];else closed=false;}
                var key=(name,closed?"CLOSED_PREFIX":"OPEN_INTERVAL",session);
                if(!targets.TryGetValue(key,out var set))targets.Add(key,set=new());set.Add(d.At);
            }
        }
        var groups=targets.OrderBy(x=>x.Key.Symbol,StringComparer.Ordinal).ThenBy(x=>x.Key.Session).Select(x=>
        {
            long through=x.Value.Max();
            return new RecoveryGroup(x.Key.Symbol,x.Key.Mode,x.Key.Session,
                x.Key.Mode=="CLOSED_PREFIX"?through-345600000L:x.Value.Min()-30_000L,through,x.Value.Order().ToArray());
        }).ToArray();
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study="OWNER_HELD_EQUITY_RECOVERY_1",
            SourceSha256=GeneralSha(bytes),DemandSha256=GeneralSha(File.ReadAllBytes(demandsPath)),
            DistinctSymbolClocks=demands.Length,ResolvedBefore=resolved,Groups=groups,Assessments=assessments,
            RegistrySha256=registryPath is null?null:GeneralSha(File.ReadAllBytes(registryPath)),
            Orders=0,CloudActivated=false,OriginalPoliciesReplayed=0},Json));
        return 0;
    }

    // Reprice original event facts only. No policy, signal, training or new fill.
    public static int RunFrozenHeldEquity(string sourcePath,string tapePath,string registryPath,
        string checkpointPath,string originalReport,string id,string output)
    {
        var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(sourcePath),Json)!;
        bool both=Environment.GetEnvironmentVariable("MXM_ECONOMIC_BOTH_COVERED_HELD_MARKS")=="1";
        var source=new EerEvidence(input){MarketTimeFx=true,ValuationTape=new(tapePath),HeldRegistry=LoadValuationRegistry(registryPath),
            AllowBothCoveredHeldMarks=both,AllowConditionalMarketTimeHeldMarks=both&&
                Environment.GetEnvironmentVariable("MXM_ECONOMIC_FROZEN_MARKET_TIME_PREFIX")=="1",
            AllowFrozenWallTimeFx=both&&Environment.GetEnvironmentVariable("MXM_ECONOMIC_FROZEN_WALL_TIME_FX")=="1"};
        var wrapper=JsonSerializer.Deserialize<FrozenWrapper>(File.ReadAllBytes(checkpointPath),NativeHistoricalCheckpointJson.Options)!;
        var core=JsonSerializer.Deserialize<FrozenCore>(wrapper.CoreCheckpoint,Json)!;
        using var original=JsonDocument.Parse(File.ReadAllBytes(originalReport));
        decimal stress=original.RootElement.GetProperty("Stress").GetDecimal();
        var book=original.RootElement.GetProperty("CommonBooks").EnumerateArray().Single(b=>b.GetProperty("Id").GetString()==id);
        var points=book.GetProperty("Details").GetProperty("EquityPath").EnumerateArray().ToDictionary(p=>p.GetProperty("At").GetInt64());
        using var savedSession=JsonDocument.Parse(core.Session);
        string sessionPayload=savedSession.RootElement.GetProperty("Payload").GetString()!;
        if(GeneralSha(System.Text.Encoding.UTF8.GetBytes(sessionPayload))!=savedSession.RootElement.GetProperty("Sha256").GetString())
            throw new InvalidDataException("FROZEN_EQUITY_SESSION_HASH");
        using var savedPayload=JsonDocument.Parse(sessionPayload);
        using var savedLedger=JsonDocument.Parse(savedPayload.RootElement.GetProperty("Ledger").GetString()!);
        long staleness=savedLedger.RootElement.GetProperty("MaximumStalenessMs").GetInt64();
        var ledger=new NativeFundedLedger(staleness);int eventIndex=0,unknownBefore=0,unknownAfter=0,recovered=0;
        decimal peak=300m,dd=0m,maxMargin=0m;int newlyMeasurable=0,aboveMargin=0;
        var changes=new List<object>();
        var residual=new List<object>();var markBases=new List<object>();
        foreach(var p in core.Curve)
        {
            while(eventIndex<core.Events.Length&&core.Events[eventIndex].At<=p.At)ledger.Apply(core.Events[eventIndex++]);
            var saved=points[p.At];var old=ledger.Summary(p.At);
            if(Math.Abs(old.CashEur-p.CashEur)>.00000001m||old.OpenPositions!=p.Held||old.PendingIntents!=p.Pending)
                throw new InvalidDataException("FROZEN_EQUITY_EVENT_CASH_POSITION_PARITY");
            decimal? ceiling=p.FundingCapital?.ConditionalUnmodeledDebitCeilingEur;
            decimal? before=p.FundingCapital?.ConditionalEquityEur;
            if(before is null)unknownBefore++;
            source.BeginHistoricalClock();
            var receipts=ledger.PositionSnapshot().Select(x=>x.Symbol).Distinct(StringComparer.Ordinal)
                .Select(name=>source.InspectHeldMark(name,p.At,stress,true)).ToArray();
            var marks=receipts.Select(r=>r.Quote).OfType<LedgerQuote>().ToArray();
            var current=ledger.InspectConditionalValuation(p.At,marks);
            decimal? equity=before??(current.LiquidationEquityEur-ceiling);
            if(equity is null)
            {
                unknownAfter++;
                if(both)residual.Add(new{p.At,FundingCeilingKnown=ceiling.HasValue,
                    Marks=receipts.Select(r=>new{r.Symbol,r.Status,r.RequiredAsset,r.OfficialRouteSymbols,r.BidAt,r.AskAt,r.EvidenceSha256,
                        Components=r.Quote is null?source.ValuationComponents(r.Symbol,p.At):null})});
            }
            else
            {
                peak=Math.Max(peak,equity.Value);dd=Math.Max(dd,1m-equity.Value/peak);
                if(current.UsedMarginEur is decimal margin&&equity>0m)
                {
                    decimal fraction=(margin+(p.FundingCapital?.PendingOpenMarginEur??0m))/equity.Value;
                    maxMargin=Math.Max(maxMargin,fraction);
                    if(before is null){newlyMeasurable++;if(fraction>.7m)aboveMargin++;}
                }
            }
            if(before is null&&equity is not null)
            {
                recovered++;changes.Add(new{p.At,EquityEur=equity,current.UsedMarginEur,p.Held,p.Pending});
                if(both)markBases.Add(new{p.At,Marks=receipts.Select(r=>new{r.Symbol,r.Status,r.BidAt,r.AskAt,r.EvidenceSha256})});
            }
        }
        while(eventIndex<core.Events.Length)ledger.Apply(core.Events[eventIndex++]);
        var expected=book.GetProperty("Result");var final=ledger.Summary();
        if(final.EventChainHash!=expected.GetProperty("EventChainHash").GetString()||
            Math.Abs(final.CashEur-expected.GetProperty("CashEur").GetDecimal())>.00000001m)
            throw new InvalidDataException("FROZEN_EQUITY_FINAL_CHAIN_PARITY");
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study="OWNER_HELD_EQUITY_RECOVERY_1",Id=id,
            stress,OriginalReportSha256=GeneralSha(File.ReadAllBytes(originalReport)),CheckpointSha256=GeneralSha(File.ReadAllBytes(checkpointPath)),
            RegistrySha256=GeneralSha(File.ReadAllBytes(registryPath)),OriginalEquityPoints=core.Curve.Length,
            UnknownBefore=unknownBefore,UnknownAfter=unknownAfter,RecoveredEquityPoints=recovered,
            NewlyMeasurableMarginPoints=newlyMeasurable,NewlyObservedMarginAbove70Percent=aboveMargin,
            MaximumMeasuredHeldPendingMarginFraction=maxMargin,SampledDrawdownWithRecoveredMarks=dd,
            final.CashEur,final.EventChainHash,NewAdmissions=0,AdmissionPolicyReevaluated=false,
            OriginalPoliciesReplayed=0,Orders=0,CloudActivated=false,ContinuousDrawdownCertified=false,Changes=changes},Json));
        if(both)File.WriteAllBytes(output+".residual.json",JsonSerializer.SerializeToUtf8Bytes(new{Id=id,stress,
            RegistrySha256=GeneralSha(File.ReadAllBytes(registryPath)),ConditionalBothLatestCoveredOnly=true,
            ExecutableLiquidityCertified=false,Orders=0,CloudActivated=false,UnknownAfter=unknownAfter,Residual=residual,
            RecoveredMarkBases=markBases},Json));
        return 0;
    }

    // Original terminal mark restatement: apply immutable recorded ledger facts
    // only, never execute a policy, create an order or synthesize a close.
    public static int RunFrozenHeldTerminal(string sourcePath,string tapePath,string registryPath,
        string checkpointPath,string originalReport,string id,string output)
    {
        string sourceSha=FactorialFileSha(sourcePath);
        using var original=JsonDocument.Parse(File.ReadAllBytes(originalReport));
        var report=original.RootElement;
        if(report.GetProperty("SourceSha256").GetString()!=sourceSha)
            throw new InvalidDataException("FROZEN_TERMINAL_SOURCE_HASH");
        var book=report.GetProperty("CommonBooks").EnumerateArray().Single(b=>b.GetProperty("Id").GetString()==id);
        var expected=book.GetProperty("Result");
        if(expected.GetProperty("AllTerminalNetEur").ValueKind!=JsonValueKind.Null||
            expected.GetProperty("OpenPositions").GetInt32()<=0)
            throw new InvalidDataException("FROZEN_TERMINAL_OPEN_BOOK_REQUIRED");
        decimal stress=report.GetProperty("Stress").GetDecimal();
        var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(sourcePath),Json)!;
        var source=new EerEvidence(input){MarketTimeFx=true,ValuationTape=new(tapePath),HeldRegistry=LoadValuationRegistry(registryPath)};
        var wrapper=JsonSerializer.Deserialize<FrozenWrapper>(File.ReadAllBytes(checkpointPath),NativeHistoricalCheckpointJson.Options)!;
        var core=JsonSerializer.Deserialize<FrozenCore>(wrapper.CoreCheckpoint,Json)!;
        using var savedSession=JsonDocument.Parse(core.Session);
        string sessionPayload=savedSession.RootElement.GetProperty("Payload").GetString()!;
        if(GeneralSha(System.Text.Encoding.UTF8.GetBytes(sessionPayload))!=savedSession.RootElement.GetProperty("Sha256").GetString())
            throw new InvalidDataException("FROZEN_TERMINAL_SESSION_HASH");
        using var savedPayload=JsonDocument.Parse(sessionPayload);
        string ledgerCheckpoint=savedPayload.RootElement.GetProperty("Ledger").GetString()!;
        using var savedLedger=JsonDocument.Parse(ledgerCheckpoint);
        var ledger=new NativeFundedLedger(savedLedger.RootElement.GetProperty("MaximumStalenessMs").GetInt64());
        var point=core.Curve.Last();
        var publicPoint=book.GetProperty("Details").GetProperty("EquityPath").EnumerateArray().Last();
        decimal? originalEquity=point.FundingCapital?.ConditionalEquityEur;
        decimal? publicEquity=publicPoint.GetProperty("EquityEur").ValueKind==JsonValueKind.Null
            ?null:publicPoint.GetProperty("EquityEur").GetDecimal();
        if(publicPoint.GetProperty("At").GetInt64()!=point.At||
            publicPoint.GetProperty("CashEur").GetDecimal()!=point.CashEur||
            publicPoint.GetProperty("Held").GetInt32()!=point.Held||
            publicPoint.GetProperty("Pending").GetInt32()!=point.Pending||publicEquity!=originalEquity)
            throw new InvalidDataException("FROZEN_TERMINAL_PUBLIC_CURVE_PARITY");
        if(core.Events.Any(e=>e.At>point.At))
            throw new InvalidDataException("FROZEN_TERMINAL_EVENTS_AFTER_CURVE");
        foreach(var fact in core.Events)ledger.Apply(fact);
        var before=ledger.Summary(point.At);
        var restored=NativeFundedLedger.Restore(ledgerCheckpoint).Summary();
        if(before.EventChainHash!=expected.GetProperty("EventChainHash").GetString()||
            before.EventChainHash!=restored.EventChainHash||before.CashEur!=restored.CashEur||
            Math.Abs(before.CashEur-expected.GetProperty("CashEur").GetDecimal())>.00000001m||
            Math.Abs(before.CashEur-point.CashEur)>.00000001m||
            before.OpenPositions!=point.Held||before.OpenPositions!=expected.GetProperty("OpenPositions").GetInt32()||
            before.PendingIntents!=point.Pending)
            throw new InvalidDataException("FROZEN_TERMINAL_CASH_POSITION_CHAIN_PARITY");
        string unchanged=ledger.Checkpoint();
        source.BeginHistoricalClock();
        var assessments=ledger.PositionSnapshot().Select(x=>x.Symbol).Distinct(StringComparer.Ordinal)
            .Select(name=>source.InspectHeldMark(name,point.At,stress,true)).ToArray();
        var marks=assessments.Select(x=>x.Quote).OfType<LedgerQuote>().ToArray();
        var positions=ledger.InspectConditionalPositions(point.At,marks);
        var current=ledger.InspectConditionalValuation(point.At,marks);
        if(ledger.Checkpoint()!=unchanged||positions.Length!=before.OpenPositions||
            (positions.All(x=>x.FloatingAfterExitCostsEur.HasValue)&&
             current.LiquidationEquityEur!=before.CashEur+positions.Sum(x=>x.FloatingAfterExitCostsEur!.Value)))
            throw new InvalidDataException("FROZEN_TERMINAL_VALUE_CONSERVATION");
        decimal? ceiling=point.FundingCapital?.ConditionalUnmodeledDebitCeilingEur;
        decimal? conditional=current.LiquidationEquityEur-ceiling;
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new
        {
            Study="OWNER_FROZEN_PATH_TERMINAL_MONETARY_1",Id=id,Stress=stress,point.At,
            SourceSha256=sourceSha,RegistrySha256=FactorialFileSha(registryPath),
            OriginalReportSha256=FactorialFileSha(originalReport),CheckpointSha256=FactorialFileSha(checkpointPath),
            before.CashEur,before.EventChainHash,before.OpenPositions,before.PendingIntents,
            OriginalConditionalEquityEur=originalEquity,RestatedLiquidationEquityEur=current.LiquidationEquityEur,
            FundingDebitCeilingEur=ceiling,RestatedConditionalEquityEur=conditional,
            RecoveredConditionalEquityEur=originalEquity is null?conditional:null,
            OriginalTerminalNetEur=(decimal?)null,TerminalNetRestated=false,
            KnownPositionValues=positions.Count(x=>x.FloatingAfterExitCostsEur.HasValue),
            Positions=positions,Assessments=assessments,OriginalLedgerUnchanged=true,NewAdmissions=0,
            OriginalPoliciesReplayed=0,Orders=0,CloudActivated=false,IndependentConfirmationCertified=false
        },Json));
        return 0;
    }
}
