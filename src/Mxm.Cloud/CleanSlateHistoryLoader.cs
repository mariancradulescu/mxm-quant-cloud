// MXM P0.1: Async Bounded Historical M1 Bar Loader for Stateless Floating Peak Reconstruction.
// Compiled unconditionally into the default .algo (AccessRights.None, zero local persistence).
//
// Fixes R1-B1: explicitly marks IsTruncated = true whenever loaded bars do not reach RequiredEarliestUtcMs
//              (whether due to hitting _maxLoadStepsPerSymbol or LoadMoreHistoryAsync returning 0 bars early).
// Fixes R1-B2: delegates symbol window planning to CleanSlateSymbolHistoryPlanner so every symbol's own
//              (IsQuoteEur, FxToEurSymbol, FxInvert) is derived strictly from its own QuoteAsset and can
//              NEVER be contaminated by auxiliary FX registration order.
#nullable enable
using System;
using System.Collections.Generic;
using cAlgo.API;
using cAlgo.API.Internals;
using Mxm.Core.CleanSlate;

namespace Mxm.Cloud;

public sealed class CleanSlateHistoryLoader
{
    public const int DefaultMaxLoadStepsPerSymbol = 25;

    private sealed class SymbolLoadState
    {
        public required PlannedSymbolHistoryWindow Plan { get; init; }
        public Bars? Bars { get; set; }
        public int LoadSteps { get; set; }
        public bool Completed { get; set; }
        public bool Failed { get; set; }
        public bool IsTruncated { get; set; }
    }

    private readonly MarketData _marketData;
    private readonly Symbols _symbols;
    private readonly string _accountCurrency;
    private readonly int _maxLoadStepsPerSymbol;
    private readonly Dictionary<string, SymbolLoadState> _states = new(StringComparer.Ordinal);
    private Action<IReadOnlyDictionary<string, HistoricalSymbolCoverage>>? _onCompleted;
    private bool _completionFired;

    public bool IsReconstructing { get; private set; }

    public CleanSlateHistoryLoader(
        MarketData marketData,
        Symbols symbols,
        string accountCurrency = "EUR",
        int maxLoadStepsPerSymbol = DefaultMaxLoadStepsPerSymbol)
    {
        _marketData = marketData ?? throw new ArgumentNullException(nameof(marketData));
        _symbols = symbols ?? throw new ArgumentNullException(nameof(symbols));
        _accountCurrency = string.IsNullOrWhiteSpace(accountCurrency) ? "EUR" : accountCurrency.Trim().ToUpperInvariant();
        _maxLoadStepsPerSymbol = Math.Max(1, maxLoadStepsPerSymbol);
    }

    public void BeginLoad(
        IReadOnlyList<(string Symbol, long EarliestEntryUtcMs)> symbolWindows,
        Action<IReadOnlyDictionary<string, HistoricalSymbolCoverage>> onCompleted)
    {
        _onCompleted = onCompleted ?? throw new ArgumentNullException(nameof(onCompleted));
        _states.Clear();
        _completionFired = false;

        if (symbolWindows is null || symbolWindows.Count == 0)
        {
            IsReconstructing = false;
            _completionFired = true;
            _onCompleted(new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal));
            return;
        }

        var planned = CleanSlateSymbolHistoryPlanner.PlanWindows(
            symbolWindows,
            symName => _symbols.Exists(symName) ? _symbols.GetSymbol(symName)?.QuoteAsset?.Name : null,
            symName => _symbols.Exists(symName),
            _accountCurrency);

        foreach (var kv in planned)
        {
            _states[kv.Key] = new SymbolLoadState { Plan = kv.Value };
        }

