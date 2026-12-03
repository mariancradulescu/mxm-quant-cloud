using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Mxm.Core;

// Every input must be rebuilt by an authenticated history adapter. This is not
// an assertion that the broker supplies reserved risk, mechanism identity or
// original forecasts. Missing provenance leaves the component unavailable.
public sealed record NativeReconstructibleOutcome(string BookDomain,string MonetarySourceSha256,
    string ReservedRiskSourceSha256,NativeMaturedEconomicOutcome Outcome);
public sealed record NativeReconstructionCoverage(string BookDomain,long RequiredFrom,long ProvenFrom,
    long ProvenThrough,bool Complete,string EvidenceSha256);
public sealed record NativeReconstructibleCalibrationResult(string Status,NativeCausalMonetaryForecast? Forecast,
    int Accepted,int ExactDuplicatesExcluded,int NotYetMature,int OtherDomainsExcluded,string? StateSha256,
    bool RequiresPreviousLocalState=false,bool ReconstructsOriginalPredictions=false,
    bool FullPortfolioRecoveryCertified=false,bool EconomicQualificationCertified=false);

// Rebuild the EXISTING causal monetary estimator, with the same estimator and
// prior in Replay and Cloud. No fitted state or forecasts from the lost process
// enter this interface. The full source estate remains outside this operational
// daily-statistics representation. No calendar/memory horizon is imposed here.
public static class NativeReconstructibleMonetaryCalibration
{
    static bool Hash(string s)=>s is {Length:64}&&s.All(Uri.IsHexDigit);
    public static NativeReconstructibleCalibrationResult Rebuild(IEnumerable<NativeReconstructibleOutcome> source,
        NativeReconstructionCoverage coverage,string symbol,string family,int side,long at)
    {
        NativeReconstructibleCalibrationResult Reject(string reason)=>new(reason,null,0,0,0,0,null);
        if(at<=0||side is not (-1 or 1)||string.IsNullOrWhiteSpace(symbol)||string.IsNullOrWhiteSpace(family)||
            string.IsNullOrWhiteSpace(coverage.BookDomain)||coverage.RequiredFrom<0||coverage.ProvenFrom<0||
            coverage.ProvenThrough>at||!Hash(coverage.EvidenceSha256))
            return Reject("RECONSTRUCTION_SOURCE_IDENTITY_OR_CLOCK_UNPROVEN");
        if(!coverage.Complete||coverage.ProvenFrom>coverage.RequiredFrom||coverage.ProvenThrough<at)
            return Reject("RECONSTRUCTION_HISTORY_COVERAGE_INCOMPLETE");
        var candidates=source.ToArray();int other=candidates.Count(x=>x.BookDomain!=coverage.BookDomain);
        var same=candidates.Where(x=>x.BookDomain==coverage.BookDomain).ToArray();
        // Inspect only labels mature before this algorithmic present. Changing
        // unavailable future values must not change its current model/state.
        int future=same.Count(x=>x.Outcome.AvailableAt>=at);
        var mature=same.Where(x=>x.Outcome.AvailableAt<at).ToArray();
        if(mature.Any(x=>!Hash(x.MonetarySourceSha256)||!Hash(x.ReservedRiskSourceSha256)||
            !NativeCausalMonetaryCalibration.Valid(x.Outcome)||x.Outcome.DecisionAt<coverage.RequiredFrom||
            x.Outcome.Population is not ("PROVEN_BROKER_FUNDED_EPISODE" or "AUTHENTIC_SOURCE_NATIVE_FINANCED_REPLAY")))
            return Reject("RECONSTRUCTION_FUNDED_REWARD_OR_RESERVED_RISK_UNPROVEN");
        var groups=mature.GroupBy(x=>x.Outcome.PositionId,StringComparer.Ordinal).ToArray();
        if(groups.Any(g=>g.Select(x=>JsonSerializer.Serialize(x)).Distinct(StringComparer.Ordinal).Count()!=1))
            return Reject("RECONSTRUCTION_CONFLICTING_EPISODE_IDENTITY");
        var ordered=groups.Select(g=>g.First()).OrderBy(x=>x.Outcome.AvailableAt)
            .ThenBy(x=>x.Outcome.PositionId,StringComparer.Ordinal).ToArray();
        var model=new NativeCausalMonetaryCalibration();
        foreach(var row in ordered)model.Observe(row.Outcome);
        var forecast=model.Estimate(symbol,family,side,at);
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
            {coverage.BookDomain,coverage.RequiredFrom,Rows=ordered})))).ToLowerInvariant();
        return new(forecast is null?"REBUILT_NO_MATCHING_MATURE_SUPPORT":"REBUILT_FROM_MATURE_FUNDED_OUTCOMES",
            forecast,ordered.Length,mature.Length-ordered.Length,future,other,hash);
    }
}
