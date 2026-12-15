using Mxm.Core;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static partial class Program
{
    record DeferredFundingCycle(LedgerPosition Position,Held Holding,long ClosedAt);
    record FundingEvidence(string Symbol,long ChargeAt,long AvailableAt,string SourceSha256,NativeResearchRolloverObservation Observation);
    record FundingRecoverySource(string Symbol,long ChargeAt,long AvailableAt,string SourceSha256,
        decimal? Bid,long? BidAt,bool BidResponseComplete,NativeOriginalFxHop[] FxRoute);
    sealed partial class EnvironmentData
    {
        readonly Dictionary<string,FundingEvidence> recoveredFundingEvidence=new();
        FundingRecoverySource[] recoveryFeed=Array.Empty<FundingRecoverySource>();
        readonly HashSet<string> consumedRecoverySources=new();
        void LoadFundingRecoveryFeed(string work)
        {
            if(M.FundingRecoveryFeed is not string path)return;
            Check(M.ReconcileFundingCharges&&M.FundingRecoveryFeedSha256 is {Length:64},"RECOVERY_FEED_EXPLICIT_PROTOCOL");
            byte[] raw=File.ReadAllBytes(Path.Combine(work,path));
            Check(Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant()==M.FundingRecoveryFeedSha256,"RECOVERY_FEED_HASH");
            recoveryFeed=JsonSerializer.Deserialize<FundingRecoverySource[]>(raw,J)!;
            Check(recoveryFeed.GroupBy(x=>(x.Symbol,x.ChargeAt,x.AvailableAt)).All(g=>g.Count()==1),"RECOVERY_FEED_IDENTITIES");
        }
        public void ConsumeFundingRecoveries(long at)
        {
            foreach(var r in recoveryFeed.Where(x=>x.AvailableAt<=at))
            {
                string key=r.Symbol+":"+r.ChargeAt+":"+r.SourceSha256;
                if(consumedRecoverySources.Contains(key))continue;
                AcceptFundingRecovery(r,at);consumedRecoverySources.Add(key);
            }
        }
        public FundingEvidence[] FundingEvidenceSnapshot()=>fundingFixings.Select(x=>
        {
            string symbol=x.Key[..x.Key.LastIndexOf(':')];long charge=x.Value.At;
            return recoveredFundingEvidence.GetValueOrDefault(x.Key)??new FundingEvidence(symbol,charge,charge,M.SourceSha256,x.Value);
        }).OrderBy(x=>x.Symbol,StringComparer.Ordinal).ThenBy(x=>x.ChargeAt).ToArray();
        public void RestoreFundingEvidence(FundingEvidence[] rows,long at)
        {
            foreach(var r in rows)
            {
                Check(TermsBy.ContainsKey(r.Symbol)&&r.ChargeAt==r.Observation.At&&r.ChargeAt<=r.AvailableAt&&r.AvailableAt<=at&&
                    r.SourceSha256.Length==64&&r.SourceSha256.All(Uri.IsHexDigit),"RESTORED_FUNDING_EVIDENCE_CAUSALITY");
                string key=r.Symbol+":"+r.ChargeAt;
                if(fundingFixings.TryGetValue(key,out var old))
                    Check(old.At==r.Observation.At&&(old.Quote.Bid is null||old.Quote.Bid==r.Observation.Quote.Bid)&&
                        (old.Quote.QuoteToEur is null||SameRate(old.Quote.QuoteToEur,r.Observation.Quote.QuoteToEur)),
                        "RESTORED_FUNDING_EVIDENCE_CONFLICT");
                fundingFixings[key]=r.Observation;recoveredFundingEvidence[key]=r;
            }
        }
        // A recovery supplies original as-of operands, never the current quote
        // sampled later. Its source hash must be bound by the source-restoration
        // caller; this path does not authenticate a broker or invent a fixing.
        public void AcceptFundingRecovery(FundingRecoverySource r,long knownAt)
        {
            Check(TermsBy.ContainsKey(r.Symbol),"RECOVERED_FUNDING_SYMBOL");
            bool needsBid=NativeFundingOperandAuthority.NeedsBid(TermsBy[r.Symbol].Terms.Contract.SwapCalculationType);
            Check(r.ChargeAt>0&&r.AvailableAt>=r.ChargeAt&&r.AvailableAt<=knownAt&&
                r.SourceSha256.Length==64&&r.SourceSha256.All(Uri.IsHexDigit)&&
                (!needsBid||NativeFundingOperandAuthority.FreshBid(r.ChargeAt,Age,r.Bid,r.BidAt??-1,r.BidResponseComplete) is not null)&&
                r.FxRoute.All(x=>x.AtUtcMs<=r.ChargeAt&&r.ChargeAt-x.AtUtcMs<=Age),
                "RECOVERED_FUNDING_PREFIX_OR_AVAILABILITY");
            string asset=TermsBy[r.Symbol].Terms.Contract.QuoteAsset;
            var fx=NativeBrokerContractCosts.ComposeCausalQuoteToEur(asset,r.ChargeAt,r.FxRoute);
            decimal? bid=needsBid?r.Bid:
                NativeFundingOperandAuthority.FreshBid(r.ChargeAt,Age,r.Bid,r.BidAt??-1,r.BidResponseComplete)??
                    fundingFixings.GetValueOrDefault(r.Symbol+":"+r.ChargeAt)?.Quote.Bid;
            RestoreFundingEvidence(new[]{new FundingEvidence(r.Symbol,r.ChargeAt,r.AvailableAt,r.SourceSha256,
                new(r.ChargeAt,new(bid,fx)))},knownAt);
        }
        public FundingEvidence? FundingEvidenceAt(string symbol,long charge,long at)
        {
            // Restored observers can query an earlier decision prefix. A raw
            // observed fixing is not available before its actual charge clock.
            if(charge>at)return null;
            string key=symbol+":"+charge;
            if(recoveredFundingEvidence.TryGetValue(key,out var recovered))return recovered.AvailableAt<=at?recovered:null;
            return fundingFixings.TryGetValue(key,out var observed)?new(symbol,charge,charge,M.SourceSha256,observed):null;
        }
    }
    sealed partial class Book
    {
        readonly Dictionary<string,DeferredFundingCycle> deferredFundingCycles=new();
        readonly Dictionary<string,ResolvedFundingWindow> resolvedFundingWindows=new();
        string ContractChargeHash(string symbol)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new{env.M.RegistrationSha256,env.M.SourceSha256,env.TermsBy[symbol].Terms},J)))).ToLowerInvariant();
        decimal? KnownCharge(string symbol,long charge,int side,decimal units,long opened,long at)
        {
            var c=env.TermsBy[symbol].Terms;
            return NativeBrokerContractCosts.DeclaredResearchAccruedSwapEur(env.Scenario(symbol),charge-1,charge,side,units,
                c.AccountSwapFree,c.AccountType,c.MoneyDigits,c.PriceDigits,t=>env.FundingEvidenceAt(symbol,t,at)?.Observation,opened);
        }
        void PostKnownCharge(NativeFundingCharge debt,long at,decimal signed)
        {
            var evidence=env.FundingEvidenceAt(debt.Symbol,debt.ChargeAt,at);
            string proof=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                JsonSerializer.Serialize(new{debt.Key,debt.TermsSha256,evidence,SignedDeltaEur=signed},J)))).ToLowerInvariant();
            Event(at,NativeFundedLedger.FundingChargeSettlementKind,debt.PositionId,debt.Symbol,debt.Side,debt.Units,
                reason:"CONDITIONAL_CONTRACT_CHARGE_SETTLEMENT",financing:signed,chargeAt:debt.ChargeAt,fundingTerms:debt.TermsSha256,sourceEvidence:proof);
            // Event chain binds source-contract identity; the operand proof is
            // separately retained, without interpreting it as broker authority.
            management.Add(new{At=at,Action="CONTRACT_CHARGE_RECONCILED",debt.PositionId,debt.Symbol,debt.ChargeAt,
                debt.Units,SignedDeltaEur=signed,SourceProofSha256=proof,SourceEvidenceSha256=evidence?.SourceSha256,
                HistoricalBrokerAuthorityCertified=false});
        }
        // Retry on a change of actual readiness, never repeatedly scan
        // all historical gaps while the same authority is absent.
        bool? annualLastRecoveryEquity;
        void TryReconstructAnnualPeak(long at)
        {
            if(!env.M.NativeAnnualJointOpening)return;
            if(!CurrentFundingKnown||!ledger.HasPendingPeakRecovery)
            {annualLastRecoveryEquity=null;return;}
            if(!ledger.IsPeakRecoveryClock(at))return;
            bool equity=ledger.Summary(at).LiquidationEquityEur.HasValue;
            if(annualLastRecoveryEquity==equity)return;
            annualLastRecoveryEquity=equity;
            var receipt=ledger.ReconstructCumulativePeak(at,true);
            management.Add(new{At=at,Action="CUMULATIVE_FUND_RISK_RECONSTRUCTION",
                ExactFundingRestored=true,CurrentLiquidationEquityKnown=equity,
                HistoricalRiskUpperRestored=receipt is not null,
                RemainingGaps=ledger.PendingPeakRecoveryGapCount,
                RecoveryIdentity=receipt?.Identity,ReconstructedUpperEur=receipt?.ReconstructedUpperEur,
                HistoricalSampledDrawdownCertified=false,CapitalReset=false,PeakReset=false});
            if(receipt is not null)annualLastRecoveryEquity=null;
        }
        void ProcessContractualFunding(long at)
        {
            env.ConsumeFundingRecoveries(at);
            ResolveFundingSchedules(at);
            foreach(var p in ledger.PositionSnapshot())
            {
                var h=held[p.Id];var c=env.TermsBy[p.Symbol].Terms;
                var charges=NativeBrokerContractCosts.DeclaredResearchSwapClocks(env.Scenario(p.Symbol),h.FundingLast,at,
                    p.Side,p.Units,c.AccountSwapFree,p.EntryAt);
                if(charges is null)
                {
                    string key="UNRESOLVED_SCHEDULE:"+p.Id+":"+h.FundingLast;
                    if(!fundingGaps.ContainsKey(key))
                    {fundingGaps.Add(key,new(p.Id,p.Symbol,h.FundingLast,at,at,p.Units,"CONTRACTUAL_CHARGE_SCHEDULE_UNKNOWN"));unknownFunding++;}
                    else fundingGaps[key]=fundingGaps[key] with{ThroughInclusive=at};
                    Close(at,p,p.Units,"UNRESOLVED_MONETARY_AUTHORITY");continue;
                }
                foreach(long charge in charges)
                {
                    var existing=ledger.FundingChargeSnapshot().FirstOrDefault(x=>x.PositionId==p.Id&&x.ChargeAt==charge);
                    if(existing is not null)continue;
                    decimal? signed=KnownCharge(p.Symbol,charge,p.Side,p.Units,p.EntryAt,at);
                    Event(at,NativeFundedLedger.FundingChargeDueKind,p.Id,p.Symbol,p.Side,p.Units,
                        reason:signed.HasValue?"CONTRACT_CHARGE_OPERANDS_READY":"CONTRACT_CHARGE_OPERANDS_UNKNOWN",
                        chargeAt:charge,fundingTerms:ContractChargeHash(p.Symbol));
                    if(signed is decimal value)PostKnownCharge(ledger.FundingChargeSnapshot().Single(x=>x.PositionId==p.Id&&x.ChargeAt==charge),at,value);
                    else{unknownFunding++;Reject("UNSETTLED_UNIQUE_CONTRACT_CHARGE");Close(at,p,p.Units,"UNRESOLVED_MONETARY_AUTHORITY");}
                }
            }
            foreach(var debt in ledger.FundingChargeSnapshot().Where(x=>!x.SignedDeltaEur.HasValue))
            {
                if(KnownCharge(debt.Symbol,debt.ChargeAt,debt.Side,debt.Units,debt.OpenedAt,at) is decimal signed)
                    PostKnownCharge(debt,at,signed);
            }
            foreach(var p in ledger.PositionSnapshot())
                if(ledger.PositionFundingChargeAuthorityKnown(p.Id)&&!fundingGaps.Values.Any(x=>x.PositionId==p.Id))
                    held[p.Id]=held[p.Id] with{FundingLast=at};
            foreach(var deferred in deferredFundingCycles.ToArray())
                if(ledger.PositionFundingChargeAuthorityKnown(deferred.Key)&&!fundingGaps.Values.Any(x=>x.PositionId==deferred.Key)&&
                    RememberCompleteCycle(deferred.Value.Position,deferred.Value.ClosedAt,deferred.Value.Holding,at))
                    deferredFundingCycles.Remove(deferred.Key);
            TryReconstructAnnualPeak(at);
        }
    }
}
