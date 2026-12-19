// MXM Val 4 / Stream W4-A (P2.1): Deterministic Cloud Execution Gateway & DryRunExecutionGateway.
//
// Guarantees:
//   * DryRunExecutionGateway is the ONLY default gateway (IsLiveExecutionEnabled == false, ZERO real orders).
//   * Full deterministic pre-flight validation:
//       - IsTradingEnabled
//       - MarketHoursIsOpened
//       - NormalizeVolumeInUnits(..., RoundingMode.Down) within [MinVolumeUnits, MaxVolumeUnits]
//       - MinStopLossDistance
//       - Idempotent Label deduplication across open Positions + PendingOrders + History
//   * Compiled unconditionally into the default .algo (AccessRights.None, ZERO LocalStorage).
#nullable enable
using System;
using System.Collections.Generic;
using Mxm.Core.CleanSlate;

namespace Mxm.Cloud;

public sealed record CloudExecutionPreFlightContext(
    bool IsTradingEnabled,
    bool MarketHoursIsOpened,
    decimal MinVolumeUnits,
    decimal VolumeStepUnits,
    decimal MaxVolumeUnits,
    decimal MinStopLossDistancePrice,
    IReadOnlyCollection<string> ExistingOpenPositionLabels,
    IReadOnlyCollection<string> ExistingPendingOrderLabels,
    IReadOnlyCollection<string> ExistingHistoryLabels,
    IReadOnlyCollection<string> OpenPositionIds,
    CleanSlateFillRevalidationRequest? FillRevalidation = null);

public sealed record CloudEntryExecutionRequest(
    long TimestampUtcMs,
    string Symbol,
    int Direction,
    decimal RequestedVolumeUnits,
    decimal EntryPrice,
    decimal StopPrice,
    int HorizonBars,
    string Label,
    string Reason);

public sealed record CloudCloseExecutionRequest(
    long TimestampUtcMs,
    string PositionId,
    string Symbol,
    decimal VolumeUnits,
    string Reason);

public sealed record CloudExecutionReceipt(
    long TimestampUtcMs,
    string Action,
    string Symbol,
    string? PositionId,
    string? Label,
    decimal NormalizedVolumeUnits,
    bool PreFlightPassed,
    bool OrderTransmitted,
    string Reason);

public interface ICloudExecutionGateway
{
    bool IsLiveExecutionEnabled { get; }
    CloudExecutionReceipt SubmitEntry(CloudEntryExecutionRequest request, CloudExecutionPreFlightContext context);
    CloudExecutionReceipt SubmitClose(CloudCloseExecutionRequest request, CloudExecutionPreFlightContext context);
}

/// <summary>
/// Deterministic dry-run execution gateway (default and ONLY operational gateway in W4-A).
/// Performs full broker pre-flight &amp; idempotency validation while guaranteeing OrderTransmitted == false (0 real orders).
/// </summary>
public sealed class DryRunExecutionGateway : ICloudExecutionGateway
{
    private readonly List<CloudExecutionReceipt> _receipts = new();
    private readonly HashSet<string> _submittedDryRunLabels = new(StringComparer.Ordinal);

    public bool IsLiveExecutionEnabled => false;
    public IReadOnlyList<CloudExecutionReceipt> Receipts => _receipts;

    public static decimal NormalizeVolumeDown(decimal requestedVolumeUnits, decimal minVolumeUnits, decimal volumeStepUnits, decimal maxVolumeUnits)
    {
        if (requestedVolumeUnits <= 0m || minVolumeUnits <= 0m || volumeStepUnits <= 0m || maxVolumeUnits < minVolumeUnits)
            return 0m;

        var capped = Math.Min(requestedVolumeUnits, maxVolumeUnits);
        var steps = Math.Floor(capped / volumeStepUnits);
        var normalized = steps * volumeStepUnits;
        return normalized >= minVolumeUnits ? normalized : 0m;
    }

    public CloudExecutionReceipt SubmitEntry(CloudEntryExecutionRequest request, CloudExecutionPreFlightContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);

        CloudExecutionReceipt Reject(string reason, decimal normVol = 0m)
        {
            var r = new CloudExecutionReceipt(
                TimestampUtcMs: request.TimestampUtcMs,
                Action: "ENTRY",
                Symbol: request.Symbol,
                PositionId: null,
                Label: request.Label,
                NormalizedVolumeUnits: normVol,
                PreFlightPassed: false,
                OrderTransmitted: false,
                Reason: reason);
            _receipts.Add(r);
            return r;
        }

        if (!context.IsTradingEnabled)
            return Reject("PREFLIGHT_TRADING_DISABLED");

