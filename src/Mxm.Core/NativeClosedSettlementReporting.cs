using System.Globalization;
using System.Numerics;
namespace Mxm.Core;

// Decimal has 96 significant coefficient bits and a scale of at most 28.
// Reporting must not equate addition after regrouping with ledger-order
// addition. Retain all exact atoms and expose the computed arithmetic
// residues, without changing any settlement, risk, or execution amount.
public static class NativeExactMonetarySum
{
    internal static BigInteger Atom(decimal value)
    {
        int[] bits=decimal.GetBits(value);
        BigInteger n=(BigInteger)(uint)bits[0]+((BigInteger)(uint)bits[1]<<32)+((BigInteger)(uint)bits[2]<<64);
        n*=BigInteger.Pow(10,28-((bits[3]>>16)&255));
        return bits[3]<0?-n:n;
    }
    internal static BigInteger Atoms(IEnumerable<decimal> values)=>values.Aggregate(BigInteger.Zero,(a,x)=>a+Atom(x));
    internal static string Text(BigInteger n)
    {
        string s=BigInteger.Abs(n).ToString(CultureInfo.InvariantCulture).PadLeft(29,'0');
        return (n.Sign<0?"-":"")+s[..^28]+"."+s[^28..];
    }
    public static string Sum(IEnumerable<decimal> values)=>Text(Atoms(values));
}
public sealed record NativeClosedReportGroup(string Key,int Fragments,int CompleteEpisodes,decimal GrossEur,
    decimal ConditionalReconciledNetEur,string ExactFragmentNetEur,string ExactGrossEur);
public sealed record NativeClosedReportReconciliation(decimal LedgerNetEur,decimal CanonicalLedgerOrderNetEur,
    decimal LegacyGroupedNetEur,string LegacyGroupedMinusLedgerEur,string ExactLedgerAtomNetEur,
    string ExactReconciledAtomNetEur,string ExactReconciledPropertyNetEur,string LedgerOrderRoundingEur,
    string AllocationArithmeticDifferenceEur,string FragmentPropertyRoundingEur,string GroupAdditionRoundingEur,
    int Fragments,int CompleteEpisodes,NativeClosedReportGroup[] Groups);
public sealed partial class NativeFundedLedger
{
    // Common reporting primitive. Exact partition of original ledger
    // fragments, canonical ledger-order readback, and explicit exact residue.
    // A changed/missing fragment is not an allowed rounding difference.
    public NativeClosedReportReconciliation ClosedReport(Func<LedgerClosedFragment,string> key)
    {
        var original=state.Closed.ToArray();
        var grouped=original.GroupBy(x=>x.PositionId,StringComparer.Ordinal).ToArray();
        var byPosition=grouped.ToDictionary(g=>g.Key,g=>new Queue<LedgerReconciledFragment>(
            ReconciledFragments(g.Key,state.Clock)),StringComparer.Ordinal);
        var ordered=original.Select(f=>
        {
            var q=byPosition[f.PositionId];
            if(q.Count==0)throw new InvalidOperationException("CLOSED_REPORT_FRAGMENT_MISSING");
            var x=q.Dequeue();
            if(x.Original!=f)throw new InvalidOperationException("CLOSED_REPORT_FRAGMENT_IDENTITY");
            return x;
        }).ToArray();
        if(byPosition.Values.Any(q=>q.Count!=0))throw new InvalidOperationException("CLOSED_REPORT_EXTRA_FRAGMENT");
        var canonical=original.Select(f=>f.NetEur).Concat((state.ClosedFunding??new())
            .Select(f=>AllocatedFunding(f,ClosedUnitsSince(f)))).ToArray();
        decimal canonicalNet=canonical.Aggregate(0m,(a,x)=>a+x);
        if(canonicalNet!=closedNetEur)throw new InvalidOperationException("CLOSED_REPORT_LEDGER_ORDER_READBACK");
        // The original annual source report summed source groups in ordinal key order.
        // Preserve that outer order as well as the original position order within each group.
        var rows=ordered.GroupBy(x=>key(x.Original),StringComparer.Ordinal)
            .OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>
        {
            var parts=g.Select(x=>x.Original).ToArray();
            // Reproduce former per-position summation inside each source.
            var oldOrder=g.GroupBy(x=>x.Original.PositionId,StringComparer.Ordinal).SelectMany(x=>x).ToArray();
            return (Group:new NativeClosedReportGroup(g.Key,parts.Length,parts.Count(x=>x.CompletesRoundTrip),
                parts.Sum(x=>x.GrossEur),oldOrder.Sum(x=>x.NetEur),
                NativeExactMonetarySum.Sum(g.Select(x=>x.NetEur)),NativeExactMonetarySum.Sum(parts.Select(x=>x.GrossEur))),
                Exact:NativeExactMonetarySum.Atoms(g.Select(x=>x.NetEur)));
        }).ToArray();
        var property=NativeExactMonetarySum.Atoms(ordered.Select(x=>x.NetEur));
        if(rows.Aggregate(BigInteger.Zero,(a,x)=>a+x.Exact)!=property||
            rows.Sum(x=>x.Group.Fragments)!=original.Length||
            rows.Sum(x=>x.Group.CompleteEpisodes)!=completeRoundTrips)
            throw new InvalidOperationException("CLOSED_REPORT_EXACT_PARTITION");
        var atoms=NativeExactMonetarySum.Atoms(canonical);
        var allocated=NativeExactMonetarySum.Atoms(ordered.SelectMany(x=>new[]{x.Original.NetEur,x.SignedLateFundingEur}));
        decimal legacy=rows.Sum(x=>x.Group.ConditionalReconciledNetEur);
        var ledgerAtom=NativeExactMonetarySum.Atom(closedNetEur);
        var legacyAtom=NativeExactMonetarySum.Atom(legacy);
        return new(closedNetEur,canonicalNet,legacy,NativeExactMonetarySum.Text(legacyAtom-ledgerAtom),
            NativeExactMonetarySum.Text(atoms),NativeExactMonetarySum.Text(allocated),NativeExactMonetarySum.Text(property),
            NativeExactMonetarySum.Text(ledgerAtom-atoms),NativeExactMonetarySum.Text(allocated-atoms),
            NativeExactMonetarySum.Text(property-allocated),NativeExactMonetarySum.Text(legacyAtom-property),
            original.Length,completeRoundTrips,rows.Select(x=>x.Group).ToArray());
    }
}
