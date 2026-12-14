using System;
using System.Linq;
namespace Mxm.Core;

// Conditional whole-book path envelope. Values must include costs, funding,
// other held and pending commitments. It is not a certified broker bound.
public sealed record NativeRemainingTrajectoryInterval(long From,long Through,
    decimal StartEquity,decimal EndEquity,decimal LowerEquity,decimal UpperEquity,
    decimal ManagedUnitsDuringInterval,decimal FreeCapitalLower,
    decimal SettledReleaseCapitalLower,decimal ReleaseDependentCommitmentUpper,
    bool CompleteMonetaryCoverage,bool CompleteHeldPendingCoverage,string EvidenceIdentity);
public sealed record NativeRemainingCommonTrajectory(string PathIdentity,string BranchReceiptIdentity,
    long KnownAt,long Through,decimal InitialPeak,decimal OtherPortfolioNet,
    NativeRemainingTrajectoryInterval[] Intervals);
public sealed record NativeRemainingTrajectoryAssessment(decimal TerminalIncrementalNet,
    decimal ConservativeDrawdown,bool RiskPolicyAdmissible,bool ContinuousBrokerDrawdownCertified=false);

public static class NativeRemainingTrajectoryAuthority
{
    public static NativeRemainingTrajectoryAssessment? Evaluate(NativeRemainingMoneyState state,
        NativePortfolioLossBudget budget,NativeRemainingActionPath path,NativeRemainingCommonTrajectory trajectory)
    {
        if(budget.At!=state.DecisionAt||budget.Headroom is null||
            budget.LiquidationEquity is not decimal equity||budget.PeakEquity is not decimal peak||
            trajectory.InitialPeak!=peak||trajectory.PathIdentity!=path.PathIdentity||
            string.IsNullOrWhiteSpace(trajectory.BranchReceiptIdentity)||
            trajectory.KnownAt<=path.SourceOrigin||trajectory.KnownAt>=budget.At||
            trajectory.Through<=budget.At||trajectory.Intervals.Length==0)return null;
        var monetary=NativeRemainingActionEconomics.Evaluate(state,new[]{path with{CompetingCapitalValue=0m}});
        if(monetary is null)return null;
        long closeAt=path.CloseProjection?.At??long.MaxValue;
        long residualAt=path.ResidualExitProjection?.At??long.MaxValue;
        if((path.ClosedUnits>0m&&(closeAt<=budget.At||closeAt>trajectory.Through))||
            (path.ResidualUnits>0m&&(residualAt<=budget.At||residualAt>trajectory.Through)))return null;
        long at=budget.At;
        decimal previous=equity,worst=0m;
        bool admissible=true;
        foreach(var i in trajectory.Intervals)
        {
            if(i.From!=at||i.Through<=i.From||i.Through>trajectory.Through||
                i.StartEquity!=previous||i.LowerEquity>Math.Min(i.StartEquity,i.EndEquity)||
                i.UpperEquity<Math.Max(i.StartEquity,i.EndEquity)||
                i.LowerEquity>i.UpperEquity||i.UpperEquity<=0m||
                !i.CompleteMonetaryCoverage||!i.CompleteHeldPendingCoverage||
                string.IsNullOrWhiteSpace(i.EvidenceIdentity)||
                i.FreeCapitalLower<0m||i.SettledReleaseCapitalLower<0m||
                i.ReleaseDependentCommitmentUpper<0m)return null;
            // Execution boundaries cannot be hidden inside a risk interval.
            if((closeAt>i.From&&closeAt<i.Through)||(residualAt>i.From&&residualAt<i.Through))return null;
            decimal held=(i.From<closeAt?path.ClosedUnits:0m)+(i.From<residualAt?path.ResidualUnits:0m);
            if(i.ManagedUnitsDuringInterval!=held||
                (held==state.Position.Units&&i.SettledReleaseCapitalLower!=0m)||
                i.ReleaseDependentCommitmentUpper>i.SettledReleaseCapitalLower||
                i.ReleaseDependentCommitmentUpper>i.FreeCapitalLower)return null;
            peak=Math.Max(peak,i.UpperEquity);
            worst=Math.Max(worst,1m-i.LowerEquity/peak);
            if(i.LowerEquity<=.70m*peak)admissible=false;
            previous=i.EndEquity;at=i.Through;
        }
        decimal net=monetary.ExpectedIncrementalNet+trajectory.OtherPortfolioNet;
        if(at!=trajectory.Through||previous!=equity+net)return null;
        return new(net,worst,admissible);
    }
}
