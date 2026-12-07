if(args is ["--joint-origin-proof"])return IntegratedEconomicReplay.JointOriginProof();
if(args is ["--joint-origin",var jointPlan,var jointSource,var jointOut])return IntegratedEconomicReplay.RunJointOrigin(jointPlan,jointSource,jointOut);
if(args is ["--relative-origin-proof"])return IntegratedEconomicReplay.RelativeOriginProof();
if(args is ["--relative-origin",var relPlan,var relSource,var relOut])return IntegratedEconomicReplay.RunRelativeOrigin(relPlan,relSource,relOut);
if(args is ["--information-qualification-proof"])return IntegratedEconomicReplay.InformationQualificationProof();
if(args is ["--information-qualification",var qualPlan,var qualSource,var qualOut])
    return IntegratedEconomicReplay.RunInformationAmplitudeAttribution(qualPlan,qualSource,qualOut,qualification:true);
if(args is ["--amplitude-proof"])return IntegratedEconomicReplay.AmplitudeProof();
if(args is ["--information-amplitude",var ampPlan,var ampSource,var ampOut])
    return IntegratedEconomicReplay.RunInformationAmplitudeAttribution(ampPlan,ampSource,ampOut);
if(args is ["--component-feedback",var cp,var cs,var co,var ct,var cx])
    return IntegratedEconomicReplay.RunCompetitiveFamilies(cp,cs,co,ct,cx,estimatorStudy:true,earlierEstimatorStudy:true);
if(args is ["--information-proof"])
    return IntegratedEconomicReplay.InformationProof();
if(args is ["--information-sufficiency",var informationPlan,var informationSource,var informationOutput])
    return IntegratedEconomicReplay.RunInformationSufficiency(informationPlan,informationSource,informationOutput);
if(args is ["--profiles",var profiles])
{
    var rows=System.Text.Json.JsonSerializer.Deserialize<Mxm.Core.NativeEurDevelopmentProfile[]>(System.IO.File.ReadAllBytes(profiles))!;
    foreach(var row in rows)row.Verify();
    System.Console.WriteLine("VERIFIED_REGISTERED_GLOBAL_PROFILES "+rows.Length);
    return 0;
}
if(args is ["--frozen",var source0,var tape0,var registry0,var checkpoint0,var report0,var id0,var output0])
    return IntegratedEconomicReplay.RunFrozenHeldEquity(source0,tape0,registry0,checkpoint0,report0,id0,output0);
if(args is [var plan,var source,var output,var tape,var stress,var registry])
    return IntegratedEconomicReplay.RunGlobalInnovation(plan,source,output,tape,stress,registry);
throw new ArgumentException("Expected registered plan, authentic source, output, protection tape, cost stress and registry.");
