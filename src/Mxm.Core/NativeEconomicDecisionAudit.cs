namespace Mxm.Core;

public sealed record NativeEconomicDecisionCell(string Axis,string Value,int Count,int Favorable,
    int FalseFavorable,int FalseFromGrossFailure,int FalseFromCostDestruction,int MissedPositive,
    int MissedExceptional,decimal GrossR,decimal CostR,decimal NetR,decimal FalseFavorableLossR,
    decimal MissedPositiveRewardR,decimal ExpectedPositiveProbabilitySum,decimal ExpectedNetR);

// Incremental, reconstructible diagnostics over identified prediction/outcome
// pairs. This is common C# intelligence, with no external service or local file
// requirement. Counts are dependent observations, not independent samples.
public sealed class NativeEconomicDecisionAudit
{
    sealed class Cell
    {
        public int Count,Favorable,FalseFavorable,GrossFailure,CostDestruction,Missed,Exceptional;
        public decimal Gross,Cost,Net,FalseLoss,MissedReward,Probability,ExpectedNet;
        public void Add(NativeOpportunityRewardPrediction p,NativeOpportunitySourceOutcome o)
        {
            decimal gross=o.GrossEur/o.RiskEur,net=o.NetEur/o.RiskEur;
            bool favorable=p.GrossMeanR>0m&&p.NetMeanR>0m;
            Count++;Gross+=gross;Cost+=gross-net;Net+=net;
            Probability+=p.PositiveNetProbability;ExpectedNet+=p.NetMeanR;
            if(favorable)
            {
                Favorable++;
                if(net<=0m)
                {
                    FalseFavorable++;FalseLoss-=net;
                    if(gross<=0m)GrossFailure++;else CostDestruction++;
                }
            }
            else if(net>0m){Missed++;MissedReward+=net;if(net>1m)Exceptional++;}
        }
    }
    readonly Dictionary<(string Axis,string Value),Cell> cells=new();
    readonly HashSet<(string Domain,string Id)> matched=new();
    public void Add(NativeOpportunityRewardPrediction p,NativeOpportunitySourceOutcome o)
    {
        if(p.Id!=o.Id||p.Domain!=o.Domain||p.At!=o.DecisionAt||p.LatestOutcomeAt>=p.At||
            o.AvailableAt<o.ClosedAt||o.ClosedAt<=o.DecisionAt||o.RiskEur<=0m||
            p.PositiveNetProbability is <0m or >1m||!matched.Add((o.Domain,o.Id)))
            throw new ArgumentException("ECONOMIC_DECISION_AUDIT_CAUSAL_IDENTITY");
        void Add(string axis,string value)
        {
            if(!cells.TryGetValue((axis,value),out var cell))cells.Add((axis,value),cell=new());
            cell.Add(p,o);
        }
        Add("ALL","ALL");Add("FAMILY",o.Family);Add("SYMBOL",o.Symbol);
        Add("SIDE",o.Side.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add("DAY",(o.DecisionAt/86_400_000L).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add("DECISION_BOUNDARY",Math.Abs(p.NetMeanR)<=.1m?"NEAR_NET_ZERO":p.NetMeanR>0m?"ABOVE_NET_ZERO":"BELOW_NET_ZERO");
        Add("COST_AMPLITUDE_CONTEXT",p.GrossMeanR<=0m?"EXPECTED_GROSS_NONPOSITIVE":
            p.CostMeanR>=p.GrossMeanR?"EXPECTED_COST_ERASES_GROSS":
            p.CostMeanR>=p.GrossMeanR/2m?"EXPECTED_COST_AT_LEAST_HALF_GROSS":"EXPECTED_COST_BELOW_HALF_GROSS");
    }
    public NativeEconomicDecisionCell[] Snapshot()=>cells.OrderBy(x=>x.Key.Axis,StringComparer.Ordinal)
        .ThenBy(x=>x.Key.Value,StringComparer.Ordinal).Select(x=>new NativeEconomicDecisionCell(x.Key.Axis,x.Key.Value,
            x.Value.Count,x.Value.Favorable,x.Value.FalseFavorable,x.Value.GrossFailure,x.Value.CostDestruction,
            x.Value.Missed,x.Value.Exceptional,x.Value.Gross,x.Value.Cost,x.Value.Net,x.Value.FalseLoss,
            x.Value.MissedReward,x.Value.Probability,x.Value.ExpectedNet)).ToArray();
}
