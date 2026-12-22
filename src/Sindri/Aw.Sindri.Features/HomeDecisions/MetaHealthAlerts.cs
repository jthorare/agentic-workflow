using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>
/// The health alerts the newest events of an aw-meta team leave open (issue 4918, Boards D12): a 'lane.down' with no later 'lane.up' of the same lane, and a 'problem.escalated' with no later
/// 'problem.resolved' of the same session and key. A kind aw-meta adds later raises nothing. A name that could climb out of a key (a '/' or a space) or a field that is not JSON raises nothing either.
/// </summary>
internal static partial class MetaHealthAlerts
{
    /// <summary>The alerts open after <paramref name="events"/>, oldest first.</summary>
    /// <param name="events">The team's newest events.</param>
    /// <returns>The open alerts.</returns>
    internal static IReadOnlyList<MetaAlert> Open(IReadOnlyList<MetaEventRow> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var open = new Dictionary<string, MetaAlert>(StringComparer.Ordinal);
        foreach (var e in events.OrderBy(static e => e.Id))
        {
            using var fields = Parse(e.Fields);
            var root = fields?.RootElement;
            if (IsOneOf(e.Kind, "lane.down", "lane.up"))
            {
                Lane(open, e, root);
            }
            else if (IsOneOf(e.Kind, "problem.escalated", "problem.resolved"))
            {
                Problem(open, e, root);
            }
        }

        return [.. open.Values.OrderBy(static a => a.EventId)];
    }

    private static bool IsOneOf(string kind, string first, string second) =>
        string.Equals(kind, first, StringComparison.Ordinal) || string.Equals(kind, second, StringComparison.Ordinal);

    private static void Lane(Dictionary<string, MetaAlert> open, MetaEventRow e, JsonElement? root)
    {
        if (Name(e.Lane ?? Text(root, "lane")) is not { } lane)
        {
            return;
        }

        var id = $"lane-down:{lane}";
        if (string.Equals(e.Kind, "lane.up", StringComparison.Ordinal))
        {
            _ = open.Remove(id);
            return;
        }

        var reason = Text(root, "reason");
        open[id] = new MetaAlert(id, reason is null ? $"Lane {lane} is down" : $"Lane {lane} is down: {reason}", lane, "lane down", e.Id, e.At, HomeChannel.Minion);
    }

    private static void Problem(Dictionary<string, MetaAlert> open, MetaEventRow e, JsonElement? root)
    {
        if (Name(Text(root, "session")) is not { } session || Text(root, "key") is not { Length: > 0 } rawKey)
        {
            return;
        }

        // why: aw-meta's problem key is "session|kind|resource|policy" and holds '|' and '/', which a decision key and a row id refuse, so the id carries a short hash of the whole key
        var id = $"problem:{session}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rawKey)))[..12]}";
        if (string.Equals(e.Kind, "problem.resolved", StringComparison.Ordinal))
        {
            _ = open.Remove(id);
            return;
        }

        var text = $"Session {session} is stuck ({Text(root, "kind") ?? "problem"}, tier {Text(root, "tier") ?? "?"})";
        open[id] = new MetaAlert(id, text, session, "stuck", e.Id, e.At, HomeChannel.Owner);
    }

    // why: a name goes into a decision key ('meta:<team>/alert:<id>', split on '/') and a row id (no space), so only plain names pass
    private static string? Name(string? text) => text is not null && PlainName.IsMatch(text) ? text : null;

    private static JsonDocument? Parse(string text)
    {
        try
        {
            return JsonDocument.Parse(text);
        }
        catch (JsonException)   // boundary: another program's event log
        {
            return null;
        }
    }

    private static string? Text(JsonElement? root, string name)
    {
        if (root is not { ValueKind: JsonValueKind.Object } o || !o.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ValueKind == JsonValueKind.Number ? value.GetRawText() : null;
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlainName { get; }
}
