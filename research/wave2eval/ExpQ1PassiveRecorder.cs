using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// EXP-Q1 PASSIVE per-ID attribution recorder (opportunity -> refusal/admission reason -> Shadow episode ->
/// executed cycle). It is strictly an observer:
///  - it is created ONLY when the CLI option "--exp-q1-attribution DIR" is given (absent => null, zero calls);
///  - every hook receives copies of primitives/strings or reads immutable records, never mutates engine state,
///    never feeds anything back, and swallows its own exceptions (a recorder fault can never alter a decision);
///  - its files are written to a separate directory AFTER native_summary.json, cycles.csv and equity_daily.csv;
///  - MFE/MAE are computed post-hoc from the already-loaded M5 bars of each finished cycle (no in-loop reads).
/// Economic authority stays Mxm.Core / Wave2Eval; this file computes no decision, no PnL and no gate.
/// The output is per-trade data: it MUST be treated like cycles.csv (private, sealed by custody), never public.
/// </summary>
internal sealed class ExpQ1PassiveRecorder
{
    internal const string Schema = "mxm.expq1.passive_attribution.v1";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private sealed class Opp
    {
        public string Key = "";
        public string Path = "";
        public long DecisionMs;
        public string Symbol = "";
        public int Horizon;
        public int Direction;
        public string FamilyId = "";
        public string Timeframe = "";
        public double PredGrossBps = double.NaN;
        public double ScoreLb = double.NaN;
        public string ExecutiveAction = "";
        public string ExecutiveReason = "";
        public double ExecutiveEdgeLcbBps = double.NaN;
        public readonly List<string> Trail = new();
        public string PositionId = "";
        public bool ShadowEnqueued;
        public bool ShadowMatured;
        public double ShadowGrossBps = double.NaN, ShadowCostBps = double.NaN, ShadowNetBps = double.NaN;
        public int ShadowHorizonBars;
    }

    private sealed class Admission
    {
        public string PositionId = "";
        public string OppKey = "";
        public decimal UnitsAtEntry;
        public decimal NotionalEurAtEntry;
    }

    private readonly string _outDir;
    private readonly Dictionary<string, Opp> _opps = new(StringComparer.Ordinal);
    private readonly List<string> _oppOrder = new();
    private readonly Dictionary<string, Admission> _admissions = new(StringComparer.Ordinal);
    private readonly Dictionary<long, long> _shadowStepToCloseMs = new();
    private long _shadowEnqueued, _shadowMatured, _shadowUnlinked, _hookFaults;
    private string? _firstFault;

    private ExpQ1PassiveRecorder(string outDir) { _outDir = outDir; }

    internal static ExpQ1PassiveRecorder? TryCreate(string? outDir) =>
        string.IsNullOrWhiteSpace(outDir) ? null : new ExpQ1PassiveRecorder(outDir);

    internal static string OppKey(long decisionMs, string symbol, int horizon, int direction) =>
        decisionMs.ToString(Inv) + "|" + symbol + "|" + horizon.ToString(Inv) + "|" + direction.ToString(Inv);

    private void Fault(Exception ex)
    {
        _hookFaults++;
        _firstFault ??= ex.GetType().Name;
    }

    private Opp GetOrAdd(string path, long decisionMs, string symbol, int horizon, int direction)
    {
        var key = OppKey(decisionMs, symbol, horizon, direction);
        if (!_opps.TryGetValue(key, out var o))
        {
            o = new Opp { Key = key, Path = path, DecisionMs = decisionMs, Symbol = symbol, Horizon = horizon, Direction = direction };
            _opps[key] = o;
            _oppOrder.Add(key);
        }
        return o;
    }

