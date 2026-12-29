namespace Mxm.E513Replay;

// Teste unitare pe date SINTETICE. Nu citesc intrari reale.
public static class SelfTest
{
    static int fails = 0, passes = 0;
    static void Check(bool ok, string name)
    {
        if (ok) { passes++; Console.WriteLine("PASS " + name); }
        else { fails++; Console.WriteLine("FAIL " + name); }
    }

    static Q Quote(long at, decimal bid, decimal ask, decimal fx = 1m, bool fxValid = true) => new()
    {
        At = at, Bid = bid, Ask = ask, EurCredit = fx, EurDebit = fx, FeePerUnit = 0m, FeeFloor = 0m, SlippagePerSide = 0m, FxValid = fxValid,
    };

    static Bar B15(long open, decimal o, decimal h, decimal l, decimal c, decimal spread = 0.0002m) => new()
    {
        OpenAt = open, CloseAt = open + 900000, BidOpen = o, BidHigh = h, BidLow = l, BidClose = c,
        AskOpen = o + spread, AskHigh = h + spread, AskLow = l + spread, AskClose = c + spread,
    };

    static Bar BH1(long open, decimal o, decimal h, decimal l, decimal c, decimal spread = 0.0002m) => new()
    {
        OpenAt = open, CloseAt = open + 3600000, BidOpen = o, BidHigh = h, BidLow = l, BidClose = c,
        AskOpen = o + spread, AskHigh = h + spread, AskLow = l + spread, AskClose = c + spread,
    };

    const long T0 = 1728900000000L; // 2024-10-14, inainte de cutoff

    static Cycle Base(string id, string reason, int side = 1)
    {
        var c = new Cycle
        {
            Id = "SYN-" + id, Symbol = "EURUSD", Side = side, Units = 1000m,
            RequestedAt = T0, OpenedAt = T0, ClosedAt = T0 + 600000, AuthorityEnd = T0 + 3600000,
            Stop = side > 0 ? 1.0950m : 1.1050m, MonetaryRiskStop = side > 0 ? 1.0940m : 1.1060m,
            Target = side > 0 ? 1.1050m : 1.0950m, TargetAllowed = true,
            ForecastRevalEur = 1m, TerminalReason = reason,
            EntryQuote = Quote(T0, 1.1000m, 1.1002m),
        };
        return c;
    }

    static void AddManaged(Cycle c, Q exit, string reason)
    {
        var m = Engine.Value(c, c.Units, exit, 0m)!;
        c.ManagedFragments.Add(new ManagedFragment
        {
            Units = c.Units, ClosedAt = exit.At, GrossEur = m.Gross, SpreadEur = m.Spread, SlippageEur = m.Slippage,
            ConversionEur = m.Conversion, CommissionsEur = m.Commissions, FinancingEur = m.Swap, NetEur = m.Net,
            CompletesRoundTrip = true, Reason = reason,
        });
        c.ClosedAt = exit.At;
    }

    public static int Run()
    {
        // 1. Reconciliere NET: identitatea Mxm.Core pe long si short, cu FX diferit de 1.
        foreach (int side in new[] { 1, -1 })
        {
            var c = Base("REC", "CURRENT_MONETARY_SOURCE_UNKNOWN", side);
            c.EntryQuote = Quote(T0, 1.1000m, 1.1002m, 0.92m);
            var x = Quote(T0 + 1000, 1.1030m, 1.1033m, 0.91m);
            x.FeePerUnit = 0.00003m; c.EntryQuote.FeePerUnit = 0.00003m;
            x.SlippagePerSide = 0.00001m; c.EntryQuote.SlippagePerSide = 0.00001m;
            var m = Engine.Value(c, c.Units, x, -0.05m);
            Check(m is not null, $"NET_VALUE side={side}");
            if (m is not null)
            {
                decimal id = m.Gross - m.Spread - m.Commissions - m.Slippage - m.Conversion + m.Swap;
                Check(Math.Abs(id - m.Net) <= Program.Tol, $"NET_IDENTITY side={side} residual={id - m.Net}");
                Check(m.Commissions > 0m && m.Spread > 0m && m.Slippage > 0m, $"NET_COMPONENTS_POSITIVE side={side} g={m.Gross} sp={m.Spread} sl={m.Slippage} cv={m.Conversion} cm={m.Commissions} sw={m.Swap} net={m.Net}");
            }
        }

        // 2. SCENARIO: tinta atinsa -> TARGET; stop atins -> STOP; nimic -> TERMINAL la AuthorityEnd.
        {
            var c = Base("TGT", "FORECAST_MONETARY_TARGET_REACHED");
            c.M15 = new() { B15(T0, 1.1000m, 1.1020m, 1.0995m, 1.1015m), B15(T0 + 900000, 1.1015m, 1.1055m, 1.1010m, 1.1050m) };
            c.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), Quote(T0 + 900000, 1.1050m, 1.1052m), Quote(T0 + 3600000, 1.1040m, 1.1042m) };
            var s = Engine.Scenario(c);
            Check(s.ExitCause == "SCENARIO_TARGET", "SCENARIO_TARGET got " + s.ExitCause);

