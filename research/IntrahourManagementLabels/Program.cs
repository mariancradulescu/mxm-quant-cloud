if(args.Length==1&&args[0]=="--proof")return IntegratedEconomicReplay.IntrahourPoolProof();
if(args.Length!=2)throw new ArgumentException("INTRAHOUR_MANIFEST_AND_OUTPUT_REQUIRED");
return IntegratedEconomicReplay.RunIntrahourManagementLabels(args[0],args[1]);