    /// <summary>Native executive authority decision (ADMIT or a REJECT/NOT_EXECUTABLE reason) - first refusal stage.</summary>
    internal void Executive(string path, ExecutiveDecision ed)
    {
        try
        {
            var o = GetOrAdd(path, ed.DecisionTimeUtcMs, ed.Symbol, ed.HorizonHours, ed.Direction);
            o.ExecutiveAction = ed.Action;
            o.ExecutiveReason = ed.Reason;
            o.ExecutiveEdgeLcbBps = ed.EdgeLcbBps;
            if (double.IsNaN(o.PredGrossBps)) o.PredGrossBps = ed.PredictedGrossEdgeBps;
            o.Trail.Add("EXEC:" + ed.Action + ":" + ed.Reason);
        }
        catch (Exception ex) { Fault(ex); }
    }

    /// <summary>Candidate that reached the Wave2Eval admission pipeline (H1 rawCandidates or sub-hour executable signals).</summary>
    internal void Opportunity(string path, long decisionMs, string symbol, int horizon, int direction,
        string familyId, string timeframe, double predGrossBps, double scoreLb)
    {
        try
        {
            var o = GetOrAdd(path, decisionMs, symbol, horizon, direction);
            o.FamilyId = familyId;
            o.Timeframe = timeframe;
            o.PredGrossBps = predGrossBps;
            o.ScoreLb = scoreLb;
            o.Trail.Add("CANDIDATE");
        }
        catch (Exception ex) { Fault(ex); }
    }

    /// <summary>Mirror of an existing decisions[reason]++ increment for one identified candidate (observer only).</summary>
    internal void Decision(string path, long decisionMs, string symbol, int horizon, int direction, string reason)
    {
        try { GetOrAdd(path, decisionMs, symbol, horizon, direction).Trail.Add(reason); }
        catch (Exception ex) { Fault(ex); }
    }

    /// <summary>Position opened (after positions.Add). Notional uses the same FX conversion already used for the fill.</summary>
    internal void Admit(string path, long decisionMs, string symbol, int horizon, int direction, string positionId,
        decimal units, decimal entryMid, decimal quoteToEur)
    {
        try
        {
            var o = GetOrAdd(path, decisionMs, symbol, horizon, direction);
            o.PositionId = positionId;
            o.Trail.Add("FILLED:" + positionId);
            _admissions[positionId] = new Admission
            {
                PositionId = positionId, OppKey = o.Key, UnitsAtEntry = units, NotionalEurAtEntry = units * entryMid * quoteToEur,
            };
        }
        catch (Exception ex) { Fault(ex); }
    }

    internal void ShadowEnqueued(long createdStep, long decisionMs, string symbol, int horizon, int direction)
    {
        try
        {
            _shadowEnqueued++;
            _shadowStepToCloseMs[createdStep] = decisionMs;
            if (_opps.TryGetValue(OppKey(decisionMs, symbol, horizon, direction), out var o)) o.ShadowEnqueued = true;
        }
        catch (Exception ex) { Fault(ex); }
    }

    internal void ShadowMatured(ShadowMaturedOutcome mo)
    {
        try
        {
            _shadowMatured++;
            if (!_shadowStepToCloseMs.TryGetValue(mo.CreatedBarIndex, out var ms) ||
                !_opps.TryGetValue(OppKey(ms, mo.Symbol, mo.HorizonBars, mo.Direction), out var o))
            {
                _shadowUnlinked++;
                return;
            }
            o.ShadowMatured = true;
            o.ShadowGrossBps = mo.GrossBps;
            o.ShadowCostBps = mo.TotalRealizedCostBps;
            o.ShadowNetBps = mo.NetShadowBps;
            o.ShadowHorizonBars = mo.HorizonBars;
        }
        catch (Exception ex) { Fault(ex); }
    }

