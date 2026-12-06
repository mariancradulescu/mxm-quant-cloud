namespace Mxm.Core;
public sealed partial class NativeUnifiedPortfolioEngine
{
    void CountExecutableFx(string stage,string symbol,string family,NativeEurPayoff? value,bool nearFunding,bool farFunding)
    {
        string prefix="FX_PROJECTION_"+stage+"_";
        Count(prefix+"EVALUATED");
        Count(prefix+"H1_FUNDING_"+(nearFunding?"KNOWN":"UNKNOWN"));
        Count(prefix+"H4_FUNDING_"+(farFunding?"KNOWN":"UNKNOWN"));
        if(value?.FxProjection is not { } x){Count(prefix+"NO_SUPPORTED_FUNDED_HORIZON");return;}
        Count(prefix+"H1_"+(x.NearSupported==true?"SUPPORTED":"UNSUPPORTED"));
        Count(prefix+"H4_"+(x.FarSupported==true?"SUPPORTED":"UNSUPPORTED"));
        if(x.FarOnlyPositive==true)Count(prefix+"H4_ONLY_POSITIVE");
        bool oldPass=x.LegacySelectedGrossLowerEur>0m&&x.LegacySelectedNetLowerEur>0m;
        bool newPass=value.GrossLowerEur>0m&&value.NetLowerEur>0m;
        string transition=oldPass?(newPass?"BOTH_PASS":"OLD_ONLY"):(newPass?"NEW_ONLY":"NEITHER");
        Count(prefix+transition);Count(prefix+"FAMILY/"+family+"/"+transition);
        Count(prefix+"SYMBOL/"+symbol+"/"+transition);
        Count(prefix+"HORIZON_"+(x.LegacySelectedResolution==value.OpportunitySurface?.Resolution?"SAME":"CHANGED"));
        decimal delta=value.NetLowerEur-(x.LegacySelectedNetLowerEur??x.LegacyNetLowerEur);
        decimal abs=Math.Abs(delta);
        string bin=abs<=.000000001m?"ZERO":abs<.001m?"LT_0.001":abs<.01m?"LT_0.01":abs<.1m?"LT_0.1":abs<1m?"LT_1":"GE_1";
        Count(prefix+"LOWER_DELTA_"+(delta<-.000000001m?"NEG":delta>.000000001m?"POS":"ZERO")+"/"+bin);
    }
}
