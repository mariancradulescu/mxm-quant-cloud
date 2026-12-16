namespace Mxm.Core;

// Selection-only experiment on a single funded ledger. Costs and risk remain
// in the existing payoff and financeability guards. Resource efficiency
// diversifies a bounded search frontier; final objective is NET lower value,
// never a fixed reward/risk, cost coefficient, or holding-time rule.
public static class NativeResourceFrontier
{
    public sealed record ResourceChoice<T>(T[] Items,decimal ValueEur,decimal MarginEur,
        decimal RiskProxyEur,Dictionary<string,decimal> AlternativeWithoutSymbolEur,int ExploredStates);
    public sealed record ObjectiveBounds(decimal LowerEur,decimal UpperEur,int OracleExpanded,int UnexpandedPrefixes)
    {
        public bool Exact=>LowerEur==UpperEur;
        public decimal GapUpperEur=>UpperEur-LowerEur;
    }
    public sealed record MarginalCertificate(string Symbol,ObjectiveBounds Common,ObjectiveBounds WithoutSymbol,
        decimal MarginalLowerEur,decimal MarginalUpperEur,decimal RetainedAlternativeErrorUpperEur)
    {
        public bool ExactConditionalAdditiveMarginal=>Common.Exact&&WithoutSymbol.Exact;
        public bool RealizablePortfolioValueCertified=>false;
    }
    public sealed record FrontierCertificate(ObjectiveBounds Common,Dictionary<string,MarginalCertificate> Exclusions,
        int OracleStateBudget,bool ActualSearchSelectionUnchanged);
    // Independent finite sequence oracle. For a truncated search, every
    // unexpanded prefix has an admissible upper bound: its NET plus the
    // highest positive NET for each unused symbol, ignoring all constraints.
    // Order-dependent feasibility is evaluated on actual prefixes. Never
    // treat the retained beam's excluded-symbol alternative as an exact price.
    public static FrontierCertificate Certify<T>(IReadOnlyList<T> candidates,Func<T,string> symbol,
        Func<T,decimal> net,Func<T,IReadOnlyList<T>,bool> feasible,ResourceChoice<T> selection,int oracleStateBudget)
    {
        if(oracleStateBudget<0)throw new ArgumentOutOfRangeException(nameof(oracleStateBudget));
        var symbols=candidates.Select(symbol).ToArray();var values=candidates.Select(net).ToArray();
        if(selection.Items.Select(symbol).Distinct(StringComparer.Ordinal).Count()!=selection.Items.Length||
            selection.ValueEur!=selection.Items.Sum(net)||selection.ValueEur<0m)
            throw new ArgumentException("RESOURCE_CERTIFICATE_SELECTION_IDENTITY");
        ObjectiveBounds Solve(string? excluded,decimal witnessedLower)
        {
            var eligible=Enumerable.Range(0,candidates.Count).Where(i=>values[i]>0m&&symbols[i]!=excluded).ToArray();
            var maxima=eligible.GroupBy(i=>symbols[i],StringComparer.Ordinal)
                .ToDictionary(g=>g.Key,g=>g.Max(i=>values[i]),StringComparer.Ordinal);
            decimal Bound(int[] indices,decimal value)
            {
                var used=indices.Select(i=>symbols[i]).ToHashSet(StringComparer.Ordinal);
                return value+maxima.Where(x=>!used.Contains(x.Key)).Sum(x=>x.Value);
            }
            var stack=new Stack<(int[] Indices,decimal Value,decimal Upper)>();
            stack.Push((Array.Empty<int>(),0m,maxima.Values.Sum()));
            decimal lower=witnessedLower;int expanded=0;
            while(stack.Count>0&&expanded<oracleStateBudget)
            {
                var state=stack.Pop();
                if(state.Upper<=lower)continue;
                expanded++;
                var prefix=state.Indices.Select(i=>candidates[i]).ToArray();
                var used=state.Indices.Select(i=>symbols[i]).ToHashSet(StringComparer.Ordinal);
                foreach(int i in eligible.Reverse())
                {
                    if(used.Contains(symbols[i])||!feasible(candidates[i],prefix))continue;
                    var indices=state.Indices.Append(i).ToArray();decimal value=state.Value+values[i];
                    lower=Math.Max(lower,value);
                    decimal upper=Bound(indices,value);
                    if(upper>lower)stack.Push((indices,value,upper));
                }
            }
            decimal upperBound=Math.Max(lower,stack.Select(x=>x.Upper).DefaultIfEmpty(lower).Max());
            return new(lower,upperBound,expanded,stack.Count);
        }
        var common=Solve(null,selection.ValueEur);
        var alternatives=new Dictionary<string,MarginalCertificate>(StringComparer.Ordinal);
        foreach(string name in selection.Items.Select(symbol))
        {
            if(!selection.AlternativeWithoutSymbolEur.TryGetValue(name,out decimal retained)||retained<0m||retained>selection.ValueEur)
                throw new ArgumentException("RESOURCE_CERTIFICATE_RETAINED_ALTERNATIVE");
            var without=Solve(name,retained);
            // V* >= V_without. The lower/upper gap remains valid even when
            // the two bounded searches have different unexplored branches.
            alternatives.Add(name,new(name,common,without,Math.Max(0m,common.LowerEur-without.UpperEur),
                Math.Max(0m,common.UpperEur-without.LowerEur),without.UpperEur-retained));
        }
        return new(common,alternatives,oracleStateBudget,true);
    }
    // Bounded non-additive search on ONE fixed scenario population and objective.
    // Unknown objective is not zero. Never prune on a prefix's standalone
    // value: complementary positions may improve the joint objective.
    public sealed record JointMarginal(int CandidateIndex,decimal? WithWitness,decimal? WithoutWitness,
        decimal? ExactDifference,bool WithFeasibleWitness,int[]? WithIndices,int[]? WithoutIndices);
    public sealed record JointChoice(int[]? Indices,decimal? WitnessValue,int Visited,int UnknownValues,
        bool EnumerationComplete,bool ObjectiveComplete,JointMarginal[] Marginals,
        bool Canonical,int Generated,int BudgetOmitted,int PeakQueued,int DistinctVisited,int IneligibleValues);
    public static (decimal Lower,decimal Upper) JointDifferenceBounds(decimal withLower,decimal withUpper,
        decimal withoutLower,decimal withoutUpper)
    {
        if(withLower>withUpper||withoutLower>withoutUpper)throw new ArgumentException("JOINT_BOUND_ORDER");
        return (withLower-withoutUpper,withUpper-withoutLower);
    }
    public static JointChoice SearchJoint<T>(IReadOnlyList<T> candidates,Func<T,string> symbol,
        Func<T,IReadOnlyList<T>,bool> feasible,Func<IReadOnlyList<T>,decimal?> objective,int stateBudget,
        bool permutationInvariant=false,Func<IReadOnlyList<T>,bool>? witnessAllowed=null)
    // Canonical enumeration requires BOTH order invariance and prefix-hereditary feasibility.
    // The caller must establish these properties; never use for nonhereditary final-only constraints.
    {
        if(stateBudget<1)throw new ArgumentOutOfRangeException(nameof(stateBudget));
        var symbols=candidates.Select(symbol).ToArray();
        var queue=new Queue<int[]>();queue.Enqueue(Array.Empty<int>());
        decimal? best=null;int[]? chosen=null;
        var with=new decimal?[candidates.Count];var without=new decimal?[candidates.Count];
        var seenWith=new bool[candidates.Count];
        var withIndices=new int[]?[candidates.Count];var withoutIndices=new int[]?[candidates.Count];
        int visited=0,unknown=0,generated=1,omitted=0,peakQueued=1,ineligible=0;
        var distinct=new HashSet<string>(StringComparer.Ordinal);
        while(queue.Count>0&&visited<stateBudget)
        {
            var indices=queue.Dequeue();visited++;
            distinct.Add(string.Join(",",indices.OrderBy(i=>i)));
            var items=indices.Select(i=>candidates[i]).ToArray();
            var used=indices.ToHashSet();
            foreach(int i in indices)seenWith[i]=true;
            if(objective(items) is decimal score)
            {
                if(witnessAllowed is not null&&!witnessAllowed(items))ineligible++;
                else
                {
                if(best is null||score>best.Value){best=score;chosen=indices;}
                for(int i=0;i<candidates.Count;i++)
                {
                    var values=used.Contains(i)?with:without;
                    if(values[i] is null||score>values[i]!.Value)
                    {
                        values[i]=score;
                        (used.Contains(i)?withIndices:withoutIndices)[i]=indices;
                    }
                }
                }
            }
            else unknown++;
            var usedSymbols=indices.Select(i=>symbols[i]).ToHashSet(StringComparer.Ordinal);
            for(int i=permutationInvariant&&indices.Length>0?indices[^1]+1:0;i<candidates.Count;i++)
                if(!usedSymbols.Contains(symbols[i])&&feasible(candidates[i],items))
                {
                    generated++;
                    if(visited+queue.Count<stateBudget)queue.Enqueue(indices.Append(i).ToArray());
                    else omitted++;
                }
            peakQueued=Math.Max(peakQueued,queue.Count);
        }
        bool complete=queue.Count==0&&omitted==0,exact=complete&&unknown==0;
        return new(chosen,best,visited,unknown,complete,exact,
            Enumerable.Range(0,candidates.Count).Select(i=>new JointMarginal(i,with[i],without[i],
                exact&&with[i].HasValue&&without[i].HasValue?with[i]!.Value-without[i]!.Value:null,seenWith[i],withIndices[i],withoutIndices[i])).ToArray(),
            permutationInvariant,generated,omitted,peakQueued,distinct.Count,ineligible);
    }
    sealed record State(int[] Indices,decimal Value,decimal Margin,decimal Risk)
    {
        public string Key { get; }=string.Join(",",Indices);
    }
    public static ResourceChoice<T> Search<T>(IReadOnlyList<T> candidates,Func<T,string> symbol,
        Func<T,decimal> net,Func<T,decimal> margin,Func<T,decimal> risk,
        Func<T,IReadOnlyList<T>,bool> feasible,int width,bool forceGeneral=false,Func<T,decimal>? capitalHours=null)
    {
        if(width<1)throw new ArgumentOutOfRangeException(nameof(width));
        var values=candidates.Select(net).ToArray();
        var margins=candidates.Select(margin).ToArray();
        var risks=candidates.Select(risk).ToArray();
        var symbols=candidates.Select(symbol).ToArray();
        var hours=capitalHours is null?null:candidates.Select(capitalHours).ToArray();
        if(hours is not null&&Enumerable.Range(0,hours.Length).Any(i=>values[i]>0m&&hours[i]<=0m))throw new ArgumentException("RESOURCE_FRONTIER_CAPITAL_HOURS");
        if(margins.Any(x=>x<=0m)||risks.Any(x=>x<=0m))throw new ArgumentException("RESOURCE_FRONTIER_CAPACITY");
        // Exact certificate: with at most one positive symbol every feasible
        // sequence has length <=1. General search cannot discover a longer set.
        // Keep original order, risk/margin tie-breaks, feasibility and trace counts.
        if(!forceGeneral&&Enumerable.Range(0,candidates.Count).Where(i=>values[i]>0m)
            .Select(i=>symbols[i]).Distinct(StringComparer.Ordinal).Take(2).Count()<=1)
        {
            int winner=-1,count=0;
            var noPrefix=Array.Empty<T>();
            for(int i=0;i<candidates.Count;i++)
            {
                if(values[i]<=0m||!feasible(candidates[i],noPrefix))continue;
                count++;
                if(winner<0||values[i]>values[winner]||values[i]==values[winner]&&
                    (risks[i]<risks[winner]||risks[i]==risks[winner]&&margins[i]<margins[winner]))winner=i;
            }
            return winner<0?new(noPrefix,0m,0m,0m,new(StringComparer.Ordinal),count):
                new(new[]{candidates[winner]},values[winner],margins[winner],risks[winner],
                    new(StringComparer.Ordinal){{symbols[winner],0m}},count);
        }
        var empty=new State(Array.Empty<int>(),0m,0m,0m);
        State best=empty;
        var beam=new[]{empty};
        var retained=new List<State>{empty};
        int explored=0;
        string Key(State s)=>s.Key;
        bool Better(State a,State b)=>a.Value>b.Value||a.Value==b.Value&&
            (a.Risk<b.Risk||a.Risk==b.Risk&&a.Margin<b.Margin);
        while(beam.Length>0)
        {
            var next=new List<State>();
            foreach(var state in beam)
            {
                var items=state.Indices.Select(i=>candidates[i]).ToArray();
                var used=state.Indices.Select(i=>symbols[i]).ToHashSet(StringComparer.Ordinal);
                for(int i=0;i<candidates.Count;i++)
                {
                    if(values[i]<=0m||used.Contains(symbols[i])||!feasible(candidates[i],items))continue;
                    var child=new State(state.Indices.Append(i).ToArray(),state.Value+values[i],
                        state.Margin+margins[i],state.Risk+risks[i]);
                    explored++;next.Add(child);
                    if(Better(child,best))best=child;
                }
            }
            if(next.Count==0)break;
            // Do not collapse distinct orderings: feasibility of a next
            // candidate depends on the actual prefix and its correlated risk.
            // Keep the same total width as the registered control.
            var lanes=new List<State[]>{
                next.OrderByDescending(s=>s.Value).ThenBy(s=>s.Risk).ThenBy(s=>s.Margin).ThenBy(Key,StringComparer.Ordinal).ToArray(),
                next.OrderByDescending(s=>s.Value/s.Margin).ThenByDescending(s=>s.Value).ThenBy(Key,StringComparer.Ordinal).ToArray(),
                next.OrderByDescending(s=>s.Value/s.Risk).ThenByDescending(s=>s.Value).ThenBy(Key,StringComparer.Ordinal).ToArray()};
            // Optional causal occupancy lane diversifies search only; no second deduction from NET.
            if(hours is not null)lanes.Add(next.OrderByDescending(s=>s.Value/s.Indices.Sum(i=>hours[i])).ThenByDescending(s=>s.Value).ThenBy(Key,StringComparer.Ordinal).ToArray());
            var chosen=new List<State>();var seen=new HashSet<string>(StringComparer.Ordinal);
            var cursor=new int[lanes.Count];
            while(chosen.Count<width)
            {
                bool added=false;
                for(int lane=0;lane<lanes.Count&&chosen.Count<width;lane++)
                {
                    while(cursor[lane]<lanes[lane].Length)
                    {
                        var s=lanes[lane][cursor[lane]++];
                        if(!seen.Add(Key(s)))continue;
                        chosen.Add(s);added=true;break;
                    }
                }
                if(!added)break;
            }
            beam=chosen.ToArray();retained.AddRange(beam);
        }
        // Feasible alternatives among retained prefixes, NOT a global optimum
        // or a counterfactual execution. The empty set is always available.
        var alternatives=best.Indices.Select(i=>symbols[i]).Distinct(StringComparer.Ordinal)
            .ToDictionary(s=>s,s=>retained.Where(x=>x.Indices.All(i=>symbols[i]!=s)).Max(x=>x.Value),StringComparer.Ordinal);
        return new(best.Indices.Select(i=>candidates[i]).ToArray(),best.Value,best.Margin,best.Risk,alternatives,explored);
    }
}
