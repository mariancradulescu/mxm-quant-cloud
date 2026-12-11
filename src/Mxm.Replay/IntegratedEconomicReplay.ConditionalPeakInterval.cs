using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed partial class EerProtectionTape
    {
        public (decimal Minimum,decimal Maximum)? CompleteSideRange(string symbol,bool bid,long from,long through,
            bool coveredObservedPrefix=false)
        {
            var side=Side(symbol,bid);
            // Observation-envelope authority only: a fully covered older
            // prefix bounds the recorded quote process, not executable price.
            // SQuote/QuoteAt retain their unchanged 30-second freshness gate.
            var start=coveredObservedPrefix?side.InspectQuoteAt(from,long.MaxValue,out _):side.QuoteAt(from);
            if(through<=from||!side.Covers(from,through)||start is not { } prefix)return null;
            long lo=prefix.Raw,hi=prefix.Raw;
            // Conflicting same-timestamp ticks are all included in the bound,
            // not collapsed to an invented point valuation.
            foreach(var e in side.Events(from,through))
            {lo=Math.Min(lo,e.Low);hi=Math.Max(hi,e.High);}
            return (lo/100000m,hi/100000m);
        }
    }

    // Source coverage is reconstructed per actual interval, from the raw
    // official side tapes AND any grid marks the existing valuation can use.
    // No static catalogue of prior book identities is required.
    sealed class NPeakSource(EerInput input,EerProtectionTape tape,bool coveredObservedPrefix=false)
    {
        readonly Dictionary<string,SourceQuote[]> grids=input.Tapes.ToDictionary(x=>x.Name,
            x=>x.Quotes.OrderBy(q=>q.At).ToArray(),StringComparer.Ordinal);
        (decimal Minimum,decimal Maximum)? Range(string symbol,bool bid,long from,long through)
        {
            var raw=tape.CompleteSideRange(symbol,bid,from,through,coveredObservedPrefix);
            if(raw is null)return null;
            decimal lo=raw.Value.Minimum,hi=raw.Value.Maximum;
            if(grids.TryGetValue(symbol,out var rows))
            {
                long first=from-2*EurStep-30000L;
                int left=0,right=rows.Length;
                while(left<right){int mid=left+(right-left)/2;if(rows[mid].At<first)left=mid+1;else right=mid;}
                for(int i=left;i<rows.Length&&rows[i].At<=through;i++)
                {
                    var q=rows[i];decimal price=bid?q.Bid:q.Ask;long stamp=bid?q.BidAt:q.AskAt;
                    if(stamp>q.At||price<=0m)return null;
                    lo=Math.Min(lo,price);hi=Math.Max(hi,price);
                }
            }
            return lo>0m?(lo,hi):null;
        }
        decimal? FxUpper(string asset,long from,long through)
        {
            if(asset=="EUR")return 1m;
            if(!input.Routes.TryGetValue(asset,out var route)||route.Length is <1 or >4)return null;
            string current=asset;decimal rate=1m;
            var seen=new HashSet<string>(StringComparer.Ordinal){asset};
            foreach(var h in route)
            {
                var bid=Range(h.Symbol,true,from,through);var ask=Range(h.Symbol,false,from,through);
                if(bid is null||ask is null||h.BaseAsset==h.QuoteAsset)return null;
                if(h.BaseAsset==current){rate*=Math.Max(bid.Value.Maximum,ask.Value.Maximum);current=h.QuoteAsset;}
                else if(h.QuoteAsset==current){rate/=Math.Min(bid.Value.Minimum,ask.Value.Minimum);current=h.BaseAsset;}
                else return null;
                if(!seen.Add(current))return null;
            }
            return current=="EUR"&&rate>0m?rate:null;
        }
        public NativeModelPeakIntervalReceipt? Bound(NativeFundedLedger ledger,
            IEnumerable<NPlan> plans,IReadOnlyDictionary<string,EerMarket> markets,EerEvidence valuation,
            EerEvidence funding,int debtCount,long from,long through)
        {
            // The alternate registry/market-time fallback is not covered by
            // this adapter; refuse rather than bound a different quote model.
            if(debtCount!=0||valuation.MarketTimeFx||valuation.HeldRegistry is not null||
                valuation.RecoverAlternateOfficialFx||from>=through)return null;
            var held=ledger.PositionSnapshot();
            if(held.Length==0)return null;
            var byId=plans.Where(x=>x.OpenAt>0).ToDictionary(x=>x.Id,StringComparer.Ordinal);
            if(byId.Count!=held.Length)return null;
            var witnesses=new List<NativePeakPositionInterval>();
            try
            {
                foreach(var p in held)
                {
                    if(!byId.TryGetValue(p.Id,out var plan)||plan.Units!=p.Units||plan.FundingThrough!=from||
                        p.EntryPrice is not decimal entry||p.MonetaryDomain!="MODEL_REPLAY"||
                        !markets.TryGetValue(p.Symbol,out var market)||market.Market.DatedDevelopment is not { } terms||
                        !terms.Contract.OriginalBrokerAuthenticated||terms.Contract.ObservedAtUtcMs>from)return null;
                    var price=Range(p.Symbol,p.Side>0,from,through);
                    var fx=FxUpper(terms.Contract.QuoteAsset,from,through);
                    if(price is null||fx is not decimal rate)return null;
                    // The original fully covered envelope remains mandatory. Include any
                    // added point rate in its upper; no new interval coverage is inferred.
                    rate=valuation.IncludeRecoveredFxUpper(terms.Contract.QuoteAsset,from,through,rate);
                    var charges=NativeBrokerContractCosts.ObservedDailySwapChargeClocks(terms.Contract,from,through,
                        p.Side,p.Units,terms.AccountSwapFree,p.EntryAt);
                    if(charges is null)return null;
                    decimal positive=0m;long prior=from;
                    foreach(long charge in charges.OrderBy(x=>x))
                    {
                        if(charge<=prior||charge>through)return null;
                        decimal? amount=Financing(terms,prior,charge,p.Side,p.Units,
                            t=>funding.Charge(p.Symbol,terms.Contract.QuoteAsset,t),p.EntryAt);
                        if(amount is not decimal money)return null;
                        positive+=Math.Max(0m,money);prior=charge;
                    }
                    // Verify the exact aggregate funded interval as well.
                    if(Financing(terms,from,through,p.Side,p.Units,
                        t=>funding.Charge(p.Symbol,terms.Contract.QuoteAsset,t),p.EntryAt) is not decimal aggregate||
                        positive<Math.Max(0m,aggregate))return null;
                    witnesses.Add(new(p.Id,p.Symbol,p.Side,p.Units,entry,p.Side>0?price.Value.Maximum:price.Value.Minimum,
                        rate,positive,NativeActionTargets.Hash(new{input.EvidenceManifestSha256,p.Id,From=from,Through=through,
                            price.Value,Rate=rate,Positive=positive,terms.Digest})));
                }
                return ledger.StageModelPeakInterval(from,through,witnesses.ToArray(),true,input.EvidenceManifestSha256);
            }
            catch(ArgumentException){return null;}
            catch(OverflowException){return null;}
        }
    }
}
