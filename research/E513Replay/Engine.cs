using Mxm.Core;

namespace Mxm.E513Replay;

public static class Engine
{
    public static LedgerQuote ToLedger(Q q, string symbol) =>
        new(symbol, q.At, q.Bid, q.Ask, q.EurCredit, q.EurDebit, q.FeePerUnit, q.FeeFloor, 0m)
        { LiquidationSlippagePerSide = q.SlippagePerSide, SellFeePerUnit = q.SellFeePerUnit };

    // m5 / A6: SellFeePerUnit < 0 => cotatie invalida, ca in LedgerQuote.HasExecutableMonetaryOperands (NativeFundedLedger.cs L20).
    public static bool Valid(Q q) => q.Bid > 0m && q.Ask >= q.Bid && q.FxValid && q.EurCredit > 0m && q.EurDebit >= q.EurCredit
        && q.SellFeePerUnit is not < 0m;

    public static decimal EntryPrice(Cycle c) =>
        c.EntryPrice ?? NativeExecutableEconomics.EntryPrice(ToLedger(c.EntryQuote, c.Symbol), c.Side, c.EntryQuote.SlippagePerSide);

    // Valuare de iesire la o cotatie: primitive Mxm.Core (ClosedPriceMoney + EstimateNetOrUnknown).
    public static Money? Value(Cycle c, decimal units, Q exit, decimal swap)
    {
        if (!Valid(exit) || !Valid(c.EntryQuote)) return null;
        var e = ToLedger(c.EntryQuote, c.Symbol);
        var x = ToLedger(exit, c.Symbol);
        decimal ep = EntryPrice(c);
        decimal exitSide = c.Side > 0 ? exit.Bid : exit.Ask;
        decimal? xp = NativeExecutableEconomics.ExecutableExitPriceOrUnknown(exitSide, c.Side, exit.SlippagePerSide);
        if (xp is null) return null;
        (decimal Gross, decimal Spread, decimal Slippage, decimal Conversion, decimal Converted) m;
        decimal? net;
        try
        {
            m = NativeExecutableEconomics.ClosedPriceMoney(e, x, c.Side, units, ep, xp.Value, c.EntryQuote.SlippagePerSide, exit.SlippagePerSide);
            net = NativeExecutableEconomics.EstimateNetOrUnknown(e, x, c.Side, units, ep, exitSide, exit.SlippagePerSide);
        }
        catch (ArgumentException) { return null; }
        if (net is null) return null;
        // Comisionul: primitiva Mxm.Core NativeFundedLedger.Fee (intrare pe latura pozitiei, iesire pe latura opusa).
        decimal fees = NativeFundedLedger.Fee(e, units, c.Side) + NativeFundedLedger.Fee(x, units, -c.Side);
        return new Money
        {
            Gross = m.Gross, Spread = m.Spread, Slippage = m.Slippage, Conversion = m.Conversion,
            Commissions = fees, Swap = swap, Net = net.Value + swap,
        };
    }

    public static Money Sum(IEnumerable<Money> xs)
    {
        var r = new Money();
        foreach (var m in xs) { r.Gross += m.Gross; r.Spread += m.Spread; r.Slippage += m.Slippage; r.Conversion += m.Conversion; r.Commissions += m.Commissions; r.Swap += m.Swap; r.Net += m.Net; }
        return r;
    }

    public static Q? FirstValidAtOrAfter(Cycle c, long at)
    {
        foreach (var q in c.Quotes) if (q.At >= at && Valid(q)) return q;
        return null;
    }

    public static Q? LastValidAtOrBefore(Cycle c, long at)
    {
        Q? last = null;
        foreach (var q in c.Quotes) { if (q.At > at) break; if (Valid(q)) last = q; }
        return last;
    }

    public static string Group(Cycle c) => c.TerminalReason switch
    {
        "FORECAST_MONETARY_TARGET_REACHED" => "G_TGT",
        "CURRENT_MONETARY_SOURCE_UNKNOWN" => "G_UNK",
        "ECONOMIC_CONTINUATION" or "MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE" => "G_ECO",
        "PROJECTED_GLOBAL_HELD_PENDING_PROTECTION" => "G_PROT",
        _ => "G_OTHER",
    };

