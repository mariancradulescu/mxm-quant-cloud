if(args is ["--check"])return IntegratedEconomicReplay.FrozenFundingEquityProof();
if(args is [var source,var plan,var tape,var queries,var output])
    return IntegratedEconomicReplay.RunFrozenFundingEquitySource(source,plan,tape,queries,output);
throw new ArgumentException("Expected pinned source, original plan, verified tape, query folder and output.");
