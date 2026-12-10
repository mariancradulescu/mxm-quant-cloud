using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    // Same native scenario fit and projection used by the frozen adaptive combined
    // policy. Only mature original complete/unambiguous trigger-fill facts enter.
    // Projection is a conditional price-cost floor, never a guaranteed loss bound.
    sealed class V3StopReserveEvidence
    {
        readonly string source;
        readonly NativeStopQuoteWitness[] witnesses;
        readonly Dictionary<(string,int),NativeStopQuoteWitness[]> bank;
        readonly Dictionary<(string,int,int),NativeStopQuoteSupport?> cache=new();
        long clock,entryCalls,entrySupported,heldCalls,heldSupported;
        decimal maxEntry,maxHeld;
        V3StopReserveEvidence(string source,NativeStopQuoteWitness[] witnesses)
        {
            this.source=source;this.witnesses=witnesses;
            bank=witnesses.GroupBy(w=>(w.Symbol,w.Side)).ToDictionary(g=>g.Key,g=>g.ToArray());
        }
        public static V3StopReserveEvidence Load(string root,Dictionary<string,string> indices,string label,string source)
        {
            using var baseline=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"summary.json")));
            if(baseline.RootElement.GetProperty("Study").GetString()!=AdaptiveDomainStudy||
                baseline.RootElement.GetProperty("Sources").EnumerateArray().Single(x=>x.GetProperty("Source").GetString()==label)
                    .GetProperty("SourceSha256").GetString()!=source)
                throw new InvalidDataException("V3_STOP_SOURCE_IDENTITY");
            string directory=Path.Combine(root,label);
            if(!indices.TryGetValue(label,out var index)||FactorialFileSha(Path.Combine(directory,"stop-witnesses-index.json"))!=index)
                throw new InvalidDataException("V3_STOP_WITNESS_INDEX");
            var rows=XFrozenRows(directory,"stop-witnesses").Select(j=>j.Deserialize<NativeStopQuoteWitness>(Json)
                ??throw new InvalidDataException("V3_STOP_WITNESS")).ToArray();
            if(rows.Length==0||rows.Any(w=>w.SourceIdentity!=source||!NativeStopQuoteScenarioRisk.ModelWitness(w)))
                throw new InvalidDataException("V3_STOP_WITNESS_DOMAIN");
            return new(source,rows);
        }
        NativeStopQuoteSupport? Fit(string symbol,int side,int cost,long at)
        {
            if(clock!=at){cache.Clear();clock=at;}
            var key=(symbol,side,cost);
            if(!cache.TryGetValue(key,out var fit))cache.Add(key,fit=NativeStopQuoteScenarioRisk.Fit(
                bank.GetValueOrDefault((symbol,side))??Array.Empty<NativeStopQuoteWitness>(),source,symbol,side,cost,at,true));
            return fit;
        }
        public decimal? Held(NativeRemainingMoneyState state,decimal stop,int cost)
        {
            heldCalls++;var p=state.Position;var fit=Fit(p.Symbol,p.Side,cost,state.DecisionAt);
            var value=fit is null?null:NativeStopQuoteScenarioRisk.Project(state with {EvidenceIdentity=source},stop,fit,null,null)?.PriceCostDownside;
            if(value.HasValue){heldSupported++;maxHeld=Math.Max(maxHeld,value.Value);}
            return value;
        }
        public decimal? Entry(NRow row,LedgerQuote q,decimal slip,decimal units,decimal stop,int cost)
        {
            entryCalls++;int side=row.Forecast.Geometry.Side;
            if(side*((side>0?q.Bid:q.Ask)-stop)<=0m)return null;
            var fit=Fit(row.Symbol,side,cost,q.At);if(fit is null)return null;
            decimal ep=NativeExecutableEconomics.EntryPrice(q,side,slip);
            var p=new LedgerPosition("PROJECTION",row.Symbol,side,units,ep,q.At,0m,q.MarginPerUnit,slip,q,0m);
            var state=new NativeRemainingMoneyState(p,q,q.At,q.At,source,units,units);
            var projection=NativeStopQuoteScenarioRisk.Project(state,stop,fit,null,null);
            if(projection is null)return null;
            decimal value=Math.Max(0m,-NativeExecutableEconomics.EstimateNet(q,q,side,units,ep,
                side>0?q.Bid:q.Ask,q.LiquidationSlippagePerSide??0m)+projection.PriceCostDownside);
            entrySupported++;maxEntry=Math.Max(maxEntry,value);return value;
        }
        public object Receipt()=>new{SourceSha256=source,WitnessRows=witnesses.Length,
            EntryCalls=entryCalls,EntrySupported=entrySupported,HeldCalls=heldCalls,HeldSupported=heldSupported,
            MaximumEntryFloor=maxEntry,MaximumHeldFloor=maxHeld,GuaranteedStopBound=false,
            FundingDebitCeilingCertified=false,AdditionalPriceCostFloorOnly=true};
    }
}
