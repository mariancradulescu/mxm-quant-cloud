// MXM Gate 1 (2026-12-24 17:33): async bounded native TICK history loader for the pre-flow market evidence.
// Extracts the broker's own recorded Bid/Ask ticks (cTrader MarketData.GetTicksAsync + Ticks.LoadMoreHistoryAsync) back to the
// instant required by CleanSlatePreFlowEvidenceFactory.PlanTradedSymbolWindows. In memory only (ZERO STORAGE LOCAL), no orders.
// Fail-closed: if the history does not reach the required instant (max load steps, provider returns no more ticks, exception,
// null collection, non-finite or crossed quote), the symbol is marked IsTruncated and the interval builder refuses.
#nullable enable
using System;
using System.Collections.Generic;
using cAlgo.API;
using cAlgo.API.Internals;
using Mxm.Core.CleanSlate;

namespace Mxm.Cloud;

public sealed class CleanSlateTickHistoryLoader
{
    public const int DefaultMaxLoadStepsPerSymbol = 400;

    private sealed class State
    {
        public required string Symbol { get; init; }
        public required long RequiredAtOrBeforeUtcMs { get; init; }
        public Ticks? Ticks { get; set; }
        public int LoadSteps { get; set; }
        public bool Completed { get; set; }
        public bool IsTruncated { get; set; }
    }

    private readonly MarketData _marketData;
    private readonly int _maxLoadStepsPerSymbol;
    private readonly Dictionary<string, State> _states = new(StringComparer.Ordinal);
    private Action<IReadOnlyDictionary<string, (IReadOnlyList<HistoricalTickPoint> Ticks, bool IsTruncated)>>? _onCompleted;
    private bool _completionFired;

    public bool IsLoading { get; private set; }

    public CleanSlateTickHistoryLoader(MarketData marketData, int maxLoadStepsPerSymbol = DefaultMaxLoadStepsPerSymbol)
    {
        _marketData = marketData ?? throw new ArgumentNullException(nameof(marketData));
        _maxLoadStepsPerSymbol = Math.Max(1, maxLoadStepsPerSymbol);
    }

    public void BeginLoad(
        IReadOnlyDictionary<string, long> requiredAtOrBeforeBySymbol,
        Action<IReadOnlyDictionary<string, (IReadOnlyList<HistoricalTickPoint> Ticks, bool IsTruncated)>> onCompleted)
    {
        _onCompleted = onCompleted ?? throw new ArgumentNullException(nameof(onCompleted));
        _states.Clear();
        _completionFired = false;
        foreach (var kv in requiredAtOrBeforeBySymbol)
            if (!string.IsNullOrWhiteSpace(kv.Key))
                _states[kv.Key] = new State { Symbol = kv.Key, RequiredAtOrBeforeUtcMs = kv.Value };
        if (_states.Count == 0)
        {
            _completionFired = true;
            IsLoading = false;
            _onCompleted(new Dictionary<string, (IReadOnlyList<HistoricalTickPoint>, bool)>(StringComparer.Ordinal));
            return;
        }

        IsLoading = true;
        foreach (var st in new List<State>(_states.Values))
        {
            try { _marketData.GetTicksAsync(st.Symbol, ticks => { st.Ticks = ticks; Continue(st); }); }
            catch (Exception) { Fail(st); }
        }
    }

    private void Continue(State st)
    {
        var ticks = st.Ticks;
        if (ticks is null) { Fail(st); return; }
        if (ticks.Count > 0 && ToUtcMs(ticks[0].Time) <= st.RequiredAtOrBeforeUtcMs)
        {
            st.IsTruncated = false;
            st.Completed = true;
            TryFinalize();
            return;
        }
        if (st.LoadSteps >= _maxLoadStepsPerSymbol) { Fail(st); return; }
        st.LoadSteps++;
        try
        {
            ticks.LoadMoreHistoryAsync(args =>
            {
                if (args is null || args.Count <= 0)
                {
                    st.IsTruncated = ticks.Count == 0 || ToUtcMs(ticks[0].Time) > st.RequiredAtOrBeforeUtcMs;
                    st.Completed = true;
                    TryFinalize();
                    return;
                }
                Continue(st);
            });
        }
        catch (Exception) { Fail(st); }
    }

    private void Fail(State st)
    {
        st.IsTruncated = true;
        st.Completed = true;
        TryFinalize();
    }

    private void TryFinalize()
    {
        if (_completionFired) return;
        foreach (var kv in _states)
            if (!kv.Value.Completed) return;
        _completionFired = true;
        IsLoading = false;

        var result = new Dictionary<string, (IReadOnlyList<HistoricalTickPoint>, bool)>(_states.Count, StringComparer.Ordinal);
        foreach (var kv in _states)
        {
            var st = kv.Value;
            var list = new List<HistoricalTickPoint>();
            var truncated = st.IsTruncated || st.Ticks is null;
            if (st.Ticks is not null)
            {
                for (var i = 0; i < st.Ticks.Count; i++)
                {
                    var t = st.Ticks[i];
                    if (!double.IsFinite(t.Bid) || !double.IsFinite(t.Ask) || t.Bid <= 0d || t.Ask < t.Bid)
                    {
                        truncated = true; // never repair or drop a recorded quote silently
                        break;
                    }
                    list.Add(new HistoricalTickPoint(ToUtcMs(t.Time), (decimal)t.Bid, (decimal)t.Ask));
                }
            }
            result[st.Symbol] = (list, truncated);
        }
        _onCompleted?.Invoke(result);
    }

    private static long ToUtcMs(DateTime dt) =>
        new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
}
