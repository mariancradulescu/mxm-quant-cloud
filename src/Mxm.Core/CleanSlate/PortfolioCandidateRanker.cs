// MXM Val 3 C4 — Portfolio candidate ranking by ExpectedNetEur / MarginalPortfolioWclEur
// with strict fail-closed validation and maximum 1 net direction per symbol.
//
// Design contract:
//  * Pure C# .NET 10 computation: zero LocalStorage, zero I/O, zero DateTime.Now/UtcNow,
//    zero Random, zero Math.Exp (uses only + - * / and Math.Sqrt).
//  * 100% invariant to input permutation via canonical tie-breaking
//    (Symbol Ordinal, HorizonHours asc, Direction asc).
//  * Fail-closed: MarginalPortfolioWclEur <= 0, ExpectedNetEur <= 0, Direction == 0, or any
//    non-finite input is explicitly rejected.
//  * Anti-cannibalization: at most 1 net direction per symbol across open positions and
//    same-step admitted candidates (eliminates simultaneous opposite multi-horizon positions).
// Synthetic checks only; nothing here is an economic qualification.
namespace Mxm.Core.CleanSlate;

public readonly record struct PortfolioRiskExposure(
    string Symbol,
    int Direction,
    double WorstCaseLossEur);

public readonly record struct PortfolioCandidateInput(
    string Symbol,
    int HorizonHours,
    int Direction,
    double ExpectedNetEur,
    double StandaloneWclEur,
    double ScoreLowerBound = 0d);

public readonly record struct RankedPortfolioCandidate(
    PortfolioCandidateInput Candidate,
    double MarginalPortfolioWclEur,
    double NetPerMarginalWclRatio,
    bool Eligible,
    string Reason);

public static class PortfolioCandidateRanker
{
    public const string ReasonEligible = "ELIGIBLE";
    public const string ReasonRejectZeroDirection = "REJECT_ZERO_DIRECTION";
    public const string ReasonRejectNonPositiveNet = "REJECT_NON_POSITIVE_NET";
    public const string ReasonRejectNonPositiveMarginalRisk = "REJECT_NON_POSITIVE_MARGINAL_RISK";
    public const string ReasonRejectOppositeSymbolDirection = "REJECT_OPPOSITE_SYMBOL_DIRECTION";
    public const string ReasonRejectConflictingOpenDirections = "REJECT_CONFLICTING_OPEN_DIRECTIONS";

    /// <summary>
    /// Computes conservative marginal portfolio WCL in EUR for adding a candidate to the
    /// active risk book using only + - * / Math.Sqrt.
    /// Signed correlation rho_eff = sign(d_i * d_c) * rho(sym_i, sym_c) is clamped to [0, 1]
    /// conservatively so phantom negative-correlation diversification never understates tail risk,
    /// while positive co-movement with open positions raises marginal WCL.
    /// Returns 0 (triggering fail-closed rejection) on non-positive or non-finite standalone WCL.
    /// </summary>
    public static double ComputeMarginalPortfolioWclEur(
        string candidateSymbol,
        int candidateDirection,
        double candidateStandaloneWclEur,
        IReadOnlyList<PortfolioRiskExposure> activeBook,
        Func<string, string, double>? getCorrelation = null)
    {
        if (candidateDirection == 0 || !double.IsFinite(candidateStandaloneWclEur) || candidateStandaloneWclEur <= 0d)
            return 0d;

        if (activeBook is null || activeBook.Count == 0)
            return candidateStandaloneWclEur;

        var n = activeBook.Count;
        var baseVar = 0d;
        for (var i = 0; i < n; i++)
        {
            var wi = activeBook[i].WorstCaseLossEur;
            if (!double.IsFinite(wi) || wi <= 0d) continue;
            baseVar += wi * wi;
            for (var j = i + 1; j < n; j++)
            {
                var wj = activeBook[j].WorstCaseLossEur;
                if (!double.IsFinite(wj) || wj <= 0d) continue;
                var rho = ConservativeSignedCorrelation(
                    activeBook[i].Symbol, activeBook[i].Direction,
                    activeBook[j].Symbol, activeBook[j].Direction,
                    getCorrelation);
                baseVar += 2d * rho * wi * wj;
            }
        }

        if (!double.IsFinite(baseVar) || baseVar < 0d)
            return 0d;

        var crossTerm = 0d;
        for (var i = 0; i < n; i++)
        {
            var wi = activeBook[i].WorstCaseLossEur;
            if (!double.IsFinite(wi) || wi <= 0d) continue;
            var rho = ConservativeSignedCorrelation(
                activeBook[i].Symbol, activeBook[i].Direction,
                candidateSymbol, candidateDirection,
                getCorrelation);
            crossTerm += rho * wi;
        }

        var oldRisk = Math.Sqrt(baseVar);
        var newVar = baseVar + candidateStandaloneWclEur * candidateStandaloneWclEur + 2d * candidateStandaloneWclEur * crossTerm;
        if (!double.IsFinite(newVar) || newVar <= baseVar)
            return 0d;

        var marginal = Math.Sqrt(newVar) - oldRisk;
        return double.IsFinite(marginal) && marginal > 0d ? marginal : 0d;
    }

