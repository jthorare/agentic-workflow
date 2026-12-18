using System.Globalization;
using System.Text.Json;
using static Aw.Packets.Core.Kinds.Scoping.ScopeJson;

namespace Aw.Packets.Core.Kinds.Scoping;

/// <summary>
/// PKT-SCP-008: scope.json's lineage, run only after PKT-SCP-007 passed. The original digest matches the original, every
/// approval is signed and timed, amendments are numbered 1..n, each change names a live id (an add, an id never used),
/// and the effective digest matches the original with every amendment applied.
/// </summary>
internal static class ScopeLineageChecks
{
    /// <summary>Every lineage failure, by path.</summary>
    public static IEnumerable<(string Where, string Message, string Fix)> Failures(JsonElement root)
    {
        var original = root.GetProperty("original");
        if (!Approved(original))
        {
            yield return ("original.approval", "original.approval is missing, or has no signer or no RFC 3339 time.", "Record who approved the original brief and when: { \"by\", \"at\" }. An unavailable original needs the owner's confirmation the same way.");
        }

        var live = original.GetProperty("requirements").EnumerateArray().Select(static r => (Id: Checked(r, "id"), Text: Checked(r, "text"))).ToList();
        var exclusions = original.GetProperty("exclusions").EnumerateArray().Select(static e => e.GetString() ?? string.Empty).ToList();
        var originalHolds = string.Equals(ScopingChecks.ScopeDigest(live, exclusions), Checked(original, "digest"), StringComparison.Ordinal);
        if (!originalHolds)
        {
            yield return ("original.digest", "original.digest doesn't match the original requirements and exclusions: the frozen brief was edited.", "Restore the original as exported, and record the change as an approved amendment.");
        }

        var ever = live.Select(static r => r.Id).ToHashSet(StringComparer.Ordinal);
        var index = 0;
        foreach (var amendment in root.GetProperty("amendments").EnumerateArray())
        {
            foreach (var failure in Amendment(amendment, ++index, live, ever))
            {
                yield return failure;
            }
        }

        if (originalHolds && !string.Equals(ScopingChecks.ScopeDigest(live, exclusions), Checked(root, "effectiveDigest"), StringComparison.Ordinal))
        {
            yield return ("effectiveDigest", "effectiveDigest doesn't match the original with every amendment applied.", "Recompute effectiveDigest from the original and the amendments in order.");
        }
    }

    private static IEnumerable<(string Where, string Message, string Fix)> Amendment(JsonElement amendment, int expected, List<(string Id, string Text)> live, HashSet<string> ever)
    {
        var where = Position("amendments", expected - 1);
        var seq = amendment.GetProperty("seq").GetInt32();
        if (seq != expected)
        {
            yield return ($"{where}.seq", $"{where}.seq is {seq.ToString(CultureInfo.InvariantCulture)}; it is {expected.ToString(CultureInfo.InvariantCulture)}.", "Number the amendments 1, 2, 3 in the order the owner approved them.");
        }

        if (!Approved(amendment))
        {
            yield return ($"{where}.approval", $"{where}.approval is missing, or has no signer or no RFC 3339 time.", "Get the owner's approval for the amendment and record it as { \"by\", \"at\" }; an unapproved change is not part of the scope.");
        }

        var index = 0;
        foreach (var change in amendment.GetProperty("changes").EnumerateArray())
        {
            if (Apply(change, live, ever) is { } problem)
            {
                var at = Position($"{where}.changes", index);
                yield return (at, $"{at} {problem.Message}", problem.Fix);
            }

            index++;
        }
    }

    private static (string Message, string Fix)? Apply(JsonElement change, List<(string Id, string Text)> live, HashSet<string> ever)
    {
        var id = Checked(change, "id");
        var op = Checked(change, "op");
        if (string.Equals(op, "add", StringComparison.Ordinal))
        {
            if (!ever.Add(id))
            {
                return ($"adds {id}, which the scope already used.", "Give an added requirement a new id; a removed id is never reused.");
            }

            live.Add((id, Checked(change, "text")));
            return null;
        }

        var at = live.FindIndex(r => string.Equals(r.Id, id, StringComparison.Ordinal));
        if (at < 0)
        {
            return ($"changes {id}, which is not in the scope at this point.", "Name a requirement the scope holds before this amendment.");
        }

        if (string.Equals(op, "edit", StringComparison.Ordinal))
        {
            live[at] = (id, Checked(change, "text"));
        }
        else
        {
            live.RemoveAt(at);
        }

        return null;
    }
}