            var d = Base("STP", "CURRENT_MONETARY_SOURCE_UNKNOWN");
            d.M15 = new() { B15(T0, 1.1000m, 1.1005m, 1.0945m, 1.0950m) };
            d.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), Quote(T0 + 300000, 1.0948m, 1.0950m), Quote(T0 + 3600000, 1.0960m, 1.0962m) };
            var s2 = Engine.Scenario(d);
            Check(s2.ExitCause == "SCENARIO_STOP", "SCENARIO_STOP got " + s2.ExitCause);

            var e = Base("TRM", "ECONOMIC_CONTINUATION");
            e.M15 = new() { B15(T0, 1.1000m, 1.1010m, 1.0990m, 1.1005m), B15(T0 + 900000, 1.1005m, 1.1015m, 1.0995m, 1.1010m) };
            e.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), Quote(T0 + 3600000, 1.1010m, 1.1012m) };
            var s3 = Engine.Scenario(e);
            Check(s3.ExitCause == "SCENARIO_TERMINAL" && s3.ExitAt == T0 + 3600000, "SCENARIO_TERMINAL got " + s3.ExitCause + "@" + s3.ExitAt);
        }

        // 3. PLACEBO: G_TGT inchis pe tinta inainte de AuthorityEnd; scenariul iese la aceeasi tinta => delta ~ 0.
        {
            var c = Base("PLC", "FORECAST_MONETARY_TARGET_REACHED");
            c.M15 = new() { B15(T0, 1.1000m, 1.1020m, 1.0995m, 1.1015m), B15(T0 + 900000, 1.1015m, 1.1055m, 1.1010m, 1.1050m) };
            var tq = Quote(T0 + 900000, 1.1050m, 1.1052m);
            c.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), tq, Quote(T0 + 3600000, 1.1040m, 1.1042m) };
            AddManaged(c, tq, "FORECAST_MONETARY_TARGET_REACHED");
            var s = Engine.Scenario(c);
            decimal delta = s.Money.Net - Engine.Managed(c).Net;
            Check(Math.Abs(delta) <= 0.01m, $"PLACEBO_DELTA {delta}");
        }

        // 4. G_UNK: gestionat inchis devreme pe sursa necunoscuta; scenariul continua pana la TERMINAL.
        {
            var c = Base("UNK", "CURRENT_MONETARY_SOURCE_UNKNOWN");
            var early = Quote(T0 + 600000, 1.0990m, 1.0992m);
            AddManaged(c, early, "CURRENT_MONETARY_SOURCE_UNKNOWN");
            c.M15 = new() { B15(T0, 1.1000m, 1.1005m, 1.0985m, 1.0990m), B15(T0 + 1800000, 1.0990m, 1.1025m, 1.0988m, 1.1020m) };
            c.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), early, Quote(T0 + 700000, 1.0990m, 1.0992m, fxValid: false), Quote(T0 + 3600000, 1.1020m, 1.1022m) };
            c.UnknownSourceEvents.Add(T0 + 600000);
            var s = Engine.Scenario(c);
            Check(s.ExitCause == "SCENARIO_TERMINAL", "G_UNK_SCENARIO_CONTINUES got " + s.ExitCause);
            Check(s.Money.Net > Engine.Managed(c).Net, "G_UNK_DELTA_POSITIVE");
        }

        // 5. PRODUCTION_LIKE: sursa necunoscuta => HOLD, nu inchidere; iese la HORIZON_EXIT dupa prima bara H1.
        {
            var c = Base("PROD", "CURRENT_MONETARY_SOURCE_UNKNOWN");
            var early = Quote(T0 + 600000, 1.0990m, 1.0992m);
            AddManaged(c, early, "CURRENT_MONETARY_SOURCE_UNKNOWN");
            c.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), early, Quote(T0 + 700000, 1.0990m, 1.0992m, fxValid: false), Quote(T0 + 3600000, 1.1020m, 1.1022m), Quote(T0 + 3700000, 1.1021m, 1.1023m) };
            c.H1 = new() { BH1(T0, 1.1000m, 1.1025m, 1.0985m, 1.1020m) };
            var p = Engine.ProductionLike(c);
            Check(p.ExitCause == "HORIZON_EXIT", "PROD_HORIZON got " + p.ExitCause);
            Check(p.Events.Any(e => e.StartsWith("HOLD_SOURCE_UNKNOWN")), "PROD_HOLD_ON_UNKNOWN");
            Check(p.ExitAt >= T0 + 3600000, "PROD_EXIT_AFTER_HORIZON");
        }

        // 6. PRODUCTION_LIKE: stop inainte de orizont.
        {
            var c = Base("PSTOP", "ECONOMIC_CONTINUATION");
            c.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), Quote(T0 + 600000, 1.0949m, 1.0951m), Quote(T0 + 3600000, 1.0960m, 1.0962m) };
            c.H1 = new() { BH1(T0, 1.1000m, 1.1005m, 1.0945m, 1.0960m) };
            AddManaged(c, Quote(T0 + 600000, 1.0949m, 1.0951m), "ECONOMIC_CONTINUATION");
            var p = Engine.ProductionLike(c);
            Check(p.ExitCause == "STOP_LOSS", "PROD_STOP got " + p.ExitCause);
        }

        // 7. PRODUCTION_LIKE short: stop pe ask.
        {
            var c = Base("PSHORT", "ECONOMIC_CONTINUATION", -1);
            c.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), Quote(T0 + 600000, 1.1049m, 1.1051m), Quote(T0 + 3600000, 1.1040m, 1.1042m) };
            c.H1 = new() { BH1(T0, 1.1000m, 1.1055m, 1.0995m, 1.1040m) };
            AddManaged(c, Quote(T0 + 600000, 1.1049m, 1.1051m), "ECONOMIC_CONTINUATION");
            var p = Engine.ProductionLike(c);
            Check(p.ExitCause == "STOP_LOSS", "PROD_SHORT_STOP got " + p.ExitCause);
        }

        // 8. FX indisponibil: HOLD, decontare la prima sursa valida.
        {
            var c = Base("FX", "CURRENT_MONETARY_SOURCE_UNKNOWN");
            c.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), Quote(T0 + 600000, 1.1010m, 1.1012m, fxValid: false), Quote(T0 + 1200000, 1.1015m, 1.1017m, fxValid: false), Quote(T0 + 3600000, 1.1020m, 1.1022m) };
            c.H1 = new() { BH1(T0, 1.1000m, 1.1025m, 1.0995m, 1.1020m) };
            AddManaged(c, Quote(T0 + 600000, 1.1010m, 1.1012m), "CURRENT_MONETARY_SOURCE_UNKNOWN");
            var p = Engine.ProductionLike(c);
            Check(p.ExitAt == T0 + 3600000 && !p.Censored, "PROD_FX_SETTLES_FIRST_VALID got " + p.ExitCause + "@" + p.ExitAt);
        }

        // 9. G_PROT: FLOOR_GUARD la evenimentul global inregistrat.
        {
            var c = Base("PROT", "PROJECTED_GLOBAL_HELD_PENDING_PROTECTION");
            c.GlobalProtectionAt = T0 + 1200000;
            c.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), Quote(T0 + 1200000, 1.0995m, 1.0997m), Quote(T0 + 3600000, 1.1000m, 1.1002m) };
            c.H1 = new() { BH1(T0, 1.1000m, 1.1005m, 1.0990m, 1.1000m) };
            AddManaged(c, Quote(T0 + 1200000, 1.0995m, 1.0997m), "PROJECTED_GLOBAL_HELD_PENDING_PROTECTION");
            var p = Engine.ProductionLike(c);
            Check(p.ExitCause == "FLOOR_GUARD", "PROD_FLOOR_GUARD got " + p.ExitCause);
        }

        // 10. Analiza pe cohorta sintetica: ruleaza fara exceptie, produce verdict si bootstrap determinist.
        {
            var input = new Input { Schema = "mxm.e513.replay-input.v1" };
            var c = Base("AN", "CURRENT_MONETARY_SOURCE_UNKNOWN");
            var early = Quote(T0 + 600000, 1.0990m, 1.0992m);
            AddManaged(c, early, "CURRENT_MONETARY_SOURCE_UNKNOWN");
            c.M15 = new() { B15(T0, 1.1000m, 1.1005m, 1.0985m, 1.0990m) };
            c.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), early, Quote(T0 + 3600000, 1.1020m, 1.1022m) };
            c.H1 = new() { BH1(T0, 1.1000m, 1.1025m, 1.0985m, 1.1020m) };
            input.Cycles.Add(c);
            var res = Analysis.Run(input, expectRealCohort: false);
            Check(res.ContainsKey("verdictPrimary"), "ANALYSIS_RUNS");
            var a = Analysis.BootCycles(new[] { 1.0, 2.0, 3.0 });
            var b = Analysis.BootCycles(new[] { 1.0, 2.0, 3.0 });
            Check(a == b && a.lo >= 3.0 && a.hi <= 9.0, $"BOOTSTRAP_DETERMINIST {a}");
        }

        // 11. Cutoff OOS: o cotatie dupa 2025-10-01 marcheaza INVALID.
        {
            var c = Base("OOS", "CURRENT_MONETARY_SOURCE_UNKNOWN");
            AddManaged(c, Quote(T0 + 600000, 1.0990m, 1.0992m), "CURRENT_MONETARY_SOURCE_UNKNOWN");
            c.M15 = new() { B15(T0, 1.1000m, 1.1005m, 1.0985m, 1.0990m) };
            c.Quotes = new() { Quote(Program.CutoffMs + 1, 1.1m, 1.1002m) };
            var res = Analysis.Run(new Input { Schema = "mxm.e513.replay-input.v1", Cycles = { c } }, expectRealCohort: false);
            Check((string)res["status"]! == "INVALID", "OOS_CUTOFF_INVALID");
        }

        // 12. A3: bara ambigua (stop si tinta in aceeasi bara M15): stop-first vs target-first.
        {
            var c = Base("AMB", "CURRENT_MONETARY_SOURCE_UNKNOWN");
            var early = Quote(T0 + 600000, 1.0990m, 1.0992m);
            AddManaged(c, early, "CURRENT_MONETARY_SOURCE_UNKNOWN");
            c.M15 = new() { B15(T0, 1.1000m, 1.1060m, 1.0940m, 1.1000m) };
            c.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), early, Quote(T0 + 3600000, 1.1000m, 1.1002m) };
            c.H1 = new() { BH1(T0, 1.1000m, 1.1060m, 1.0940m, 1.1000m) };
            var sf = Engine.Scenario(c);
            var tf = Engine.Scenario(c, targetFirst: true);
            Check(sf.Ambiguous && sf.ExitCause.Contains("STOP_FIRST"), "AMBIG_STOP_FIRST got " + sf.ExitCause);
            Check(tf.ExitCause.Contains("TARGET_FIRST"), "AMBIG_TARGET_FIRST got " + tf.ExitCause);
            Check(tf.Money.Net > sf.Money.Net, $"AMBIG_TARGET_FIRST_NET_HIGHER sf={sf.Money.Net} tf={tf.Money.Net}");
            var res = Analysis.Run(new Input { Schema = "mxm.e513.replay-input.v1", Cycles = { c } }, expectRealCohort: false);
            var amb = res["intrabarAmbiguity"]!;
            int cnt = (int)amb.GetType().GetProperty("count")!.GetValue(amb)!;
            Check(cnt == 1, "AMBIG_COUNT_REPORTED " + cnt);
            var json = System.Text.Json.JsonSerializer.Serialize(res);
            var enc = System.Text.Json.JsonSerializer.Serialize(Analysis.ProductionLikeLabel);
            Check(json.Contains(enc[1..^1]), "PRODUCTION_LIKE_LABEL_PRESENT");
            Check(json.Contains("limită inferioară de fidelitate, nu replică CleanSlate") || json.Contains("limit\\u0103 inferioar\\u0103 de fidelitate, nu replic\\u0103 CleanSlate"), "PRODUCTION_LIKE_LABEL_TEXT");
        }

        // 13. A3: rollover. Gestionat inchis la 21:30 UTC, contrafactual TERMINAL la 22:30 UTC => SWAP_UNRESOLVED.
        {
            long d0 = 1728864000000L; // 2024-10-14T00:00:00Z
            long managedClose = d0 + 21 * 3600000L + 30 * 60000L;
            long open = d0 + 21 * 3600000L + 45 * 60000L;
            Check(Engine.CrossesRollover(managedClose, d0 + 22 * 3600000L + 30 * 60000L, 1320), "ROLLOVER_CROSS_DETECTED");
            Check(!Engine.CrossesRollover(managedClose, d0 + 21 * 3600000L + 50 * 60000L, 1320), "ROLLOVER_NO_CROSS");
            Check(!Engine.CrossesRollover(d0 + 22 * 3600000L, d0 + 23 * 3600000L, 1320), "ROLLOVER_AT_START_NOT_CROSSED_AGAIN");
            var c = Base("ROLL", "CURRENT_MONETARY_SOURCE_UNKNOWN");
            c.OpenedAt = open; c.RequestedAt = open; c.AuthorityEnd = open + 3600000L;
            c.EntryQuote = Quote(open, 1.1000m, 1.1002m);
            var mc = Quote(managedClose + 20 * 60000L, 1.0990m, 1.0992m);
            AddManaged(c, mc, "CURRENT_MONETARY_SOURCE_UNKNOWN");
            c.M15 = new() { B15(open, 1.1000m, 1.1005m, 1.0985m, 1.0990m) };
            c.Quotes = new() { Quote(open, 1.1000m, 1.1002m), mc, Quote(c.AuthorityEnd, 1.1010m, 1.1012m) };
            c.H1 = new() { BH1(open, 1.1000m, 1.1015m, 1.0985m, 1.1010m) };
            var res = Analysis.Run(new Input { Schema = "mxm.e513.replay-input.v1", Cycles = { c } }, expectRealCohort: false);
            var row = ((List<Dictionary<string, object?>>)res["perId"]!)[0];
            Check((bool)row["swapUnresolved"]!, $"SWAP_UNRESOLVED_FLAG exit={row["scenarioExitAt"]} managed={c.ClosedAt}");
            Check(((string)row["deltaSwapNote"]!) == "fără swap, SWAP_UNRESOLVED", "SWAP_UNRESOLVED_NOTE " + row["deltaSwapNote"]);
            var rb = res["rollover"]!;
            Check((int)rb.GetType().GetProperty("count")!.GetValue(rb)! == 1, "SWAP_UNRESOLVED_COUNT");
            Check(((string)rb.GetType().GetProperty("rolloverUtc")!.GetValue(rb)!) == "22:00", "ROLLOVER_HOUR_DECLARED");

            // acelasi ciclu fara trecere de rollover
            var c2 = Base("NOROLL", "CURRENT_MONETARY_SOURCE_UNKNOWN");
            var e2 = Quote(T0 + 600000, 1.0990m, 1.0992m);
            AddManaged(c2, e2, "CURRENT_MONETARY_SOURCE_UNKNOWN");
            c2.M15 = new() { B15(T0, 1.1000m, 1.1005m, 1.0985m, 1.0990m) };
            c2.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), e2, Quote(T0 + 3600000, 1.1020m, 1.1022m) };
            var res2 = Analysis.Run(new Input { Schema = "mxm.e513.replay-input.v1", Cycles = { c2 } }, expectRealCohort: false);
            var row2 = ((List<Dictionary<string, object?>>)res2["perId"]!)[0];
            Check(!(bool)row2["swapUnresolved"]!, "SWAP_RESOLVED_WHEN_NO_ROLLOVER");
        }

        // 14. m4/A5: marcajul protectiei globale in bratul SCENARIO.
        {
            Cycle Mk(string id)
            {
                var c = Base(id, "CURRENT_MONETARY_SOURCE_UNKNOWN");
                var early = Quote(T0 + 600000, 1.0990m, 1.0992m);
                AddManaged(c, early, "CURRENT_MONETARY_SOURCE_UNKNOWN");
                c.M15 = new() { B15(T0, 1.1000m, 1.1005m, 1.0985m, 1.0990m) };
                c.Quotes = new() { Quote(T0, 1.1000m, 1.1002m), early, Quote(T0 + 3600000, 1.1020m, 1.1022m) };
                c.H1 = new() { BH1(T0, 1.1000m, 1.1025m, 1.0985m, 1.1020m) };
                return c;
            }
            object? Prop(object o, string n) => o.GetType().GetProperty(n)!.GetValue(o);

            // (a) camp absent => GLOBAL_PROTECTION_MARK_UNAVAILABLE, fara marcaj tacit
            var r0 = Analysis.Run(new Input { Schema = "mxm.e513.replay-input.v1", Cycles = { Mk("GP0") } }, expectRealCohort: false);
            Check((string)Prop(r0["globalProtection"]!, "status")! == "GLOBAL_PROTECTION_MARK_UNAVAILABLE", "GP_UNAVAILABLE_WHEN_ABSENT");
            var row0 = ((List<Dictionary<string, object?>>)r0["perId"]!)[0];
            Check(Prop(row0["globalProtectionWouldClose"]!, "wouldClose") is null, "GP_NO_SILENT_MARK");

            // (b) eveniment intre fill si iesirea SCENARIO (TERMINAL la T0+1h) => marcat
            var inB = new Input { Schema = "mxm.e513.replay-input.v1", Cycles = { Mk("GP1") },
                GlobalProtectionEvents = new() { new GlobalProtectionEvent { At = T0 + 1800000, Reason = "PROJECTED_GLOBAL_HELD_PENDING_PROTECTION", ThresholdPct = 30m, DrawdownPct = 30.5m } } };
            var r1 = Analysis.Run(inB, expectRealCohort: false);
            var row1 = ((List<Dictionary<string, object?>>)r1["perId"]!)[0];
            Check(Prop(row1["globalProtectionWouldClose"]!, "wouldClose") is true, "GP_MARKED_INSIDE_WINDOW");
            Check((long?)Prop(row1["globalProtectionWouldClose"]!, "at") == T0 + 1800000, "GP_MARK_TIME");
            Check((int)Prop(r1["globalProtection"]!, "count")! == 1, "GP_COUNT");
            var wm = Prop(r1["globalProtection"]!, "withoutMarked")!;
            Check((int)Prop(wm, "n")! == 0, "GP_WITHOUT_MARKED_EXCLUDES");

            // (c) eveniment dupa iesirea SCENARIO => nemarcat
            var inC = new Input { Schema = "mxm.e513.replay-input.v1", Cycles = { Mk("GP2") },
                GlobalProtectionEvents = new() { new GlobalProtectionEvent { At = T0 + 7200000, Reason = "FLOOR_GUARD" } } };
            var r2 = Analysis.Run(inC, expectRealCohort: false);
            var row2 = ((List<Dictionary<string, object?>>)r2["perId"]!)[0];
            Check(Prop(row2["globalProtectionWouldClose"]!, "wouldClose") is false, "GP_NOT_MARKED_AFTER_EXIT");

            // (d) lista goala declarata => disponibil, zero marcate
            var inD = new Input { Schema = "mxm.e513.replay-input.v1", Cycles = { Mk("GP3") }, GlobalProtectionEvents = new() };
            var r3 = Analysis.Run(inD, expectRealCohort: false);
            Check((string)Prop(r3["globalProtection"]!, "status")! == "OK" && (int)Prop(r3["globalProtection"]!, "count")! == 0, "GP_EMPTY_LIST_AVAILABLE");

            // (e) marcajul nu schimba delta / verdictul primar
            Check((decimal)row1["delta"]! == (decimal)row2["delta"]! && (string)r1["verdictPrimary"]! == (string)r2["verdictPrimary"]!, "GP_MARK_DOES_NOT_CHANGE_PRIMARY");
        }

        Console.WriteLine($"SELFTEST passes={passes} fails={fails}");
        return fails == 0 ? 0 : 1;
    }
}
