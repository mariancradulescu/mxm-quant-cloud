if(args is ["--frozen",var source0,var tape0,var registry0,var checkpoint0,var report0,var id0,var output0])
    return IntegratedEconomicReplay.RunFrozenHeldEquity(source0,tape0,registry0,checkpoint0,report0,id0,output0);
if(args is [var plan,var source,var output,var tape,var stress,var registry])
    return IntegratedEconomicReplay.RunGlobalInnovation(plan,source,output,tape,stress,registry);
throw new ArgumentException("Expected registered plan, authentic source, output, protection tape, cost stress and registry.");
