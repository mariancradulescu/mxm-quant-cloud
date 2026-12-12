namespace Mxm.Core;

// Priority of local MODEL_REPLAY instructions only. No broker amendment or
// cancellation is inferred by replacing a never-transmitted economic intent.
public static class NativeProtectiveIntentPriority
{
    public const string AuthorityKind="MODEL_AUTHORITY_PROTECTION_SUPERSEDE";
    public static bool IsAuthorityReason(string reason)=>reason is
        "MODEL_UNTRANSMITTED_UNRESOLVED_MONETARY_AUTHORITY" or
        "MODEL_UNTRANSMITTED_CURRENT_MONETARY_SOURCE_UNKNOWN" or
        "MODEL_UNTRANSMITTED_REMAINING_DISTRIBUTION_OR_FINANCING_UNAVAILABLE" or
        "MODEL_UNTRANSMITTED_FORECAST_AUTHORITY_ENDED_WITHOUT_SUCCESSOR";
    public static string? AuthorityReason(string cause)=>cause is
        "UNRESOLVED_MONETARY_AUTHORITY" or "CURRENT_MONETARY_SOURCE_UNKNOWN" or
        "REMAINING_DISTRIBUTION_OR_FINANCING_UNAVAILABLE" or "FORECAST_AUTHORITY_ENDED_WITHOUT_SUCCESSOR"
        ?"MODEL_UNTRANSMITTED_"+cause:null;
    public static bool IsLocalEconomic(string reason)=>
        NativeSimulatedCloseLifecycle.IsReductionReason(reason)||reason==NativeRemainingCloseExecution.Reason;
    public static bool CanSupersede(string prior,string kind)=>IsLocalEconomic(prior)||
        IsAuthorityReason(prior)&&kind is "MODEL_NATIVE_STOP_TRIGGER" or "MODEL_GLOBAL_PROTECTION_SUPERSEDE";
}
