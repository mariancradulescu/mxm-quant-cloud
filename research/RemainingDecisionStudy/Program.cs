if(args.Length==1&&args[0]=="--proof")return IntegratedEconomicReplay.RemainingDecisionProof();
if(args.Length!=2)throw new ArgumentException("DECISION_MANIFEST_AND_OUTPUT_REQUIRED");
return IntegratedEconomicReplay.RunRemainingDecisionStudy(args[0],args[1]);