    /// <summary>
    /// Builds a per-symbol net direction map from open positions.
    /// Value +1 = long, -1 = short, 0 = conflicting open directions on same symbol (fail-closed).
    /// </summary>
    public static Dictionary<string, int> BuildOpenSymbolDirections(IReadOnlyList<PortfolioRiskExposure> openBook)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        if (openBook is null) return map;

        for (var i = 0; i < openBook.Count; i++)
        {
            var exp = openBook[i];
            if (exp.Direction == 0) continue;
            var dir = exp.Direction > 0 ? 1 : -1;
            if (!map.TryGetValue(exp.Symbol, out var existing))
            {
                map[exp.Symbol] = dir;
            }
            else if (existing != dir)
            {
                map[exp.Symbol] = 0; // conflicting open directions -> fail-closed
            }
        }

        return map;
    }

    /// <summary>
    /// Checks whether a candidate direction is permitted for a symbol given the active direction map.
    /// </summary>
    public static bool TryValidateSymbolDirection(
        string symbol,
        int candidateDirection,
        IReadOnlyDictionary<string, int> activeDirections,
        out string rejectReason)
    {
        if (candidateDirection == 0)
        {
            rejectReason = ReasonRejectZeroDirection;
            return false;
        }

        var dir = candidateDirection > 0 ? 1 : -1;
        if (activeDirections.TryGetValue(symbol, out var existing))
        {
            if (existing == 0)
            {
                rejectReason = ReasonRejectConflictingOpenDirections;
                return false;
            }
            if (existing != dir)
            {
                rejectReason = ReasonRejectOppositeSymbolDirection;
                return false;
            }
        }

        rejectReason = ReasonEligible;
        return true;
    }

    /// <summary>
    /// Evaluates and ranks all candidates deterministically by ExpectedNetEur / MarginalPortfolioWclEur
    /// (descending), enforcing fail-closed validation and at most 1 net direction per symbol across
    /// both open positions and higher-ranked same-step candidates.
    /// Result ordering is 100% invariant to input candidate order.
    /// </summary>
    public static IReadOnlyList<RankedPortfolioCandidate> RankCandidates(
        IReadOnlyList<PortfolioCandidateInput> candidates,
        IReadOnlyList<PortfolioRiskExposure> openBook,
        Func<string, string, double>? getCorrelation = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count == 0) return Array.Empty<RankedPortfolioCandidate>();

        var openDirections = BuildOpenSymbolDirections(openBook);

        // First evaluate each candidate against the frozen pre-step open book.
        var evaluated = new List<RankedPortfolioCandidate>(candidates.Count);
        for (var i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            if (c.Direction == 0)
            {
                evaluated.Add(new RankedPortfolioCandidate(c, 0d, 0d, false, ReasonRejectZeroDirection));
                continue;
            }
            if (!double.IsFinite(c.ExpectedNetEur) || c.ExpectedNetEur <= 0d)
            {
                evaluated.Add(new RankedPortfolioCandidate(c, 0d, 0d, false, ReasonRejectNonPositiveNet));
                continue;
            }
            if (!TryValidateSymbolDirection(c.Symbol, c.Direction, openDirections, out var dirReject))
            {
                evaluated.Add(new RankedPortfolioCandidate(c, 0d, 0d, false, dirReject));
                continue;
            }

            var marginalWcl = ComputeMarginalPortfolioWclEur(
                c.Symbol, c.Direction, c.StandaloneWclEur, openBook, getCorrelation);
            if (!double.IsFinite(marginalWcl) || marginalWcl <= 0d)
            {
                evaluated.Add(new RankedPortfolioCandidate(c, 0d, 0d, false, ReasonRejectNonPositiveMarginalRisk));
                continue;
            }

            var ratio = c.ExpectedNetEur / marginalWcl;
            if (!double.IsFinite(ratio) || ratio <= 0d)
            {
                evaluated.Add(new RankedPortfolioCandidate(c, marginalWcl, 0d, false, ReasonRejectNonPositiveNet));
                continue;
            }

            evaluated.Add(new RankedPortfolioCandidate(c, marginalWcl, ratio, true, ReasonEligible));
        }

        // Canonical sort: eligible first, then Ratio desc, then Symbol Ordinal asc, Horizon asc, Direction asc.
        evaluated.Sort(CompareRanked);

        // Enforce at most 1 net direction per symbol across same-step ranked candidates:
        // the highest-ranked eligible candidate for a symbol locks that symbol's direction.
        var lockedDirections = new Dictionary<string, int>(openDirections, StringComparer.Ordinal);
        var finalRanked = new List<RankedPortfolioCandidate>(evaluated.Count);
        for (var i = 0; i < evaluated.Count; i++)
        {
            var item = evaluated[i];
            if (!item.Eligible)
            {
                finalRanked.Add(item);
                continue;
            }

            var dir = item.Candidate.Direction > 0 ? 1 : -1;
            if (lockedDirections.TryGetValue(item.Candidate.Symbol, out var locked))
            {
                if (locked == 0)
                {
                    finalRanked.Add(item with { Eligible = false, Reason = ReasonRejectConflictingOpenDirections });
                    continue;
                }
                if (locked != dir)
                {
                    finalRanked.Add(item with { Eligible = false, Reason = ReasonRejectOppositeSymbolDirection });
                    continue;
                }
            }
            else
            {
                lockedDirections[item.Candidate.Symbol] = dir;
            }

            finalRanked.Add(item);
        }

        // Re-sort so newly rejected opposite-direction candidates appear after eligible ones, deterministically.
        finalRanked.Sort(CompareRanked);
        return finalRanked;
    }

    private static int CompareRanked(RankedPortfolioCandidate a, RankedPortfolioCandidate b)
    {
        var eligCmp = b.Eligible.CompareTo(a.Eligible);
        if (eligCmp != 0) return eligCmp;

        var ratioCmp = b.NetPerMarginalWclRatio.CompareTo(a.NetPerMarginalWclRatio);
        if (ratioCmp != 0) return ratioCmp;

        var symCmp = string.CompareOrdinal(a.Candidate.Symbol, b.Candidate.Symbol);
        if (symCmp != 0) return symCmp;

        var hCmp = a.Candidate.HorizonHours.CompareTo(b.Candidate.HorizonHours);
        if (hCmp != 0) return hCmp;

        return a.Candidate.Direction.CompareTo(b.Candidate.Direction);
    }

    private static double ConservativeSignedCorrelation(
        string symA,
        int dirA,
        string symB,
        int dirB,
        Func<string, string, double>? getCorrelation)
    {
        var sign = (dirA > 0 ? 1 : -1) * (dirB > 0 ? 1 : -1);
        double rawRho;
        if (string.Equals(symA, symB, StringComparison.Ordinal))
        {
            rawRho = 1d;
        }
        else if (getCorrelation is not null)
        {
            rawRho = getCorrelation(symA, symB);
            if (!double.IsFinite(rawRho)) rawRho = 0d;
            if (rawRho > 1d) rawRho = 1d;
            else if (rawRho < -1d) rawRho = -1d;
        }
        else
        {
            rawRho = 0d;
        }

        var signedRho = sign * rawRho;
        // Conservative clamp [0, 1]: never credit negative correlation for reducing worst-case loss.
        return signedRho > 0d ? (signedRho > 1d ? 1d : signedRho) : 0d;
    }
}
