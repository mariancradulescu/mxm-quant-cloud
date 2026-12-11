if(args.Length==1&&args[0]=="--proof")return IntegratedEconomicReplay.RemainingActionLabelProof();
if(args.Length!=2)throw new ArgumentException("RECOVERED_MANAGEMENT_MANIFEST_AND_OUTPUT_REQUIRED");
return IntegratedEconomicReplay.RunRecoveredManagementLabels(args[0],args[1]);
