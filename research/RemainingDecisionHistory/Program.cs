if(args.Length==1&&args[0]=="--proof")
{
    IntegratedEconomicReplay.RemainingDecisionProof();
    return IntegratedEconomicReplay.RemainingDecisionHistoryProof();
}
if(args.Length!=2)throw new ArgumentException("DECISION_HISTORY_MANIFEST_AND_OUTPUT_REQUIRED");
return IntegratedEconomicReplay.RunRemainingDecisionStudyV2(args[0],args[1]);
