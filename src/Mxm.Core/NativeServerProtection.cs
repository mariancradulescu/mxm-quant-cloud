using System.Text.Json;
namespace Mxm.Core;

// Values are read from native broker entities. Relative targets are pip distances;
// absolute targets are prices. Neither is silently converted into the other.
public sealed record NativeProtectionTake(decimal? Units,decimal Level,bool Relative);
public sealed record NativeProtectionBreakEven(decimal TriggerPips,decimal OffsetPips);
public sealed record NativeServerProtection(string Kind,string Id,string Symbol,int Side,decimal Units,long At,
    decimal? StopLoss,bool Trailing,NativeProtectionBreakEven? BreakEven,string? StopTrigger,
    NativeProtectionTake[] Takes,long? Expiration,string? OrderType,string? ProtectionType,
    decimal? StopLimitRangePips,string? OrderTrigger,bool Complete);
public sealed record NativeProtectionPlan(string Id,long ComputedAt,NativeServerProtection Expected);
public sealed record NativeProtectionSubmission(string PlanId,long SentAt,bool? Accepted,string? Error);
public sealed record NativeProtectionReconciliation(string PlanId,string Status,bool Calculated,bool Requested,
    bool? RequestAccepted,bool NativeReadbackMatched,string[] Differences,bool MayRepeatRequest=false,
    bool OrdersEnabled=false);

public static class NativeServerProtections
{
    static string Takes(NativeProtectionTake[] levels)=>JsonSerializer.Serialize(levels);
    public static bool Valid(NativeProtectionPlan p)
    {
        var e=p.Expected;
        return !string.IsNullOrWhiteSpace(p.Id)&&p.ComputedAt>0&&(e.Kind is "POSITION" or "PENDING")&&
            !string.IsNullOrWhiteSpace(e.Id)&&!string.IsNullOrWhiteSpace(e.Symbol)&&(e.Side is -1 or 1)&&
            e.Units>0&&e.Takes.Length<=5&&e.Takes.All(x=>x.Level>0&&(x.Units is null or >0))&&
            (e.Takes.Length==0||(e.Takes.Count(x=>x.Units is null)==1&&e.Takes[^1].Units is null))&&
            e.Takes.Where(x=>x.Units.HasValue).Sum(x=>x.Units!.Value)<e.Units&&
            (e.BreakEven is null||e.BreakEven.TriggerPips>10m)&&
            (!e.Trailing||e.StopLoss.HasValue)&&(e.StopLoss is null or >0);
    }
    public static NativeProtectionReconciliation Reconcile(NativeProtectionPlan plan,
        NativeProtectionSubmission? sent,NativeServerProtection? observed)
    {
        if(!Valid(plan))return new(plan.Id,"INVALID_CALCULATED_PLAN",false,sent is not null,
            sent?.Accepted,false,new[]{"PLAN_INVALID"});
        bool request=sent is not null&&sent.PlanId==plan.Id&&sent.SentAt>=plan.ComputedAt;
        var differences=new List<string>();
        if(observed is null)differences.Add("ENTITY_NOT_OBSERVED_RECONCILE_DEALS_AND_ORDERS");
        else
        {
            var e=plan.Expected;var a=observed;
            if(!a.Complete)differences.Add("READBACK_INCOMPLETE");
            if(a.At<(request?sent!.SentAt:plan.ComputedAt))differences.Add("READBACK_PRECEDES_PLAN_OR_REQUEST");
            if((a.Kind,a.Id,a.Symbol,a.Side)!=(e.Kind,e.Id,e.Symbol,e.Side))differences.Add("IDENTITY");
            if(a.Units!=e.Units)differences.Add("VOLUME_CHANGED_REPLAN_PARTIAL_FILL_OR_REDUCTION");
            if(a.StopLoss!=e.StopLoss)differences.Add("STOP_LOSS");
            if(a.Trailing!=e.Trailing)differences.Add("TRAILING");
            if(a.BreakEven!=e.BreakEven)differences.Add("BREAK_EVEN");
            if(a.StopTrigger!=e.StopTrigger)differences.Add("STOP_TRIGGER");
            if(Takes(a.Takes)!=Takes(e.Takes))differences.Add("MULTIPLE_TAKE_PROFIT");
            if(a.Expiration!=e.Expiration)differences.Add("EXPIRATION");
            if((a.OrderType,a.ProtectionType,a.StopLimitRangePips,a.OrderTrigger)!=
               (e.OrderType,e.ProtectionType,e.StopLimitRangePips,e.OrderTrigger))differences.Add("ORDER_EXECUTION_CONDITIONS");
        }
        bool matched=differences.Count==0;
        string status=matched?"NATIVE_READBACK_MATCHED_NO_EXECUTION_OR_FUTURE_PRICE_GUARANTEE":
            request&&sent!.Accepted==false?"REJECTED_OR_CHANGED_REQUIRES_FRESH_RECONCILIATION":
            request&&sent!.Accepted is null?"RESPONSE_UNKNOWN_RECONCILE_BEFORE_ANY_RETRY":
            request&&sent!.Accepted==true?"ACCEPTED_REQUEST_PLAN_NOT_CONFIRMED":"CALCULATED_ONLY";
        return new(plan.Id,status,true,request,request?sent!.Accepted:null,matched,differences.ToArray());
    }
    public static string PendingCompatibility(bool requiresAdaptivePrefillRevalidation,string mechanism)
        =>mechanism=="INTERNAL_RECONSTRUCTIBLE_INTENT"?"REBUILD_REEVALUATE_AND_RECONCILE_BEFORE_TRANSMISSION":
          requiresAdaptivePrefillRevalidation?"SERVER_PENDING_CANNOT_PROVIDE_ADAPTIVE_PREFILL_VETO":
          "SERVER_CONDITIONS_REQUIRE_SEPARATE_ECONOMIC_AND_OWNER_QUALIFICATION";
}