    // ---------- MANAGED (reprodus din evidenta) ----------
    public static Money Managed(Cycle c)
    {
        var r = new Money();
        foreach (var f in c.ManagedFragments)
        {
            r.Gross += f.GrossEur; r.Spread += f.SpreadEur; r.Slippage += f.SlippageEur; r.Conversion += f.ConversionEur;
            r.Commissions += f.CommissionsEur; r.Swap += f.FinancingEur; r.Net += f.NetEur;
        }
        return r;
    }

    public static decimal ManagedIdentityResidual(Cycle c)
    {
        decimal worst = 0m;
        foreach (var f in c.ManagedFragments)
        {
            decimal id = f.GrossEur - f.SpreadEur - f.CommissionsEur - f.SlippageEur - f.ConversionEur + f.FinancingEur;
            worst = Math.Max(worst, Math.Abs(id - f.NetEur));
        }
        return worst;
    }

    // ---------- SCENARIO (primar) ----------
    // A3: STOP/TARGET se valueaza la NIVELUL de iesire returnat de Resolve (in spatiul bid), ca in
    // JointPathOpportunity.PathDistribution (Net(exit.Bid)). Cotatia de referinta (spread, FX, comision, slippage)
    // este prima cotatie valida >= inceputul barei de iesire. TERMINAL ramane la cotatia de la AuthorityEnd.
    // targetFirst=false: regula primara conservatoare stop-first (Resolve). targetFirst=true: sensibilitate,
    // pe barele ambigue (stop si tinta in aceeasi bara) se atribuie TARGET.
    public static ArmResult Scenario(Cycle c, bool targetFirst = false)
    {
        var r = new ArmResult();
        long end = c.AuthorityEnd;
        var bars = c.M15.Where(b => b.CloseAt > c.OpenedAt && b.OpenAt < end).OrderBy(b => b.OpenAt).ToArray();
        if (bars.Length == 0) { r.ExitCause = "NO_PATH"; r.Censored = true; return r; }
        var steps = bars.Select(b => new NativePathStep(b.BidOpen, b.BidHigh, b.BidLow, b.BidClose)).ToArray();
        decimal entrySpread = c.EntryQuote.Ask - c.EntryQuote.Bid;
        var exit = NativeJointPathOpportunity.Resolve(steps, c.Side, entrySpread, c.Stop, c.MonetaryRiskStop, c.Target, c.TargetAllowed);
        if (exit is null) { r.ExitCause = "SCENARIO_OPERANDS_INVALID"; r.Censored = true; return r; }
        r.Ambiguous = exit.Ambiguous;
        string cause = exit.Cause;
        decimal levelBid = exit.Bid;
        if (exit.Ambiguous && targetFirst && c.TargetAllowed)
        {
            cause = "TARGET";
            levelBid = c.Target - (c.Side == 1 ? 0m : entrySpread);
        }
        long at; Q? q;
        if (cause == "TERMINAL")
        {
            at = end;
            q = FirstValidAtOrAfter(c, end) ?? LastValidAtOrBefore(c, end);
        }
        else
        {
            var b = bars[Math.Clamp(exit.BarIndex, 0, bars.Length - 1)];
            at = Math.Max(b.OpenAt, c.OpenedAt);
            q = FirstValidAtOrAfter(c, at);
        }
        r.ExitCause = "SCENARIO_" + cause + (exit.Ambiguous ? (targetFirst ? "_AMBIG_TARGET_FIRST" : "_AMBIG_STOP_FIRST") : "");
        if (q is null) { r.ExitCause += "_UNVALUED"; r.Censored = true; return r; }
        r.ExitAt = q.At;
        Money? m;
        if (cause == "TERMINAL") m = Value(c, c.Units, q, 0m);
        else
        {
            decimal spread = q.Ask - q.Bid;
            var lq = new Q { At = q.At, Bid = levelBid, Ask = levelBid + spread, EurCredit = q.EurCredit, EurDebit = q.EurDebit,
                FeePerUnit = q.FeePerUnit, FeeFloor = q.FeeFloor, SlippagePerSide = q.SlippagePerSide, FxValid = q.FxValid,
                SellFeePerUnit = q.SellFeePerUnit };
            r.LevelBid = levelBid;
            m = Value(c, c.Units, lq, 0m);
        }
        if (m is null) { r.ExitCause += "_UNVALUED"; r.Censored = true; return r; }
        r.Money = m;
        return r;
    }