        if (!context.MarketHoursIsOpened)
            return Reject("PREFLIGHT_MARKET_CLOSED");

        if (string.IsNullOrWhiteSpace(request.Label) || !CleanSlateOrderLabel.TryParse(request.Label, out _))
            return Reject("PREFLIGHT_INVALID_IDEMPOTENT_LABEL");

        if (ContainsOrdinal(context.ExistingOpenPositionLabels, request.Label) ||
            ContainsOrdinal(context.ExistingPendingOrderLabels, request.Label) ||
            ContainsOrdinal(context.ExistingHistoryLabels, request.Label) ||
            _submittedDryRunLabels.Contains(request.Label))
        {
            return Reject("PREFLIGHT_DUPLICATE_LABEL");
        }

        var normalizedVol = NormalizeVolumeDown(
            request.RequestedVolumeUnits,
            context.MinVolumeUnits,
            context.VolumeStepUnits,
            context.MaxVolumeUnits);
        if (normalizedVol <= 0m)
            return Reject("PREFLIGHT_VOLUME_BELOW_MIN_OR_INVALID");

        if (request.EntryPrice <= 0m || request.StopPrice <= 0m)
            return Reject("PREFLIGHT_INVALID_ENTRY_OR_STOP_PRICE", normalizedVol);

        var stopDist = Math.Abs(request.EntryPrice - request.StopPrice);
        if (stopDist < context.MinStopLossDistancePrice)
            return Reject("PREFLIGHT_STOP_TOO_CLOSE", normalizedVol);

        if ((request.Direction > 0 && request.StopPrice >= request.EntryPrice) ||
            (request.Direction < 0 && request.StopPrice <= request.EntryPrice))
        {
            return Reject("PREFLIGHT_STOP_WRONG_SIDE", normalizedVol);
        }

        // SEM-M4 & R1-M3 (docs/OWNER_SPEC.md:119): Deterministic post-decision / pre-fill revalidation is MANDATORY (fail-closed if missing).
        if (context.FillRevalidation is null)
            return Reject("PREFLIGHT_MISSING_FILL_REVALIDATION", normalizedVol);

        var revalReq = context.FillRevalidation with { VolumeUnits = normalizedVol };
        var reval = CleanSlateFillRevalidator.Validate(revalReq);
        if (!reval.Passed)
            return Reject(reval.Reason, normalizedVol);

        _submittedDryRunLabels.Add(request.Label);
        var ok = new CloudExecutionReceipt(
            TimestampUtcMs: request.TimestampUtcMs,
            Action: "ENTRY",
            Symbol: request.Symbol,
            PositionId: null,
            Label: request.Label,
            NormalizedVolumeUnits: normalizedVol,
            PreFlightPassed: true,
            OrderTransmitted: false,
            Reason: "DRY_RUN_NO_ORDER_SENT");
        _receipts.Add(ok);
        return ok;
    }

    public CloudExecutionReceipt SubmitClose(CloudCloseExecutionRequest request, CloudExecutionPreFlightContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);

        CloudExecutionReceipt Reject(string reason)
        {
            var r = new CloudExecutionReceipt(
                TimestampUtcMs: request.TimestampUtcMs,
                Action: "CLOSE",
                Symbol: request.Symbol,
                PositionId: request.PositionId,
                Label: null,
                NormalizedVolumeUnits: 0m,
                PreFlightPassed: false,
                OrderTransmitted: false,
                Reason: reason);
            _receipts.Add(r);
            return r;
        }

        if (string.IsNullOrWhiteSpace(request.PositionId) || !ContainsOrdinal(context.OpenPositionIds, request.PositionId))
            return Reject("PREFLIGHT_POSITION_NOT_FOUND");

        if (!context.MarketHoursIsOpened)
            return Reject("PREFLIGHT_MARKET_CLOSED");

        var ok = new CloudExecutionReceipt(
            TimestampUtcMs: request.TimestampUtcMs,
            Action: "CLOSE",
            Symbol: request.Symbol,
            PositionId: request.PositionId,
            Label: null,
            NormalizedVolumeUnits: request.VolumeUnits,
            PreFlightPassed: true,
            OrderTransmitted: false,
            Reason: $"DRY_RUN_CLOSE_NO_ORDER_SENT:{request.Reason}");
        _receipts.Add(ok);
        return ok;
    }

    private static bool ContainsOrdinal(IReadOnlyCollection<string>? items, string target)
    {
        if (items is null || items.Count == 0)
            return false;
        foreach (var item in items)
        {
            if (string.Equals(item, target, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
