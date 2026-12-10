using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Mxm.Core;

public sealed record NativeCommonBookTerminalEvidence(long At,long MaximumMarkAgeMs,string EventChainHash,
    LedgerPosition[] Held,LedgerEvent[] Pending,LedgerQuote[] Marks,LedgerEvent[] MonetaryFacts);

public sealed partial class NativeFundedLedger
{
    internal NativeCommonBookTerminalEvidence CommonBookTerminalEvidence(LedgerEvent[] monetaryFacts)
        =>new(state.Clock,maximumStalenessMs,state.EventChainHash,state.Positions.Values.ToArray(),
            state.Pending.Values.ToArray(),state.Quotes.Values.ToArray(),monetaryFacts);
}

public static partial class NativeCommonBookFitness
{
    // Independent terminal arithmetic: a count of residual positions does not
    // prove their units, costs, financing, floating money or margin. No extra
    // mark is created, and no existing freshness rule is relaxed here.
    internal static string[] ReconcileTerminal(NativeCommonBookFitnessInput input,
        NativeCommonBookFitnessRequest request,decimal closedNet)
    {
        if(input.TerminalMoney is not {} evidence)return new[]{"TERMINAL_INDIVIDUAL_MONETARY_EVIDENCE_UNAVAILABLE"};
        var errors=new List<string>();const decimal tolerance=.000000001m;
        if(evidence.At<request.From||evidence.At>=request.To||evidence.MaximumMarkAgeMs<0||
            evidence.EventChainHash!=input.Book.EventChainHash||evidence.Held.Length!=input.Book.OpenPositions||
            evidence.Pending.Length!=input.Book.PendingIntents||
            evidence.Held.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=evidence.Held.Length||
            evidence.Pending.Select(x=>x.PositionId).Distinct(StringComparer.Ordinal).Count()!=evidence.Pending.Length||
            evidence.Marks.Select(x=>x.Symbol).Distinct(StringComparer.Ordinal).Count()!=evidence.Marks.Length)
            return new[]{"TERMINAL_MONETARY_ROSTER_OR_CLOCK_MISMATCH"};
        var facts=evidence.MonetaryFacts;
        if(facts.Select(x=>x.EventId).Distinct(StringComparer.Ordinal).Count()!=facts.Length||
            facts.Any(x=>x.Kind is not ("OPEN_FILL" or "CLOSE_FILL" or "FINANCING" or "CLOSED_FUNDING_SETTLEMENT")||
                x.At<request.From||x.At>evidence.At||x.AvailableAt>x.At)||
            facts.Zip(facts.Skip(1)).Any(x=>x.First.At>x.Second.At)||
            JsonSerializer.Serialize(facts.Where(x=>x.Kind is "OPEN_FILL" or "CLOSE_FILL"))!=
                JsonSerializer.Serialize(input.AppliedFillFacts))
            return new[]{"TERMINAL_MONETARY_FACT_ORDER_OR_IDENTITY_MISMATCH"};
        var held=evidence.Held.ToDictionary(x=>x.Id,StringComparer.Ordinal);
        var marks=evidence.Marks.ToDictionary(x=>x.Symbol,StringComparer.Ordinal);
        var fragments=(input.ClosedFragments??Array.Empty<LedgerClosedFragment>()).ToLookup(x=>x.PositionId,StringComparer.Ordinal);
        var funding=input.ClosedFunding??Array.Empty<LedgerClosedFundingSettlement>();
        var residual=new Dictionary<string,(LedgerEvent Open,decimal Units,decimal Fee,decimal Financing)>(StringComparer.Ordinal);
        foreach(var fact in facts)
        {
            if(fact.Kind=="OPEN_FILL")
            {
                if(!residual.TryAdd(fact.PositionId,(fact,fact.Units,fact.FeeEur,0m)))
                    errors.Add("TERMINAL_DUPLICATE_ORIGINAL_OPEN");
                continue;
            }
            if(fact.Kind=="CLOSED_FUNDING_SETTLEMENT")
            {
                var matching=funding.Where(x=>x.EventId==fact.EventId).ToArray();
                if(matching.Length!=1||matching[0].SignedDeltaEur!=fact.SignedFinancingEur||
                    matching[0].PositionId!=fact.PositionId||matching[0].PostedAt!=fact.At||
                    matching[0].AvailableAt!=fact.AvailableAt||matching[0].ThroughInclusive!=fact.CalibratedThrough||
                    matching[0].FromExclusive!=fact.FundingFromExclusive)
                    errors.Add("TERMINAL_LATE_FUNDING_FACT_MISMATCH");
                continue;
            }
            if(!residual.TryGetValue(fact.PositionId,out var p)||p.Units<=0||
                fact.Symbol!=p.Open.Symbol||fact.Side!=p.Open.Side)
            {errors.Add("TERMINAL_RESIDUAL_FACT_BINDING_MISMATCH");continue;}
            if(fact.Kind=="FINANCING")residual[fact.PositionId]=(p.Open,p.Units,p.Fee,p.Financing+fact.SignedFinancingEur);
            else if(fact.Units<=0||fact.Units>p.Units)errors.Add("TERMINAL_RESIDUAL_CLOSE_VOLUME_MISMATCH");
            else
            {
                decimal fraction=fact.Units/p.Units;
                residual[fact.PositionId]=(p.Open,p.Units-fact.Units,p.Fee-p.Fee*fraction,p.Financing-p.Financing*fraction);
            }
        }
        if(!residual.Where(x=>x.Value.Units>0).Select(x=>x.Key).ToHashSet(StringComparer.Ordinal).SetEquals(held.Keys))
            errors.Add("TERMINAL_HELD_IDENTITY_ROSTER_MISMATCH");
        decimal booked=0m,floating=0m,margin=0m,pendingMargin=0m;
        LedgerQuote? Quote(string symbol)
        {
            if(!marks.TryGetValue(symbol,out var q)||q.At>evidence.At||evidence.At-q.At>evidence.MaximumMarkAgeMs||
                q.Bid<=0||q.Ask<q.Bid||q.EurCredit<=0||q.EurDebit<q.EurCredit||q.MarginPerUnit<=0||
                q.ExitFeePerUnit<0||q.ExitFeeFloor<0||q.SellFeePerUnit is <0||q.LiquidationSlippagePerSide is <0)
            {errors.Add("TERMINAL_EXECUTABLE_MARK_OR_CONVERSION_UNKNOWN");return null;}
            return q;
        }
        foreach(var p in evidence.Held)
        {
            if(!residual.TryGetValue(p.Id,out var expected)||p.MonetaryDomain!="MODEL_REPLAY"||
                p.Symbol!=expected.Open.Symbol||p.Side!=expected.Open.Side||p.Units!=expected.Units||p.Units<=0||
                p.EntryAt!=expected.Open.At||p.EntryPrice!=expected.Open.ExecutionPrice||p.EntryPrice is null or <=0||
                Math.Abs(p.EntryFeeRemaining-expected.Fee)>tolerance||Math.Abs(p.FinancingRemaining-expected.Financing)>tolerance||
                p.EntryConversionRemaining!=0||p.MarginPerUnit!=expected.Open.MarginPerUnit||
                p.SlippagePerSide!=expected.Open.SlippagePerSide||p.SlippagePerSide<0)
            {errors.Add("TERMINAL_INDIVIDUAL_HELD_MONEY_MISMATCH");continue;}
            decimal late=0m;
            foreach(var f in funding.Where(x=>x.PositionId==p.Id))
            {
                decimal closed=fragments[p.Id].Where(x=>x.ClosedAt>=f.ThroughInclusive).Sum(x=>x.Units);
                if(f.PostedAt>evidence.At||f.Units<=0||closed+p.Units!=f.Units)
                {errors.Add("TERMINAL_HELD_LATE_FUNDING_ALLOCATION_MISMATCH");continue;}
                late+=f.SignedDeltaEur-f.SignedDeltaEur*(closed/f.Units);
            }
            booked+=p.FinancingRemaining-p.EntryFeeRemaining-p.EntryConversionRemaining+late;
            var q=Quote(p.Symbol);if(q is null)continue;
            decimal slip=q.LiquidationSlippagePerSide??p.SlippagePerSide;
            decimal exit=p.Side>0?q.Bid-slip:q.Ask+slip;
            decimal movement=p.Side*p.Units*(exit-p.EntryPrice!.Value);
            decimal fee=Math.Max((p.Side>0?(q.SellFeePerUnit??q.ExitFeePerUnit):q.ExitFeePerUnit)*p.Units,q.ExitFeeFloor);
            floating+=movement*(movement>=0?q.EurCredit:q.EurDebit)-fee;
            margin+=p.Units*Math.Max(p.MarginPerUnit,q.MarginPerUnit);
        }
        foreach(var pending in evidence.Pending)
        {
            if(pending.At>evidence.At||pending.AvailableAt>pending.At||pending.Units<=0||pending.Side is not (1 or -1))
            {errors.Add("TERMINAL_PENDING_IDENTITY_MISMATCH");continue;}
            if(pending.Kind=="REQUEST_CLOSE")
            {
                if(!held.TryGetValue(pending.PositionId,out var position)||position.Symbol!=pending.Symbol||
                    position.Side!=pending.Side||pending.Units>position.Units)errors.Add("TERMINAL_PENDING_CLOSE_BINDING_MISMATCH");
                continue; // Requesting a close does not release held margin.
            }
            if(pending.Kind!="REQUEST_OPEN"||held.ContainsKey(pending.PositionId)||pending.MarginPerUnit<=0)
            {errors.Add("TERMINAL_PENDING_OPEN_BINDING_MISMATCH");continue;}
            var q=Quote(pending.Symbol);if(q is not null)pendingMargin+=pending.Units*Math.Max(pending.MarginPerUnit,q.MarginPerUnit);
        }
        decimal cash=input.InitialCapitalEur+closedNet+booked,equity=cash+floating;
        if(Math.Abs(cash-input.Book.CashEur)>tolerance)errors.Add("TERMINAL_CASH_WITH_RESIDUAL_MONEY_MISMATCH");
        if(input.Book.LiquidationEquityEur is not decimal actualEquity||Math.Abs(equity-actualEquity)>tolerance||
            input.Book.UsedMarginEur is not decimal actualMargin||Math.Abs(margin-actualMargin)>tolerance||
            input.Book.FreeMarginEur is not decimal free||Math.Abs(equity-margin-free)>tolerance)
            errors.Add("TERMINAL_LIQUIDATION_EQUITY_OR_MARGIN_MISMATCH");
        if(equity<=0||margin+pendingMargin>equity*NativePendingCapitalGate.MaximumMarginFraction)
            errors.Add("TERMINAL_HELD_PENDING_CAPITAL_LIMIT");
        var terminal=input.Curve.LastOrDefault(x=>x.At==evidence.At)?.FundingCapital;
        if(terminal is not null&&(terminal.HeldMarginEur!=margin||terminal.PendingOpenMarginEur!=pendingMargin))
            errors.Add("TERMINAL_HELD_PENDING_COMMITMENT_MISMATCH");
        return errors.Distinct(StringComparer.Ordinal).ToArray();
    }
}
