namespace Mxm.Core;

// Stateless current-exposure reconciliation. This is a positively witnessed
// volume/identity check, not an attestation of complete lifetime history,
// original strategy intents, executable stop prices or a permission to trade.
public sealed record NativeRestartHeldEvidence(string Id,string Symbol,int Side,decimal ObservedUnits,
    decimal OpeningUnits,decimal ClosingUnits,decimal? ReconstructedUnits,string Status);
public sealed record NativeRestartPendingEvidence(string Id,string Symbol,int Side,decimal ObservedUnits,
    decimal WitnessedOpeningUnits,decimal? HistoricalRequestedUnits,string Status);
public sealed record NativeRestartExposureReport(string Status,NativeRestartHeldEvidence[] Held,
    NativeRestartPendingEvidence[] Pending,string[] AmbiguousRequestIdentities,decimal? JointMarginEstimateEur,
    bool CurrentEquityAndFreeMarginIdentity,bool AllHeldVolumeArithmeticMatched,bool AllPendingIdentityObserved,
    bool LifetimeHistoryCertified=false,bool GlobalDrawdownCertified=false,bool OrdersEnabled=false,bool MayRepeatRequest=false);

public static class NativeRestartExposureReconciliation
{
    static bool LabelIdentity(string s)=>s.Length==68&&s.StartsWith("MXM/",StringComparison.Ordinal)&&s[4..].All(Uri.IsHexDigit);
    public static NativeRestartExposureReport Assess(NativeAcquiredRecovery acquired)
    {
        var s=acquired.Snapshot;
        if(s is null||!acquired.CurrentInventoryStable)
            return new("RETRY_NATIVE_SOURCE",Array.Empty<NativeRestartHeldEvidence>(),Array.Empty<NativeRestartPendingEvidence>(),
                Array.Empty<string>(),null,false,false,false);
        var held=new List<NativeRestartHeldEvidence>();var pending=new List<NativeRestartPendingEvidence>();
        foreach(var p in s.Positions.OrderBy(x=>x.Id,StringComparer.Ordinal))
        {
            var deals=s.Deals.Where(x=>x.PositionId==p.Id).OrderBy(x=>x.At).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
            var opening=deals.Where(x=>x.Impact=="Opening").ToArray();
            var closing=deals.Where(x=>x.Impact=="Closing").ToArray();
            decimal op=opening.Sum(x=>x.Units),cl=closing.Sum(x=>x.Units);
            bool valid=deals.All(x=>x.Symbol==p.Symbol&&x.At>=p.EntryAt&&x.At<=s.At&&x.Units>0m&&x.Price is >0m&&
                (x.Impact=="Opening"&&x.Side==p.Side||x.Impact=="Closing"&&x.Side==-p.Side));
            // Same timestamp partial deals have no proved order. Only check
            // net cumulative units at each distinct completed timestamp.
            decimal running=0m;bool nonnegative=true;
            foreach(var group in deals.GroupBy(x=>x.At))
            {
                running+=group.Sum(x=>x.Impact=="Opening"?x.Units:x.Impact=="Closing"?-x.Units:0m);
                if(running<0m)nonnegative=false;
            }
            string status=!valid||!nonnegative?"CONTRADICTORY_OR_UNSUPPORTED_DEAL_FACT":
                opening.Length==0?"OPENING_HISTORY_UNPROVEN":
                op-cl!=p.Units?"REMAINING_VOLUME_NOT_RECONCILED":"OBSERVED_DEAL_VOLUME_MATCHED_HISTORY_COMPLETENESS_UNPROVEN";
            held.Add(new(p.Id,p.Symbol,p.Side,p.Units,op,cl,valid&&nonnegative&&opening.Length>0?op-cl:null,status));
        }
        foreach(var p in s.Pending.OrderBy(x=>x.Id,StringComparer.Ordinal))
        {
            var orders=s.Orders.Where(x=>x.Id==p.Id).ToArray();
            var deals=s.Deals.Where(x=>x.OrderId==p.Id).ToArray();
            bool valid=orders.Length<=1&&orders.All(x=>x.Symbol==p.Symbol&&x.Side==p.Side&&x.Label==p.Label&&
                x.SubmittedAt==p.SubmittedAt&&x.Requested>0m&&x.Filled is null or >=0m)
                &&deals.All(x=>x.Symbol==p.Symbol&&x.Side==p.Side&&x.Impact=="Opening"&&x.Units>0m&&x.Price is >0m&&
                    x.At>=p.SubmittedAt&&x.At<=s.At);
            var order=orders.Length==1?orders[0]:null;decimal filled=deals.Sum(x=>x.Units);
            // Do not assume the API's current pending volume denotes an
            // original request or residual without separate native evidence.
            bool terminal=order is not null&&(order.Status.Equals("Filled",StringComparison.OrdinalIgnoreCase)||
                order.Status.Equals("Cancelled",StringComparison.OrdinalIgnoreCase)||order.Status.Equals("Expired",StringComparison.OrdinalIgnoreCase)||
                order.Status.Equals("Rejected",StringComparison.OrdinalIgnoreCase));
            string status=!valid||terminal||order is not null&&(filled>order.Requested||order.Filled.HasValue&&order.Filled.Value!=filled)
                ?"CONTRADICTORY_OR_INCOMPLETE_PENDING_LINK":
                "ACTIVE_SERVER_PENDING_OBSERVED_NO_PREFILL_VETO_OR_RESUBMISSION";
            pending.Add(new(p.Id,p.Symbol,p.Side,p.Units,filled,order?.Requested,status));
        }
        var labels=s.Positions.Select(x=>x.Label).Concat(s.Pending.Select(x=>x.Label))
            .Concat(s.Orders.Select(x=>x.Label)).Concat(s.Deals.Select(x=>x.Label)).Where(LabelIdentity).Distinct(StringComparer.Ordinal);
        var ambiguous=labels.Where(x=>{
            var observed=NativeRecoveryOrderIdentity.Resolve(acquired,x);
            // Multiple *opening* orders for one creation request are ambiguous.
            // Closing orders are deliberately not counted as duplicate openings.
            var ids=s.Pending.Where(p=>p.Label==x).Select(p=>p.Id)
                .Concat(s.Deals.Where(d=>d.Label==x&&d.Impact=="Opening").Select(d=>d.OrderId))
                .Distinct(StringComparer.Ordinal).ToArray();
            var symbols=s.Positions.Where(p=>p.Label==x).Select(p=>(p.Symbol,p.Side))
                .Concat(s.Pending.Where(p=>p.Label==x).Select(p=>(p.Symbol,p.Side)))
                .Concat(s.Deals.Where(d=>d.Label==x&&d.Impact=="Opening").Select(d=>(d.Symbol,d.Side))).Distinct().ToArray();
            return ids.Length>1||symbols.Length>1||observed.MoreThanOneLabelCorrelatedOrder&&ids.Length==0;
        }).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        bool heldMatched=held.All(x=>x.Status=="OBSERVED_DEAL_VOLUME_MATCHED_HISTORY_COMPLETENESS_UNPROVEN");
        bool pendingObserved=pending.All(x=>x.Status=="ACTIVE_SERVER_PENDING_OBSERVED_NO_PREFILL_VETO_OR_RESUBMISSION");
        bool money=acquired.CurrentEquityIdentity&&acquired.CurrentFreeMarginIdentity;
        decimal? margin=s.Pending.All(x=>x.EstimatedMarginEur is >=0m)?s.MarginEur+s.Pending.Sum(x=>x.EstimatedMarginEur!.Value):null;
        string status0=!money?"RETRY_CURRENT_MONETARY_IDENTITY":!heldMatched||!pendingObserved||ambiguous.Length>0?
            "EXPOSURE_LINKS_REQUIRE_RECONCILIATION_NO_REPEAT":"CURRENT_EXPOSURE_OBSERVED_HISTORY_PEAK_AND_ADAPTATION_UNPROVEN";
        return new(status0,held.ToArray(),pending.ToArray(),ambiguous,margin,money,heldMatched,pendingObserved);
    }
}
