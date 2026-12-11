if(args is ["--transversal-source-recovery",var transversalManifest,var transversalDemands,var transversalOutput])
    return IntegratedEconomicReplay.RunTransversalSourceRecovery(transversalManifest,transversalDemands,transversalOutput);
if(args is ["--held-gap-causal-readback",var heldGapManifest,var heldGapDemands,var heldGapOutput])
    return IntegratedEconomicReplay.RunTransversalSourceRecovery(heldGapManifest,heldGapDemands,heldGapOutput,quoteOnly:true);
if(args is ["--pooled-geometry-distribution-proof"])return IntegratedEconomicReplay.PgdProof();
if(args is ["--pooled-geometry-distribution",var pgdRoot,var pgdOutput])return IntegratedEconomicReplay.RunPooledGeometryDistribution(pgdRoot,pgdOutput);
if(args is ["--direct-action-regime-proof"])return IntegratedEconomicReplay.DirectActionProof();
if(args is ["--direct-action-regime",var directRoot,var directOutput])return IntegratedEconomicReplay.RunDirectActionRegime(directRoot,directOutput);
if(args is ["--stop-support-readback",var stopInput,var stopOutput])return StopSupportReadback.Run(stopInput,stopOutput);
if(args is ["--mature-stop-budget-proof"])return IntegratedEconomicReplay.MatureStopBudgetProof();
if(args is ["--mature-stop-policy",var matureManifest,var matureSource,var matureCost,var matureOutput])
    return IntegratedEconomicReplay.RunMatureStopPolicy(matureManifest,matureSource,int.Parse(matureCost),matureOutput);
if(args is ["--common-book-remaining-resume",var resumeInput,var resumePrior,var resumeOutput])
    return IntegratedEconomicReplay.RunFundedActionValue(resumeInput,resumeOutput,historical:true,conditionalCosts:true,remainingPopulation:true,remainingResumeFile:resumePrior);
if(args is ["--common-book-remaining-population",var remainingInput,var remainingOutput])
    return IntegratedEconomicReplay.RunFundedActionValue(remainingInput,remainingOutput,historical:true,conditionalCosts:true,remainingPopulation:true);
if(args is ["--adaptive-combined-frozen",var combinedManifest,var combinedOutput])return IntegratedEconomicReplay.RunAdaptiveCombinedFrozen(combinedManifest,combinedOutput);
if(args is ["--adaptive-volume-domain",var volumeManifest,var volumeOutput])return IntegratedEconomicReplay.RunAdaptiveVolumeDomain(volumeManifest,volumeOutput);
if(args is ["--pooled-action-capital",var pooledManifest,var pooledOutput])return IntegratedEconomicReplay.RunPooledActionCapital(pooledManifest,pooledOutput);
if(args is ["--remaining-action-label-proof"])return IntegratedEconomicReplay.RemainingActionLabelProof();
if(args is ["--remaining-action-source-labels",var labelManifest,var labelOutput])return IntegratedEconomicReplay.RunRemainingActionSourceLabels(labelManifest,labelOutput);
if(args is ["--native-execution-utility-study",var controlManifest,var controlOutput])return IntegratedEconomicReplay.RunExecutionUtilityStudy(controlManifest,controlOutput);
if(args is ["--executable-action-frozen-readback",var frozenActionPath,var frozenActionOutput])return IntegratedEconomicReplay.RunExecutableActionFrozenReadback(frozenActionPath,frozenActionOutput);
if(args is ["--executable-action-proof"])return IntegratedEconomicReplay.ExecutableActionProof();
if(args is ["--executable-action-study",var actionManifest,var actionOutput])return IntegratedEconomicReplay.RunExecutableActionStudy(actionManifest,actionOutput);
if(args is ["--monetary-funding-transfer",var fundingManifest,var fundingOutput])return IntegratedEconomicReplay.RunMonetaryFundingTransfer(fundingManifest,fundingOutput);
if(args is ["--monetary-transfer-proof"])return IntegratedEconomicReplay.MonetaryTransferProof();
if(args is ["--monetary-transfer",var transferManifest,var transferOutput])return IntegratedEconomicReplay.RunMonetaryTransfer(transferManifest,transferOutput);
if(args is ["--monetary-support-proof"])return IntegratedEconomicReplay.MonetarySupportProof();
if(args is ["--monetary-support-audit",var supportManifest,var supportOutput])return IntegratedEconomicReplay.RunMonetarySupportAudit(supportManifest,supportOutput);
if(args is ["--v3-causal-expert-proof"])return IntegratedEconomicReplay.V3CausalExpertProof();
if(args is ["--v3-causal-expert",var v3Manifest,var v3Output])return IntegratedEconomicReplay.RunV3CausalExpert(v3Manifest,v3Output);
if(args is ["--v3-remaining-trajectory-readback",var residualManifest,var residualDemands,var residualOutput])return IntegratedEconomicReplay.RunV3RemainingTrajectoryReadback(residualManifest,residualDemands,residualOutput);
if(args is ["--v3-held-gap-readback",var gapManifest,var gapRegistration,var gapOutput])return IntegratedEconomicReplay.RunV3HeldGapReadback(gapManifest,gapRegistration,gapOutput);
if(args is ["--joint-net-proof"])return IntegratedEconomicReplay.JointNetProof();
if(args is ["--net-attribution-proof"])return IntegratedEconomicReplay.NetAttributionProof();
if(args is ["--joint-net-compatible",var compatiblePlan,var compatibleSource,var compatibleOutput])return IntegratedEconomicReplay.RunJointNet(compatiblePlan,compatibleSource,compatibleOutput,compatibleHistory:true);
if(args is ["--joint-net",var plan,var source,var output])return IntegratedEconomicReplay.RunJointNet(plan,source,output);
if(args is ["--net-attribution",var plan2,var source2,var frozen,var output2])return IntegratedEconomicReplay.RunJointNet(plan2,source2,output2,frozen);
throw new ArgumentException("Expected registered causal NET proof or source-bound NET/common-capital study.");