        if (_states.Count == 0)
        {
            IsReconstructing = false;
            _completionFired = true;
            _onCompleted(new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal));
            return;
        }

        IsReconstructing = true;
        var keys = new List<string>(_states.Keys);
        for (var i = 0; i < keys.Count; i++)
        {
            var state = _states[keys[i]];
            try
            {
                _marketData.GetBarsAsync(TimeFrame.Minute, state.Plan.Symbol, bars => OnBarsAcquired(state, bars));
            }
            catch (Exception)
            {
                state.Failed = true;
                state.IsTruncated = true;
                state.Completed = true;
                TryFinalize();
            }
        }
    }

    private void OnBarsAcquired(SymbolLoadState state, Bars? bars)
    {
        if (bars is null)
        {
            state.Failed = true;
            state.IsTruncated = true;
            state.Completed = true;
            TryFinalize();
            return;
        }

        state.Bars = bars;
        ContinueLoadingIfNeeded(state);
    }

    private void ContinueLoadingIfNeeded(SymbolLoadState state)
    {
        var bars = state.Bars;
        if (bars is null)
        {
            state.Failed = true;
            state.IsTruncated = true;
            state.Completed = true;
            TryFinalize();
            return;
        }

        var requiredEarliestMinute = (state.Plan.RequiredEarliestUtcMs / HistoricalFloatingPeakReconstructor.MinuteMs) *
                                     HistoricalFloatingPeakReconstructor.MinuteMs;
        var serverFirstMs = ToUtcMs(bars.GetServerFirstBarOpenTime());
        if (serverFirstMs > state.Plan.RequiredEarliestUtcMs)
        {
            state.IsTruncated = true;
            state.Completed = true;
            TryFinalize();
            return;
        }

        var loadedEarliestMs = bars.Count > 0 ? ToUtcMs(bars[0].OpenTime) : long.MaxValue;
        if (loadedEarliestMs <= requiredEarliestMinute)
        {
            state.IsTruncated = false;
            state.Completed = true;
            TryFinalize();
            return;
        }

        // R1-B1: Reaching max load steps BEFORE loadedEarliestMs reaches requiredEarliestMinute MUST fail closed!
        if (state.LoadSteps >= _maxLoadStepsPerSymbol)
        {
            state.IsTruncated = true;
            state.Completed = true;
            TryFinalize();
            return;
        }

        state.LoadSteps++;
        try
        {
            bars.LoadMoreHistoryAsync(args =>
            {
                var updatedEarliestMs = bars.Count > 0 ? ToUtcMs(bars[0].OpenTime) : long.MaxValue;
                if (args is null || args.Count <= 0)
                {
                    state.IsTruncated = updatedEarliestMs > requiredEarliestMinute;
                    state.Completed = true;
                    TryFinalize();
                    return;
                }
                ContinueLoadingIfNeeded(state);
            });
        }
        catch (Exception)
        {
            state.Failed = true;
            state.IsTruncated = true;
            state.Completed = true;
            TryFinalize();
        }
    }

    private void TryFinalize()
    {
        if (_completionFired)
            return;

        foreach (var kv in _states)
        {
            if (!kv.Value.Completed)
                return;
        }

        _completionFired = true;
        IsReconstructing = false;
        _onCompleted?.Invoke(BuildCurrentCoverage());
    }

    /// <summary>True once loading finished and every requested symbol has a loaded (live-updating) series.</summary>
    public bool CoversSymbols(IEnumerable<string> symbols)
    {
        if (!_completionFired) return false;
        foreach (var s in symbols)
            if (s is null || !_states.ContainsKey(s)) return false;
        return true;
    }

    /// <summary>
    /// Live/restart parity (TEAM_DIRECTION 2026-12-24 17:35): rebuilds the coverage from the SAME cTrader Bars collections, which
    /// the platform keeps updating with every new M1 bar, so a live sync reads exactly what a restart would extract now.
    /// In memory only; failed/truncated series stay IsTruncated (fail-closed).
    /// </summary>
    public IReadOnlyDictionary<string, HistoricalSymbolCoverage> BuildCurrentCoverage()
    {
        var coverage = new Dictionary<string, HistoricalSymbolCoverage>(_states.Count, StringComparer.Ordinal);
        foreach (var kv in _states)
        {
            var st = kv.Value;
            if (st.Failed || st.Bars is null)
            {
                coverage[st.Plan.Symbol] = new HistoricalSymbolCoverage(
                    Symbol: st.Plan.Symbol,
                    ServerFirstBarOpenTimeUtcMs: null,
                    Bars: Array.Empty<HistoricalM1Bar>(),
                    Ticks: null,
                    FxToEurSymbol: st.Plan.FxToEurSymbol,
                    FxInvert: st.Plan.FxInvert,
                    IsQuoteEur: st.Plan.IsQuoteEur,
                    IsTruncated: true,
                    MarketHours: BuildMarketHoursSchedule(st.Plan.Symbol),
                    FxLeg2ToEurSymbol: st.Plan.FxLeg2ToEurSymbol,
                    FxLeg2Invert: st.Plan.FxLeg2Invert);
                continue;
            }

            var bars = st.Bars;
            var serverFirstMs = ToUtcMs(bars.GetServerFirstBarOpenTime());
            var list = new List<HistoricalM1Bar>(bars.Count);
            for (var i = 0; i < bars.Count; i++)
            {
                var b = bars[i];
                if (!double.IsFinite(b.High) || !double.IsFinite(b.Low) || !double.IsFinite(b.Close) ||
                    b.High <= 0d || b.Low <= 0d || b.High < b.Low || b.Close <= 0d)
                    continue;
                list.Add(new HistoricalM1Bar(
                    OpenTimeUtcMs: ToUtcMs(b.OpenTime),
                    High: (decimal)b.High,
                    Low: (decimal)b.Low,
                    Close: (decimal)b.Close));
            }

            coverage[st.Plan.Symbol] = new HistoricalSymbolCoverage(
                Symbol: st.Plan.Symbol,
                ServerFirstBarOpenTimeUtcMs: serverFirstMs,
                Bars: list,
                Ticks: null,
                FxToEurSymbol: st.Plan.FxToEurSymbol,
                FxInvert: st.Plan.FxInvert,
                IsQuoteEur: st.Plan.IsQuoteEur,
                IsTruncated: st.IsTruncated,
                MarketHours: BuildMarketHoursSchedule(st.Plan.Symbol),
                FxLeg2ToEurSymbol: st.Plan.FxLeg2ToEurSymbol,
                FxLeg2Invert: st.Plan.FxLeg2Invert);
        }

        return coverage;
    }

    private MarketHoursSchedule? BuildMarketHoursSchedule(string symbolName)
    {
        if (!_symbols.Exists(symbolName))
            return null;
        var sym = _symbols.GetSymbol(symbolName);
        var sessions = sym?.MarketHours?.Sessions;
        if (sessions is null || sessions.Count == 0)
            return null;

        var list = new List<MarketTradingSessionUtc>(sessions.Count);
        for (var i = 0; i < sessions.Count; i++)
        {
            var s = sessions[i];
            list.Add(new MarketTradingSessionUtc(s.StartDay, s.StartTime, s.EndDay, s.EndTime));
        }
        return new MarketHoursSchedule(list);
    }

    private static long ToUtcMs(DateTime dt) =>
        new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
}
