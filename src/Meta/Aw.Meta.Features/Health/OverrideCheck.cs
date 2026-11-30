using System.Text.Json;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.Health;

/// <summary>
/// Counts how often the retry guard was overridden on purpose (problem.overridden events, kept 7 days, the newest 500 read, so
/// the count stops at 500) and reads the reasons of the last three, for the advisory line. A log that can't be read shows none.
/// </summary>
/// <param name="events">The event log.</param>
internal sealed class OverrideCheck(IMetaEventStore events)
{
    private const int MaxOverrideEvents = 500;
    private const int LastReasons = 3;

    /// <summary>The count of overrides and the last three reasons, oldest first; 0 and null when there are none.</summary>
    internal async ValueTask<(int Count, IReadOnlyList<string>? Reasons)> Read(CancellationToken cancellationToken)
    {
        var newest = await events.ReadNewest("problem.overridden", lane: null, MaxOverrideEvents, cancellationToken).ConfigureAwait(false);
        if (newest.IsError || newest.Value.Count == 0)
        {
            return (0, null);
        }

        IReadOnlyList<string> reasons = [.. newest.Value.TakeLast(LastReasons).Select(static e => ReasonOf(e.Fields)).Where(static r => r.Length > 0)];
        return (newest.Value.Count, reasons);
    }

    private static string ReasonOf(string fields)
    {
        try
        {
            using var document = JsonDocument.Parse(fields);
            return document.RootElement.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.String ? reason.GetString() ?? string.Empty : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }
}
