if(args is [var plan,var source,var output,var tape,var stress,var registry])
    return IntegratedEconomicReplay.RunGlobalInnovation(plan,source,output,tape,stress,registry);
throw new ArgumentException("Expected registered plan, authentic source, output, protection tape, cost stress and registry.");
