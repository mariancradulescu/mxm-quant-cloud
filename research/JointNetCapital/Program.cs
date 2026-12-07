if(args is ["--joint-net-proof"])return IntegratedEconomicReplay.JointNetProof();
if(args is ["--joint-net",var plan,var source,var output])return IntegratedEconomicReplay.RunJointNet(plan,source,output);
throw new ArgumentException("Expected registered causal NET proof or source-bound NET/common-capital study.");
