try
{
    if(args is ["--adaptive-risk-restatement",var riskManifest,var riskOutput])return IntegratedEconomicReplay.RunAdaptiveRiskRestatement(riskManifest,riskOutput);
    if(args is ["--check"]){IntegratedEconomicReplay.AdaptiveRiskSerializationProof();IntegratedEconomicReplay.CheckFrozenRegistryEnvelope();return IntegratedEconomicReplay.FrozenFundingEquityProof();}
    if(args is ["--alternate-equity",var aSource,var aTape,var aRegistry,var aAlternate,var aPrior,var aQueries,var aOutput])
        return IntegratedEconomicReplay.RunAlternateMonetaryRestatement(aSource,aTape,aRegistry,aAlternate,aPrior,aQueries,aOutput);
    if(args is ["--registry-causes",var eqSource,var eqTape,var registry,var eqQueries,var eqOutput])
        return IntegratedEconomicReplay.RunFrozenEquityRegistryCause(eqSource,eqTape,registry,eqQueries,eqOutput);
    if(args is [var source,var plan,var tape,var queries,var output])
        return IntegratedEconomicReplay.RunFrozenFundingEquitySource(source,plan,tape,queries,output);
    throw new ArgumentException("Expected pinned source, original plan, verified tape, query folder and output.");
}
catch(Exception e)
{
    Console.Error.WriteLine("FROZEN_SOURCE_PROBE_FAILURE_TYPE="+e.GetType().Name);
    return 1;
}