    private static string F(decimal v) => v.ToString("0.##########", Inv);
    private static string Fd(double v) => double.IsFinite(v) ? v.ToString("R", Inv) : "";
    private static string Csv(string s) => s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    /// <summary>
    /// Post-run write. Reads (never mutates) the finished ledger and the loaded M5 bars. Called after every native
    /// output is on disk; any fault is caught and reported in the manifest only.
    /// </summary>
    internal void Write(IReadOnlyList<ClosedCycle> closed, IReadOnlyDictionary<string, List<M5Bar>> m5, string nativeDecisionDigest)
    {
        try
        {
            Directory.CreateDirectory(_outDir);
            var legsById = new Dictionary<string, List<ClosedCycle>>(StringComparer.Ordinal);
            foreach (var c in closed)
            {
                if (!legsById.TryGetValue(c.Id, out var l)) legsById[c.Id] = l = new List<ClosedCycle>();
                l.Add(c);
            }

            var ex = new StringBuilder("position_id,opp_key,symbol,direction,horizon,family,timeframe,entry_ms,final_exit_ms,legs,final_exit_reason,exit_reasons," +
                                       "units_entry,notional_entry_eur,gross_mid_eur,spread_eur,commission_eur,slippage_eur,cost_eur,swap_eur,net_eur," +
                                       "gross_bps,cost_bps,swap_bps,net_bps,mfe_bps,mae_bps,m5_bars\n");
            var netBpsByPos = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var id in legsById.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                var legs = legsById[id].OrderBy(c => c.ExitMs).ToList();
                var first = legs[0];
                var last = legs[^1];
                _admissions.TryGetValue(id, out var adm);
                decimal gross = 0m, spread = 0m, comm = 0m, slip = 0m, swap = 0m, net = 0m;
                foreach (var c in legs) { gross += c.GrossMidEur; spread += c.SpreadCostEur; comm += c.CommissionEur; slip += c.SlippageEur; swap += c.SwapEur; net += c.NetEur; }
                var cost = spread + comm + slip;
                var notional = adm?.NotionalEurAtEntry ?? 0m;
                string Bps(decimal eur) => notional > 0m ? F(eur / notional * 10_000m) : "";
                if (notional > 0m) netBpsByPos[id] = (double)(net / notional * 10_000m);
                var (mfe, mae, nBars) = Excursion(m5, first.Symbol, first.Direction, first.EntryMs, last.ExitMs, first.EntryExec, first.EntryMid);
                var opp = adm is not null && _opps.TryGetValue(adm.OppKey, out var oo) ? oo : null;
                ex.Append(string.Join(",", Csv(id), Csv(adm?.OppKey ?? ""), Csv(first.Symbol), first.Direction.ToString(Inv), first.Horizon.ToString(Inv),
                    Csv(opp?.FamilyId ?? ""), Csv(opp?.Timeframe ?? ""), first.EntryMs.ToString(Inv), last.ExitMs.ToString(Inv), legs.Count.ToString(Inv),
                    Csv(last.ExitReason), Csv(string.Join(";", legs.Select(c => c.ExitReason))),
                    adm is null ? "" : F(adm.UnitsAtEntry), notional > 0m ? F(notional) : "",
                    F(gross), F(spread), F(comm), F(slip), F(cost), F(swap), F(net),
                    Bps(gross), Bps(cost), Bps(swap), Bps(net), Fd(mfe), Fd(mae), nBars.ToString(Inv))).Append('\n');
            }

            var op = new StringBuilder("opp_key,path,decision_ms,symbol,horizon,direction,family,timeframe,pred_gross_bps,score_lb," +
                                       "executive_action,executive_reason,executive_edge_lcb_bps,final_reason,reason_trail,position_id,executed_net_bps," +
                                       "shadow_enqueued,shadow_matured,shadow_gross_bps,shadow_cost_bps,shadow_net_bps,shadow_horizon_bars\n");
            foreach (var key in _oppOrder)
            {
                var o = _opps[key];
                var final = o.Trail.Count == 0 ? "" : o.Trail[^1];
                op.Append(string.Join(",", Csv(o.Key), o.Path, o.DecisionMs.ToString(Inv), Csv(o.Symbol), o.Horizon.ToString(Inv), o.Direction.ToString(Inv),
                    Csv(o.FamilyId), Csv(o.Timeframe), Fd(o.PredGrossBps), Fd(o.ScoreLb),
                    Csv(o.ExecutiveAction), Csv(o.ExecutiveReason), Fd(o.ExecutiveEdgeLcbBps), Csv(final), Csv(string.Join("|", o.Trail)),
                    Csv(o.PositionId), o.PositionId.Length > 0 && netBpsByPos.TryGetValue(o.PositionId, out var xb) ? Fd(xb) : "",
                    o.ShadowEnqueued ? "1" : "0", o.ShadowMatured ? "1" : "0",
                    Fd(o.ShadowGrossBps), Fd(o.ShadowCostBps), Fd(o.ShadowNetBps), o.ShadowHorizonBars.ToString(Inv))).Append('\n');
            }

            var oppPath = Path.Combine(_outDir, "exp_q1_opportunities.csv");
            var exPath = Path.Combine(_outDir, "exp_q1_executed.csv");
            File.WriteAllText(oppPath, op.ToString());
            File.WriteAllText(exPath, ex.ToString());
            var manifest = new Dictionary<string, object?>
            {
                ["schema"] = Schema,
                ["passive"] = true,
                ["decisionChanging"] = false,
                ["economicVerdict"] = "UNDEMONSTRATED",
                ["economicAuthority"] = "Mxm.Core / Wave2Eval native (this recorder computes no PnL, only copies and bps ratios of the native ledger)",
                ["privacy"] = "PER_TRADE_PRIVATE_SEAL_LIKE_CYCLES_CSV",
                ["nativeDecisionDigestSha256"] = nativeDecisionDigest,
                ["opportunities"] = _oppOrder.Count,
                ["admissions"] = _admissions.Count,
                ["executedPositions"] = legsById.Count,
                ["closedLegs"] = closed.Count,
                ["shadowEnqueued"] = _shadowEnqueued,
                ["shadowMatured"] = _shadowMatured,
                ["shadowMaturedUnlinked"] = _shadowUnlinked,
                ["hookFaults"] = _hookFaults,
                ["firstHookFault"] = _firstFault,
                ["mfeMaeWindow"] = "M5 bars with OpenMs in [entry_ms, final_exit_ms); executable side (long: BID, short: ASK); bps of entry mid",
                ["files"] = new Dictionary<string, string>
                {
                    ["exp_q1_opportunities.csv"] = Sha(oppPath),
                    ["exp_q1_executed.csv"] = Sha(exPath),
                },
            };
            File.WriteAllText(Path.Combine(_outDir, "exp_q1_manifest.json"),
                JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e)
        {
            try
            {
                Directory.CreateDirectory(_outDir);
                File.WriteAllText(Path.Combine(_outDir, "exp_q1_manifest.json"),
                    JsonSerializer.Serialize(new Dictionary<string, object?> { ["schema"] = Schema, ["status"] = "RECORDER_WRITE_FAILED", ["error"] = e.GetType().Name }));
            }
            catch (Exception) { /* observer must never affect the run */ }
        }
    }

    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    /// <summary>Executable-side excursion over [entryMs, exitMs) in bps of entry mid. Long: BID side, short: ASK side.</summary>
    internal static (double Mfe, double Mae, int Bars) Excursion(IReadOnlyDictionary<string, List<M5Bar>> m5, string symbol, int dir,
        long entryMs, long exitMs, decimal entryExec, decimal entryMid)
    {
        if (entryMid <= 0m || dir == 0 || !m5.TryGetValue(symbol, out var bars) || bars.Count == 0) return (double.NaN, double.NaN, 0);
        int lo = 0, hi = bars.Count;
        while (lo < hi) { var mid = (lo + hi) / 2; if (bars[mid].OpenMs < entryMs) lo = mid + 1; else hi = mid; }
        decimal? fav = null, adv = null;
        var n = 0;
        for (var i = lo; i < bars.Count && bars[i].OpenMs < exitMs; i++)
        {
            var b = bars[i];
            var f = dir > 0 ? b.BidH - entryExec : entryExec - b.AskL;
            var a = dir > 0 ? b.BidL - entryExec : entryExec - b.AskH;
            fav = fav is null || f > fav ? f : fav;
            adv = adv is null || a < adv ? a : adv;
            n++;
        }
        if (n == 0) return (double.NaN, double.NaN, 0);
        return ((double)(fav!.Value / entryMid * 10_000m), (double)(adv!.Value / entryMid * 10_000m), n);
    }
}
