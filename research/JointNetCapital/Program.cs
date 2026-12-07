if(args is ["--monetary-transfer-proof"])return IntegratedEconomicReplay.MonetaryTransferProof();
if(args is ["--monetary-transfer",var transferManifest,var transferOutput])return IntegratedEconomicReplay.RunMonetaryTransfer(transferManifest,transferOutput);
if(args is ["--monetary-support-proof"])return IntegratedEconomicReplay.MonetarySupportProof();
if(args is ["--monetary-support-audit",var supportManifest,var supportOutput])return IntegratedEconomicReplay.RunMonetarySupportAudit(supportManifest,supportOutput);
if(args is ["--joint-net-proof"])return IntegratedEconomicReplay.JointNetProof();
if(args is ["--net-attribution-proof"])return IntegratedEconomicReplay.NetAttributionProof();
if(args is ["--joint-net",var plan,var source,var output])return IntegratedEconomicReplay.RunJointNet(plan,source,output);
if(args is ["--net-attribution",var plan2,var source2,var frozen,var output2])return IntegratedEconomicReplay.RunJointNet(plan2,source2,output2,frozen);
throw new ArgumentException("Expected registered causal NET proof or source-bound NET/common-capital study.");
