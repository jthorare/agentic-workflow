using System.Text.Json.Nodes;

namespace Aw.Sindri.Core.Graph.Blocks;

public sealed partial class PrReviewReportBlock
{
    private List<Why>? Reasons(BlockContext context, string? reviewer, HashSet<string> shown)
    {
        if (context.Peek(reviewer + ".reasons") is not JsonArray entries)
        {
            return null;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var reasons = new List<Why>();
        foreach (var entry in entries.OfType<JsonObject>())
        {
            if (reasons.Count >= MaxReasons)
            {
                break;
            }

            if (Reason(entry, shown, seen) is { } reason)
            {
                reasons.Add(reason);
            }
        }

        return reasons.Count > 0 ? reasons : null;
    }

    private Why? Reason(JsonObject entry, HashSet<string> shown, HashSet<string> seen)
    {
        if (ConfigValues.Text(entry["path"]) is not { } path || !shown.Contains(path) || !seen.Add(path))
        {
            return null;
        }

        if (entry["why"] is not JsonValue said || !said.TryGetValue<string>(out var words) || string.IsNullOrWhiteSpace(words))
        {
            return null;
        }

        return new Why(path, Short(words, MaxReasonCharacters));
    }
}
