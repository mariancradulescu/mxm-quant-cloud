using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Mxm.Core;

// The payload is serialized at the decision, before an outcome exists. Keeping
// immutable JSON also protects it from later mutation of context/payoff arrays.
public enum NativePredictiveTarget
{
    EndpointDirectionAmplitude,PathDistribution,FavorableExcursion,AdverseExcursion,
    GeometryConditionalPrice,WholeEpisodeMoney,RemainingPolicyMoney,RemainingConditionalPrice,CounterfactualAlternative
}

public sealed record NativeOriginalPrediction(string Method,string Target,
    decimal? GrossEur,decimal? NetEur,decimal? PositiveNetProbability,
    decimal? GrossLowerEur,decimal? NetLowerEur,long? LatestEligibleObservationAt,
    long? HorizonMs,string? OriginalPayoffJson)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? UncertaintyEur { get; init; }
    public static string TargetOf(NativeEurPayoff p,bool requireExplicitTarget=false)
    {
        if(p.ExplicitTarget is { } target)return target switch
        {
            NativePredictiveTarget.WholeEpisodeMoney=>"WHOLE_EPISODE",
            NativePredictiveTarget.GeometryConditionalPrice=>"PRICE_PROXY",
            NativePredictiveTarget.RemainingPolicyMoney=>NativeOriginalManagementLearning.Target,
            NativePredictiveTarget.RemainingConditionalPrice=>"REMAINING_VS_LIQUIDATE_NOW",
            NativePredictiveTarget.EndpointDirectionAmplitude=>"ENDPOINT_DIRECTION_AMPLITUDE",
            NativePredictiveTarget.PathDistribution=>"PATH_DISTRIBUTION",
            NativePredictiveTarget.FavorableExcursion=>"FAVORABLE_EXCURSION",
            NativePredictiveTarget.AdverseExcursion=>"ADVERSE_EXCURSION",
            NativePredictiveTarget.CounterfactualAlternative=>"COUNTERFACTUAL_ALTERNATIVE",
            _=>"UNKNOWN_TARGET"
        };
        // Old receipts retain their original semantics. New component epoch
        // must never infer a whole-episode target from a mechanism name.
        if(requireExplicitTarget)return "UNKNOWN_TARGET";
        string cohort=p.Cohort??"";
        return cohort.StartsWith("CAUSAL_FAMILY_BARRIER_PRICE_PROXY_",StringComparison.Ordinal)||
            cohort.StartsWith("CAUSAL_ASYMMETRIC_BARRIER_PRICE_PROXY_",StringComparison.Ordinal)||
            cohort.StartsWith("V33_CAUSAL_ACTIVITY_",StringComparison.Ordinal)||
            cohort.StartsWith("PAV1_CAUSAL_",StringComparison.Ordinal)||
            cohort.StartsWith("PAV1_LOCAL_ADJACENT_",StringComparison.Ordinal)||
            cohort.StartsWith("PAV1_PRICE_PROXY_COLD_START_",StringComparison.Ordinal)||
            cohort.StartsWith("REALIZABLE_SURFACE_",StringComparison.Ordinal)||
            cohort.StartsWith("HELD_INCREMENTAL_CONDITIONAL_PRICE_ONLY_",StringComparison.Ordinal)
            ?"PRICE_PROXY":"WHOLE_EPISODE";
    }
    public static NativeOriginalPrediction? From(NativeEurPayoff? p,string? target=null,bool requireExplicitTarget=false)
        =>p is null?null:new(p.Cohort??"ENGINE_PAYOFF",target??TargetOf(p,requireExplicitTarget),p.GrossMeanEur,p.NetMeanEur,
            p.ObservedPositiveNetFraction,p.GrossLowerEur,p.NetLowerEur,
            p.LatestEligibleObservationAt,null,JsonSerializer.Serialize(p));
}
public sealed record NativeOriginalDecision(string BookDomain,string OpportunityKey,string? EpisodeId,
    long At,string Symbol,string Family,int Side,string Stage,string Decision,decimal Units,
    decimal RiskEur,decimal? KnownExecutionCostEur,decimal? FundingCeilingEur,
    decimal? GeometricRewardEur,string InformationHash,long? SourceClosedAt,
    NativeOriginalPrediction? Prediction,NativeEurDecisionContext? Context,
    string ForecastOrigin="ENGINE_ORIGINAL")
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeOriginalPrediction[]? ContributingPredictions { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeOriginalDecisionCapital? Capital { get; init; }
    public string RiskBasis { get; init; }="STAGE_RESERVED";
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? LedgerEventChainSha256 { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeOriginalManagementBasis? ManagementBasis { get; init; }
}
public sealed record NativeOriginalDecisionCapital(decimal? EquityEur,decimal? HeldMarginEur,decimal? PendingMarginEur);
public sealed record NativeOriginalDecisionReceipt(long Sequence,string PreviousHash,string PayloadJson,string Hash);
public sealed record NativeOriginalFundedOutcome(string BookDomain,string EpisodeId,string Symbol,string Family,
    int Side,long FillAt,long ClosedAt,long AvailableAt,decimal FilledUnits,decimal FillRiskEur,
    decimal GrossEur,decimal? NetEur,bool Complete,string EvidenceJson)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? GrossAvailableAt {get;init;}
}
public sealed record NativeOriginalDecisionError(long DecisionSequence,string ReceiptHash,string BookDomain,
    string EpisodeId,string Symbol,string Family,int Side,string Stage,long At,long AvailableAt,string Status,
    decimal? GrossErrorEur,decimal? NetErrorEur,decimal? ProbabilityError,decimal? Brier,decimal RiskEur)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeOriginalErrorDecomposition? Decomposition { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? GrossAvailableAt {get;init;}
}
public sealed record NativeOriginalErrorDecomposition(decimal? RawGrossEur,decimal? RawNetEur,decimal? RawProbability,
    decimal? AppliedGrossShiftEur,decimal? AppliedNetShiftEur,decimal? AppliedProbabilityShift,
    decimal? RawGrossErrorEur,decimal? RawNetErrorEur,decimal? RawProbabilityError,decimal? RawBrier);