public sealed record NativeInterruptionExposure(string Kind,string Id,string Symbol,int Side,decimal Units,
    decimal? StopLoss,decimal? EstimatedMarginEur);
public sealed record NativeInterruptionInventory(int Held,int Pending,decimal CurrentEquityEur,
    decimal? JointHeldPendingMarginEstimateEur,string[] Unprotected,string[] PendingWithoutExpiry,
    string[] Requirements,string Decision,bool DrawdownGuaranteed=false,bool OrdersEnabled=false)
{
    public string[] UnboundProtectionReadbacks {get;init;}=Array.Empty<string>();
}
public static class NativeInterruptionRisk
{
    public static NativeInterruptionInventory Assess(NativeRecoverySnapshot s)
    {
        var p=s.ServerProtections;
        var review=new List<string>();var active=new HashSet<(string Kind,string Id)>();
        NativeServerProtection? Bound(string kind,string id,string symbol,int side,decimal units,long born,decimal? stop)
        {
            active.Add((kind,id));
            var matches=p.Where(a=>a.Kind==kind&&a.Id==id).ToArray();
            if(matches.Length==1&&matches[0] is { } a&&a.Complete&&a.At>=born&&a.At>0&&a.At<=s.At&&
                a.Symbol==symbol&&a.Side==side&&a.Units==units&&a.StopLoss==stop&&
                a.StopLoss is not <=0m&&(!a.Trailing||a.StopLoss.HasValue)&&
                (kind!="PENDING"||a.Expiration is null||a.Expiration>s.At))return a;
            review.Add(kind+"/"+id);return null;
        }
        var unprotected=s.Positions.Where(x=>x.StopLoss is null or <=0m).Select(x=>"POSITION/"+x.Id)
            .Concat(s.Pending.Where(x=>x.StopLoss is null or <=0m).Select(x=>"PENDING/"+x.Id)).ToArray();
        foreach(var x in s.Positions)Bound("POSITION",x.Id,x.Symbol,x.Side,x.Units,x.EntryAt,x.StopLoss);
        var noExpiry=s.Pending.Where(x=>Bound("PENDING",x.Id,x.Symbol,x.Side,x.Units,x.SubmittedAt,x.StopLoss)?.Expiration is null)
            .Select(x=>x.Id).ToArray();
        review.AddRange(p.Where(a=>!active.Contains((a.Kind,a.Id))).Select(a=>"ORPHAN/"+a.Kind+"/"+a.Id));
        decimal? margin=s.Pending.All(x=>x.EstimatedMarginEur is >=0)
            ?s.MarginEur+s.Pending.Sum(x=>x.EstimatedMarginEur!.Value):null;
        return new(s.Positions.Length,s.Pending.Length,s.EquityEur,margin,unprotected,noExpiry,new[]{
            "CURRENT_ACCOUNT_EQUITY_IS_NOT_A_LIFETIME_FLOATING_PEAK",
            "JOINT_MARGIN_ESTIMATE_IS_NOT_FUTURE_GAP_MARGIN_OR_CORRELATION_PROOF",
            "STOP_LOSS_IS_NOT_A_GUARANTEED_EXIT_PRICE",
            "PENDING_FILL_NOTIFICATION_IS_NOT_A_PREFILL_VETO",
            "NO_ONSTOP_COMPLETION_OR_AUTOMATIC_POSITION_CLOSE_ASSUMED"},
            s.Pending.Length>0?"PENDING_OFFLINE_FILL_EXPOSURE_REQUIRES_REVALIDATION_DESIGN":
            unprotected.Length>0?"UNPROTECTED_HELD_EXPOSURE_REQUIRES_ECONOMIC_REVIEW":
            review.Count>0?"SERVER_PROTECTION_READBACK_REVIEW_REQUIRED":
            "OBSERVE_NATIVE_PROTECTIONS_RECONCILE_ON_RESTART")
            {UnboundProtectionReadbacks=review.Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal).ToArray()};
    }
}