    // ---------- ROLLOVER (A3) ----------
    public const int DefaultSwapTimeUtcMinute = 1320; // 22:00 UTC
    // Exista un rollover r cu lo < r <= hi ? Rollover zilnic la SwapTimeUtcMinute UTC.
    public static bool CrossesRollover(long a, long b, int swapMinuteUtc)
    {
        long lo = Math.Min(a, b), hi = Math.Max(a, b);
        if (hi <= lo) return false;
        const long day = 86400000L;
        long first = lo / day * day + swapMinuteUtc * 60000L;
        for (long rr = first; rr <= hi; rr += day)
            if (rr > lo && rr <= hi) return true;
        return false;
    }

    // ---------- PRODUCTION_LIKE (secundar, amendament A1 §10) ----------
    // Implementat fidel ca regula de cod:
    //  STOP_LOSS pe cotatie: long bid <= stop, short ask >= stop (CleanSlateReplayRunner.cs@c2fdf9ff L637-658).
    //  HORIZON_EXIT: BarsHeld >= HorizonBars=1 pe bare H1 inchise dupa intrare (L701-710, L250; Cloud L1525-1536).
    //  Fara iesire pe tinta de model (A1 §10.1).
    //  Sursa necunoscuta / FX invalid: HOLD; stopul se verifica pe cotatia directa daca bid/ask exista; decontarea la prima sursa valida (A1 §10.1).
    //  FLOOR_GUARD: doar evenimentul global inregistrat (GlobalProtectionAt), pentru G_PROT.
    // Aproximari / nereproduse (declarate in README si in output):
    //  SIGNAL_REVERSAL, EDGE_DEGRADATION, OPPORTUNITY_ROTATION, PARTIAL_ACTIVE_REDUCE, EMERGENCY_VOLATILITY_CLOSE
    //  cer semnale de gestiune, confidence, edge rezidual de model si candidati concurenti care nu exista in intrarile AnnualMonetaryBook.
    //  Nu sunt inlocuite cu reguli inventate. Executia la open-ul barei urmatoare este aproximata prin prima cotatie valida >= momentul deciziei.
    public static ArmResult ProductionLike(Cycle c)
    {
        var r = new ArmResult();
        string group = Group(c);
        long? protection = group == "G_PROT" ? c.GlobalProtectionAt : null;
        var quotes = c.Quotes.Where(q => q.At >= c.OpenedAt).OrderBy(q => q.At).ToList();
        var h1 = c.H1.Where(b => b.CloseAt > c.OpenedAt).OrderBy(b => b.CloseAt).ToList();
        int barsHeld = 0, hi = 0;
        string? pending = null; long pendingAt = 0;

        foreach (var q in quotes)
        {
            while (hi < h1.Count && h1[hi].CloseAt <= q.At)
            {
                barsHeld++;
                long closeAt = h1[hi].CloseAt;
                hi++;
                if (pending is null && protection is long pa && closeAt >= pa) { pending = "FLOOR_GUARD"; pendingAt = closeAt; }
                if (pending is null && barsHeld >= 1) { pending = "HORIZON_EXIT"; pendingAt = closeAt; }
            }
            if (protection is long p2 && q.At >= p2 && pending is null) { pending = "FLOOR_GUARD"; pendingAt = q.At; }
            bool direct = q.Bid > 0m && q.Ask >= q.Bid;
            if (pending is null && direct)
            {
                decimal exec = c.Side > 0 ? q.Bid : q.Ask;
                if (c.Side > 0 ? exec <= c.Stop : exec >= c.Stop) { pending = "STOP_LOSS"; pendingAt = q.At; }
            }
            if (!Valid(q))
            {
                r.Events.Add($"HOLD_SOURCE_UNKNOWN@{q.At}");
                continue;
            }
            if (pending is not null)
            {
                // fill la prima cotatie valida de la momentul deciziei (aproximare a open-ului barei urmatoare pentru ordinele de gestiune)
                var m = Value(c, c.Units, q, 0m);
                if (m is null) { r.Events.Add(pending + "_UNVALUED"); continue; }
                r.Money = m; r.ExitCause = pending; r.ExitAt = q.At;
                r.Events.Add($"{pending}@{q.At}");
                return r;
            }
        }
        var last = quotes.LastOrDefault(Valid);
        if (last is not null && Value(c, c.Units, last, 0m) is Money lm)
        {
            r.Money = lm; r.ExitAt = last.At; r.ExitCause = (pending ?? "END_OF_DATA") + "_CENSORED"; r.Censored = true;
        }
        else { r.Censored = true; r.ExitCause = "NO_VALID_QUOTE"; }
        return r;
    }
}