public sealed class NativeOriginalDecisionMemory
{
    readonly NativeLosslessResearchTrace<NativeOriginalDecisionReceipt> rows=new();
    readonly Dictionary<(string Book,string Episode),List<NativeOriginalDecisionReceipt>> episodes=new();
    string tail="";
    long lastAt=-1;
    public bool IsCompacted { get; private set; }
    internal sealed record Archive(string Version,NativeLosslessResearchTrace<NativeOriginalDecisionReceipt>.Snapshot Trace,
        long LastAt,string TailHash);
    public void EnableCompaction()
    {
        rows.EnableCompaction();IsCompacted=true;
        foreach(var key in episodes.Keys.ToArray())
        {
            episodes[key].RemoveAll(r=>Read(r).Stage=="MANAGEMENT");
            if(episodes[key].Count==0)episodes.Remove(key);
        }
    }
    public void ReleaseEpisode(string book,string episode)=>episodes.Remove((book,episode));
    public object Footprint()=>new {Rows=rows.Count,ResidentTail=rows.ResidentTailCount,Chunks=rows.CompressedChunkCount,
        rows.CompressedBytes,ActiveEpisodes=episodes.Count,ActiveReceipts=episodes.Values.Sum(x=>x.Count),IsCompacted,LastAt=lastAt,TailHash=tail};
    public IEnumerable<NativeOriginalDecisionReceipt> ReadAll()=>rows;
    internal Archive? CaptureArchive()=>!IsCompacted?null:new("ORIGINAL_MEMORY_ARCHIVE_V2",rows.SaveCompressed()!,lastAt,tail);
    public string? CompressedArchive()=>!IsCompacted?null:JsonSerializer.Serialize(CaptureArchive());
    public static NativeOriginalDecisionMemory RestoreArchive(string json,long through,string book,IEnumerable<string> activeIds)
    {
        var archive=JsonSerializer.Deserialize<Archive>(json)??throw new ArgumentException("ORIGINAL_ARCHIVE_REQUIRED");
        return RestoreArchive(archive,through,book,activeIds);
    }
    internal static NativeOriginalDecisionMemory RestoreArchive(Archive archive,long through,string book,IEnumerable<string> activeIds)
    {
        if(archive.Version!="ORIGINAL_MEMORY_ARCHIVE_V2")throw new ArgumentException("ORIGINAL_ARCHIVE_VERSION");
        var memory=new NativeOriginalDecisionMemory();memory.rows.RestoreCompressed(archive.Trace);memory.IsCompacted=true;
        var active=activeIds.ToHashSet(StringComparer.Ordinal);long count=0;
        foreach(var r in memory.rows)
        {
            var d=Read(r);
            if(r.Sequence!=++count||r.PreviousHash!=memory.tail||d.At<memory.lastAt||d.At>through||d.BookDomain!=book)
                throw new ArgumentException("ORIGINAL_ARCHIVE_CHAIN_OR_DOMAIN");
            memory.tail=r.Hash;memory.lastAt=d.At;
            // Historical admission/fill receipts are held only while the Core
            // reconstructs its learner from reconciled financial episodes.
            // Closed management/WAIT payloads stay solely in the lossless archive.
            if(d.EpisodeId is { } id&&(active.Contains(id)||d.Stage is "ADMISSION" or "FILL"))memory.Index(r,d);
            if(d.EpisodeId is { } unfilled&&d.Stage=="FILL"&&d.Decision.StartsWith("WAIT/",StringComparison.Ordinal))
                memory.ReleaseEpisode(book,unfilled);
        }
        if(count!=archive.Trace.Count||memory.tail!=archive.TailHash||memory.lastAt!=archive.LastAt)
            throw new ArgumentException("ORIGINAL_ARCHIVE_TAIL");
        return memory;
    }
    public NativeOriginalDecisionReceipt[] Snapshot()=>rows.ToArray();
    public NativeOriginalDecisionReceipt[] ForEpisode(string book,string episode)
        =>episodes.TryGetValue((book,episode),out var found)?found.ToArray():Array.Empty<NativeOriginalDecisionReceipt>();
    void Index(NativeOriginalDecisionReceipt r,NativeOriginalDecision d)
    {
        if(d.EpisodeId is null||IsCompacted&&d.Stage=="MANAGEMENT")return;
        var key=(d.BookDomain,d.EpisodeId);
        if(!episodes.TryGetValue(key,out var found))episodes.Add(key,found=new());
        found.Add(r);
    }
    static string Hash(long sequence,string previous,string payload)
        =>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sequence+"\n"+previous+"\n"+payload))).ToLowerInvariant();
    static void Validate(NativeOriginalDecision d)
    {
        if(string.IsNullOrWhiteSpace(d.BookDomain)||string.IsNullOrWhiteSpace(d.OpportunityKey)||
           string.IsNullOrWhiteSpace(d.Symbol)||string.IsNullOrWhiteSpace(d.Family)||d.Side is not (-1 or 1)||
           d.Stage is not ("ADMISSION" or "FILL" or "MANAGEMENT")||string.IsNullOrWhiteSpace(d.Decision)||
           d.At<0||d.Units<=0m||d.RiskEur<0m||d.KnownExecutionCostEur<0m||d.FundingCeilingEur<0m||
           d.InformationHash.Length!=64||d.InformationHash.Any(c=>!Uri.IsHexDigit(c))||
           d.SourceClosedAt>=d.At||d.ForecastOrigin!="ENGINE_ORIGINAL"||
           d.Prediction is {LatestEligibleObservationAt:long fitted}&&fitted>=d.At||
           d.Prediction?.PositiveNetProbability is <0m or >1m)
            throw new ArgumentException("ORIGINAL_DECISION_IDENTITY_OR_CAUSALITY");
        if(d.ContributingPredictions?.Any(p=>p.LatestEligibleObservationAt>=d.At||p.PositiveNetProbability is <0m or >1m)==true)
            throw new ArgumentException("ORIGINAL_DECISION_COMPONENT_CAUSALITY");
        if(d.LedgerEventChainSha256 is { } ledger&&(ledger.Length!=64||ledger.Any(c=>!Uri.IsHexDigit(c))))
            throw new ArgumentException("ORIGINAL_DECISION_LEDGER_PREFIX");
    }
    public NativeOriginalDecisionReceipt Append(NativeOriginalDecision decision)
    {
        Validate(decision);
        if(lastAt>decision.At)throw new ArgumentException("ORIGINAL_DECISION_CLOCK_ORDER");
        string payload=JsonSerializer.Serialize(decision);
        var r=new NativeOriginalDecisionReceipt(rows.Count+1L,tail,payload,Hash(rows.Count+1L,tail,payload));
        rows.Add(r);Index(r,decision);tail=r.Hash;lastAt=decision.At;return r;
    }
    public static NativeOriginalDecision Read(NativeOriginalDecisionReceipt receipt)
    {
        if(receipt.Sequence<=0||receipt.Hash!=Hash(receipt.Sequence,receipt.PreviousHash,receipt.PayloadJson))
            throw new ArgumentException("ORIGINAL_DECISION_RECEIPT_HASH");
        var d=JsonSerializer.Deserialize<NativeOriginalDecision>(receipt.PayloadJson)
            ??throw new ArgumentException("ORIGINAL_DECISION_PAYLOAD");
        Validate(d);return d;
    }
    public static NativeOriginalDecisionMemory Restore(IEnumerable<NativeOriginalDecisionReceipt> receipts,long through)
    {
        var memory=new NativeOriginalDecisionMemory();long last=-1;
        foreach(var r in receipts)
        {
            var d=Read(r);
            if(r.Sequence!=memory.rows.Count+1L||r.PreviousHash!=memory.tail||d.At<last||d.At>through)
                throw new ArgumentException("ORIGINAL_DECISION_CHECKPOINT_CHAIN");
            memory.rows.Add(r);memory.Index(r,d);memory.tail=r.Hash;memory.lastAt=d.At;last=d.At;
        }
        return memory;
    }
    public static NativeOriginalDecisionError Score(NativeOriginalDecisionReceipt receipt,NativeOriginalFundedOutcome o,bool independentComponents=false)
    {
        var d=Read(receipt);
        if(d.BookDomain!=o.BookDomain||d.EpisodeId!=o.EpisodeId||d.Symbol!=o.Symbol||d.Family!=o.Family||d.Side!=o.Side||
           o.FillAt>d.At&&d.Stage!="ADMISSION"||o.FillAt>o.ClosedAt||o.ClosedAt>o.AvailableAt||d.At>o.ClosedAt||
           o.FilledUnits<=0m||o.FillRiskEur<=0m||
           o.GrossAvailableAt is long grossAt&&(grossAt<o.ClosedAt||grossAt>o.AvailableAt))
            throw new ArgumentException("ORIGINAL_DECISION_OUTCOME_BINDING");
        string status=!o.Complete||!independentComponents&&o.NetEur is null?"INCOMPLETE_OUTCOME":
            d.Stage=="MANAGEMENT"?"REMAINING_OUTCOME_NOT_RECONCILED":
            d.Stage=="FILL"&&d.Decision!="FILLED"?"UNEXECUTED_INTENT":
            d.Stage=="ADMISSION"&&d.Decision is not ("LONG_PENDING" or "SHORT_PENDING")?"UNFINANCED_ACTION":
            d.Stage=="ADMISSION"&&d.At>=o.FillAt?"ADMISSION_FILL_CLOCK_MISMATCH":
            d.Stage=="FILL"&&d.At!=o.FillAt?"FILL_CLOCK_MISMATCH":
            d.Units!=o.FilledUnits?"RESIZED_VOLUME_NOT_DIRECTLY_COMPARABLE":
            d.Stage=="FILL"&&d.RiskEur!=o.FillRiskEur?"FILL_RISK_MISMATCH":
            d.Prediction is null?"ORIGINAL_FORECAST_NOT_PRODUCED":
            d.Prediction.Target!="WHOLE_EPISODE"?"FORECAST_TARGET_MISMATCH":"RECONCILED";
        var p=d.Prediction;bool scored=status=="RECONCILED";
        decimal? positive=o.NetEur.HasValue?(o.NetEur>0m?1m:0m):null;
        decimal? error=scored&&p?.PositiveNetProbability is decimal probability?positive-probability:null;
        // The raw values were captured by the ORIGINAL decision in its payoff
        // evidence, not refitted from today's estimator or reconstructed labels.
        var feedback=scored&&p?.OriginalPayoffJson is { } json?JsonSerializer.Deserialize<NativeEurPayoff>(json)?.OriginalFeedback:null;
        decimal? rg=feedback?.RawGrossEur??p?.GrossEur,rn=feedback?.RawNetEur??p?.NetEur,rp=feedback?.RawProbability??p?.PositiveNetProbability;
        decimal? pe=scored?positive-rp:null;
        return new(receipt.Sequence,receipt.Hash,d.BookDomain,o.EpisodeId,d.Symbol,d.Family,d.Side,d.Stage,d.At,o.AvailableAt,
            status,scored&&p?.GrossEur is decimal gross?o.GrossEur-gross:null,
            scored&&p?.NetEur is decimal net?o.NetEur-net:null,error,error*error,d.RiskEur)
            {GrossAvailableAt=independentComponents?o.GrossAvailableAt??o.AvailableAt:null,
             Decomposition=scored?new(rg,rn,rp,p?.GrossEur-rg,p?.NetEur-rn,p?.PositiveNetProbability-rp,
                o.GrossEur-rg,o.NetEur-rn,pe,pe*pe):null};
    }
}
