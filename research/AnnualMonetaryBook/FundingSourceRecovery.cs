using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mxm.Core;

internal static partial class Program
{
    record RecoveryTarget(string Book,string Position,string Symbol,decimal Units,long ChargeAt);
    record RecoveredOperands(string Symbol,long ChargeAt,NativeHistoricalFundingPrefix? BidPrefix,
        NativeHistoricalFundingPrefix? FxBidPrefix,NativeHistoricalFundingPrefix? FxAskPrefix,
        decimal? FreshBid,NativeOriginalFxRate? FreshFx,NativeOriginalFxRate? ReferenceFx);
    static string SourceDigest(object value)=>Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value,J)))).ToLowerInvariant();
    sealed partial class EnvironmentData
    {
        public NativeHistoricalFundingPrefix? RecoveryPrefix(string symbol,int side,long at,long bound)
        {
            if(!Points.TryGetValue(symbol,out var points))return null;
            var p=points[side];
            if(p.Value is not decimal price||p.At<=0||p.At>at||at-p.At>bound||
                !Covered(symbol,side,p.At,at))return null;
            var prefix=new NativeHistoricalFundingPrefix("AUTHENTIC_LATEST_PREFIX",Math.Max(M.From,at-bound),at,
                p.At,price,true,true);
            return prefix.PriceAtCharge(at,bound) is null?null:prefix;
        }
    }
    static int RecoverFundingSource(string work,string output)
    {
        const long bound=345600000L; // conserved historical 4-day conditional reference scenario
        Directory.CreateDirectory(output);
        var env=new EnvironmentData(work,true);var targets=Read<RecoveryTarget[]>(Path.Combine(work,"recovery-targets.json"));
        var clocks=targets.Select(x=>x.ChargeAt).Append(1731448800000L).Distinct().OrderBy(x=>x).ToArray();
        var operands=new Dictionary<(string,long),RecoveredOperands>();long scanned=0;
        using(var raw=File.OpenRead(Path.Combine(work,env.M.Ticks)))
        using(var stream=new GZipStream(raw,CompressionMode.Decompress,true))
        using(var reader=new BinaryReader(stream))
        {
            Tick? next=Next(reader);
            foreach(long at in clocks)
            {
                while(next is not null&&next.At<=at){env.Update(next);next=Next(reader);scanned++;}
                foreach(string symbol in targets.Where(x=>x.ChargeAt==at).Select(x=>x.Symbol)
                    .Concat(at==1731448800000L?new[]{"ETHUSD"}:Array.Empty<string>()).Distinct())
                {
                    var c=env.TermsBy[symbol].Terms.Contract;
                    var prefix=env.RecoveryPrefix(symbol,0,at,bound);
                    // Use the official asset mapping already verified by the source producer.
                    var pair=env.CurrencyGraph.SingleOrDefault(x=>x.BaseAsset=="EUR"&&x.QuoteAsset==c.QuoteAsset);
                    var fb=pair is null?null:env.RecoveryPrefix(pair.Symbol,0,at,bound);
                    var fa=pair is null?null:env.RecoveryPrefix(pair.Symbol,1,at,bound);
                    NativeOriginalFxRate? reference=c.QuoteAsset=="EUR"?new(1,1,Array.Empty<string>()):
                        fb is not null&&fa is not null&&fa.Price>=fb.Price?
                            new(1m/fa.Price,1m/fb.Price,new[]{pair!.Symbol}):null;
                    operands.Add((symbol,at),new(symbol,at,prefix,fb,fa,env.FundingBidAt(symbol,at),
                        env.Fx(c.QuoteAsset,at),reference));
                }
            }
        }
        long knownAt=Math.Max(env.M.DeclaredAt,env.M.Until);
        var sourceRows=new List<object>();var settlements=new Dictionary<string,List<(RecoveryTarget Target,decimal Signed,string Proof)>>();
        var feed=new List<FundingRecoverySource>();
        foreach(var group in operands.OrderBy(x=>x.Key.Item2).ThenBy(x=>x.Key.Item1,StringComparer.Ordinal))
        {
            var r=group.Value;var c=env.TermsBy[r.Symbol].Terms;
            string proof=SourceDigest(new{env.M.SourceSha256,env.M.RegistrationSha256,Operands=r,Terms=c});
            bool required=NativeFundingOperandAuthority.NeedsBid(c.Contract.SwapCalculationType);
            sourceRows.Add(new{r.Symbol,r.ChargeAt,SourceProofSha256=proof,CalculationType=c.Contract.SwapCalculationType,
                BidRequired=required,FreshBidKnown=r.FreshBid.HasValue,FreshFxKnown=r.FreshFx is not null,
                LatestCompleteBidPrefixKnown=r.BidPrefix is not null,ReferenceFxPrefixKnown=r.ReferenceFx is not null,
                BidAgeMs=r.BidPrefix is null?(long?)null:r.ChargeAt-r.BidPrefix.At,
                FxBidAgeMs=r.FxBidPrefix is null?(long?)null:r.ChargeAt-r.FxBidPrefix.At,
                FxAskAgeMs=r.FxAskPrefix is null?(long?)null:r.ChargeAt-r.FxAskPrefix.At,
                ReferenceBoundMs=bound,FixingConventionCertified=false,HistoricalTariffCertified=false});
            if((!required||r.FreshBid.HasValue)&&r.FreshFx is not null)
            {
                NativeOriginalFxHop[] route=c.Contract.QuoteAsset=="EUR"?Array.Empty<NativeOriginalFxHop>():
                    r.FxBidPrefix is {} b&&r.FxAskPrefix is {} a&&r.ChargeAt-Math.Min(b.At,a.At)<=Age?
                    new[]{new NativeOriginalFxHop(r.FreshFx.RouteSymbols.Single(),"EUR",c.Contract.QuoteAsset,
                        Math.Min(b.At,a.At),b.Price,a.Price,true)}:Array.Empty<NativeOriginalFxHop>();
                if(c.Contract.QuoteAsset=="EUR"||route.Length==1)
                    feed.Add(new(r.Symbol,r.ChargeAt,knownAt,proof,r.FreshBid,
                        r.BidPrefix?.At,r.FreshBid.HasValue,route));
            }
        }
        string privateRoot=Path.Combine(work,"recovered-operands");Directory.CreateDirectory(privateRoot);
        Write(Path.Combine(privateRoot,"operands.json"),operands.Values.ToArray());
        Write(Path.Combine(privateRoot,"strict-fresh-recovery-feed.json"),feed);
        Write(Path.Combine(output,"source-operands-authority.json"),sourceRows);
        var charges=new List<object>();
        foreach(var target in targets)
        {
            var r=operands[(target.Symbol,target.ChargeAt)];var c=env.TermsBy[target.Symbol].Terms;
            var events=Read<LedgerEvent[]>(Path.Combine(work,"original-native",target.Book+"-events.json"));
            var opened=events.Single(x=>x.Kind=="OPEN_FILL"&&x.PositionId==target.Position);
            Check(opened.Symbol==target.Symbol&&opened.At<target.ChargeAt,"RECOVERY_ORIGINAL_POSITION_BINDING");
            decimal? Tax(decimal? bid,NativeOriginalFxRate? fx)=>NativeBrokerContractCosts.DeclaredResearchAccruedSwapEur(
                env.Scenario(target.Symbol),target.ChargeAt-1,target.ChargeAt,opened.Side,target.Units,c.AccountSwapFree,
                c.AccountType,c.MoneyDigits,c.PriceDigits,t=>new(t,new(bid,fx)),opened.At);
            decimal? strict=Tax(r.FreshBid,r.FreshFx),conditional=Tax(r.BidPrefix?.Price,r.ReferenceFx);
            string proof=SourceDigest(new{Target=target,Operands=r,Terms=c,Convention="CONDITIONAL_LATEST_COMPLETE_PREFIX_MAX4D"});
            if(conditional is decimal signed)
            {
                if(!settlements.ContainsKey(target.Book))settlements.Add(target.Book,new());
                settlements[target.Book].Add((target,signed,proof));
            }
            charges.Add(new{target.Book,target.Position,target.Symbol,target.ChargeAt,target.Units,Side=opened.Side,
                StrictFreshSignedModelEur=strict,ConditionalReferenceSignedModelEur=conditional,SourceProofSha256=proof,
                Authority="CURRENT_CAPTURED_TERMS_FIXED_UTC_AND_LAST_COMPLETE_REFERENCE_PREFIX_SCENARIO",
                HistoricalChargeResolved=false,OriginalDecisionInformationChanged=false});
        }
        var restated=new List<object>();
        foreach(string book in targets.Select(x=>x.Book).Distinct())
        {
            var ledger=NativeFundedLedger.Restore(File.ReadAllText(Path.Combine(work,"original-native",book+"-checkpoint.json")));
            var events=Read<LedgerEvent[]>(Path.Combine(work,"original-native",book+"-events.json"));
            ledger.RecoverFundingDirections(events);var before=ledger.Summary();int sequence=0;
            foreach(var row in settlements.GetValueOrDefault(book,new()))
            {
                var t=row.Target;var exposure=ledger.FundingExposureAt(t.Position,t.ChargeAt);
                Check(exposure is not null&&exposure.Units==t.Units,"RECOVERY_UNITS_RECONSTRUCTED_FROM_IMMUTABLE_FRAGMENTS");
                string termsHash=SourceDigest(env.TermsBy[t.Symbol].Terms);
                LedgerEvent E(string kind,string reason,decimal signed)=>new(
                    "source-recovery-"+book+"-"+(++sequence),knownAt,kind,t.Position,t.Symbol,exposure!.Side,t.Units,
                    0,0,0,0,knownAt,t.ChargeAt,0,reason,row.Proof,Array.Empty<LedgerQuote>(),signed)
                    {FundingChargeAt=t.ChargeAt,FundingTermsSha256=termsHash};
                ledger.Apply(E(NativeFundedLedger.FundingChargeDueKind,"CONTRACT_CHARGE_OPERANDS_READY",0));
                ledger.Apply(E(NativeFundedLedger.FundingChargeSettlementKind,"CONDITIONAL_CONTRACT_CHARGE_SETTLEMENT",row.Signed));
            }
            var after=ledger.Summary();
            int recovered=settlements.GetValueOrDefault(book,new()).Count,total=targets.Count(x=>x.Book==book);
            Check(after.CashEur-before.CashEur==settlements.GetValueOrDefault(book,new()).Sum(x=>x.Signed),"RECOVERY_CASH_EXACT_SUM");
            if(recovered>0)ledger.FinalizeModelClock(knownAt,recovered==total);
            string checkpoint=ledger.Checkpoint();Check(NativeFundedLedger.Restore(checkpoint).Summary()==ledger.Summary(),
                "RECOVERY_RESTATEMENT_DISTINCT_LEDGER_PARITY");
            Write(Path.Combine(privateRoot,book+"-restated-checkpoint.json"),JsonDocument.Parse(checkpoint).RootElement);
            restated.Add(new{Book=book,OriginalCashEur=before.CashEur,ConditionalRestatedCashEur=after.CashEur,
                ConditionalFundingAdjustmentEur=after.CashEur-before.CashEur,ConditionalChargesRecovered=recovered,RequiredCharges=total,
                OriginalClosedNetEur=before.ClosedNetEur,ConditionalRestatedClosedNetEur=after.ClosedNetEur,
                OriginalObservedPeakEur=before.ObservedPeakEur,RetainedObservedPeakEur=after.ObservedPeakEur,
                HistoricalRiskAuthorityRestored=false,ContinuousDrawdownCertified=false,QualifiedNetEur=(decimal?)null,
                OriginalLedgerModified=false,StrategyReplayed=false});
        }
        Write(Path.Combine(output,"conditional-charge-restatement.json"),charges);
        Write(Path.Combine(output,"conditional-book-restatement.json"),restated);
        Write(Path.Combine(output,"summary.json"),new{Study="OWNER_AUTHENTIC_FUNDING_SOURCE_RECOVERY_1",Targets=operands.Count,
            ExistingV2Charges=targets.Length,StrictFreshRecoveryFeedRows=feed.Count,
            ConditionalReferenceCharges=settlements.Values.Sum(x=>x.Count),NormalizedSourceRecordsScanned=scanned,
            CanonicalTicksDecoded=0,SourceBrokerRequests=0,OriginalStrategyReplays=0,ModelsRefitted=0,
            HistoricalContractResolved=false,ContinuousRiskAuthorityRestored=false,PortfolioQualified=false,Orders=0,CloudActivated=false});
        Console.WriteLine("AUTHENTIC_FUNDING_SOURCE_RECOVERY_COMPLETE_CONDITIONAL_CHARGES="+settlements.Values.Sum(x=>x.Count));
        return 0;
    }
}
