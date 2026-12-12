namespace Mxm.Core;

// Searches the contractual grid using ACTUAL monotone loss/cost operands.
// The caller's risk function must come from the broker's monotone fee/volume
// contract. A sampled lower-size fee per unit is not a bound for this search.
public static class NativeContractVolumeSearch
{
    public static decimal Maximum(decimal minimum,decimal step,decimal maximum,decimal unitMargin,
        decimal riskBudget,decimal marginBudget,Func<decimal,decimal?> completeRiskEur)
    {
        if(minimum<=0||step<=0||maximum<minimum||unitMargin<=0)throw new ArgumentException("CONTRACT_VOLUME_GRID");
        if(riskBudget<=0||marginBudget<=0)return 0m;
        bool Fits(decimal units)
        {
            var risk=completeRiskEur(units);
            return risk is >0m&&risk<=riskBudget&&units*unitMargin<marginBudget;
        }
        if(!Fits(minimum))return 0m;
        decimal lo=0,hi=Math.Floor((maximum-minimum)/step),answer=0;
        while(lo<=hi)
        {
            decimal middle=Math.Floor((lo+hi)/2m),units=minimum+middle*step;
            if(Fits(units)){answer=middle;lo=middle+1;}else hi=middle-1;
        }
        return minimum+answer*step;
    }
}
