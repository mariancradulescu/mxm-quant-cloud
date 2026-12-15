using Mxm.Core;
internal static partial class Program
{
    record NativeGapCase(string Protocol,string PositionId,string Symbol,int Side,decimal Units,long OpenedAt,
        long ChargeAt,long ClosedAt,long[] WitnessClocks,NativeResearchRolloverObservation Observation,string FixingSha256,string EventsSha256);
    static int ReadNativeFundingDiscontinuity(string work,string output)
    {
        var manifest=Read<Manifest>(Path.Combine(work,"manifest.json"));
        var terms=Read<Captured[]>(Path.Combine(work,"terms.json")).ToDictionary(x=>x.Symbol);
        var cases=Read<NativeGapCase[]>(Path.Combine(work,"cases.json"));
        Check(cases.Length==3&&cases.Select(x=>(x.Protocol,x.PositionId,x.ChargeAt)).Distinct().Count()==3&&
            cases.Sum(x=>x.WitnessClocks.Length)==5,"NATIVE_GAP_UNIQUE_POSITION_CHARGE_ROSTER");
        var rows=new List<object>();
        foreach(var c in cases)
        {
            var t=terms[c.Symbol].Terms;
            Check(c.Side is 1 or -1&&c.OpenedAt<c.ChargeAt&&c.ClosedAt>c.ChargeAt&&
                c.Observation.At==c.ChargeAt&&c.WitnessClocks.All(x=>x>=c.ChargeAt&&x<=c.ClosedAt)&&
                c.FixingSha256.Length==64&&c.EventsSha256.Length==64,"NATIVE_GAP_EXACT_CAUSAL_IDENTITY");
            var scenario=new NativeResearchMonetaryScenario(manifest.RegistrationSha256,manifest.SourceSha256,
                manifest.DeclaredAt,manifest.From,manifest.Until,t.Contract);
            var clocks=NativeBrokerContractCosts.DeclaredResearchSwapClocks(scenario,c.ChargeAt-1,c.ChargeAt,
                c.Side,c.Units,t.AccountSwapFree,c.OpenedAt);
            decimal? signed=NativeBrokerContractCosts.DeclaredResearchAccruedSwapEur(scenario,c.ChargeAt-1,c.ChargeAt,
                c.Side,c.Units,t.AccountSwapFree,t.AccountType,t.MoneyDigits,t.PriceDigits,
                at=>at==c.ChargeAt?c.Observation:null,c.OpenedAt);
            bool scheduleKnown=clocks is not null;
            bool bidRequired=NativeFundingOperandAuthority.NeedsBid(t.Contract.SwapCalculationType);
            var rate=c.Side>0?t.Contract.LongSwap:t.Contract.ShortSwap;
            rows.Add(new{c.Protocol,c.PositionId,c.Symbol,c.Side,c.Units,c.OpenedAt,c.ChargeAt,c.ClosedAt,
                RepeatedWitnesses=c.WitnessClocks.Length,UniqueContractCharge=clocks is {Length:1}&&clocks[0]==c.ChargeAt,
                ScheduleKnown=scheduleKnown,ChargeClocks=clocks,CalculationType=t.Contract.SwapCalculationType,
                BidRequired=bidRequired,AsOfBidKnown=c.Observation.Quote.Bid.HasValue,
                AsOfFxKnown=c.Observation.Quote.QuoteToEur is not null,RateKnown=rate.HasValue,
                ExplicitZeroRate=rate==0m,AccountTypeKnown=t.AccountType is 0 or 1,
                MoneyDigitsKnown=t.MoneyDigits is >=0 and <=18,ConditionalStrictSignedChargeEur=signed,
                SourceIdentity=SourceDigest(new{c.Protocol,c.PositionId,c.ChargeAt,c.FixingSha256,c.EventsSha256,
                    c.Observation,Terms=t,manifest.SourceSha256}),InformationAvailableAt=signed.HasValue?c.ChargeAt:(long?)null,
                HistoricalBrokerAuthorityCertified=false,OriginalLedgerMutated=false});
        }
        Directory.CreateDirectory(output);
        Write(Path.Combine(output,"charge-authority.json"),rows);
        Write(Path.Combine(output,"summary.json"),new{Study="OWNER_NATIVE_FUNDING_DISCONTINUITY_READBACK_1",Cases=3,OriginalWitnesses=5,
            SeparateAlternativeBooks=true,UniqueSymbolChargeClocks=cases.Select(x=>(x.Symbol,x.ChargeAt)).Distinct().Count(),
            OriginalFixingsRestored=true,OriginalActualHeldSidesRestored=true,RawTickScans=0,OriginalPoliciesReplayed=0,
            OriginalLedgersMutated=0,SourceBrokerRequests=0,Orders=0,HistoricalBrokerAuthorityCertified=false,
            ContinuousRiskAuthorityRestored=false});
        return 0;
    }
}
