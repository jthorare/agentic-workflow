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

            if (ConfigValues.Text(entry["path"]) is not { } path || !shown.Contains(path) || !seen.Add(path))
            {
                continue;
            }

            if (entry["why"] is JsonValue said && said.TryGetValue<string>(out var words) && !string.IsNullOrWhiteSpace(words))
            {
                reasons.Add(new Why(path, Short(words, MaxReasonCharacters)));
            }
        }

        return reasons.Count > 0 ? reasons : null;
    }
}
