using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Infrastructure.Profile;

/// <summary>Adding one entry to a list of the profile (continued): a block list or a flow list on one line; a missing list is created as one.</summary>
internal static partial class ProfileKeyText
{
    /// <summary>Adds <paramref name="item"/> at the end of the list <paramref name="keyPath"/> in <paramref name="text"/>.</summary>
    /// <param name="text">The profile file's text.</param>
    /// <param name="keyPath">The dotted key.</param>
    /// <param name="item">The entry.</param>
    /// <returns>The edited text; SND-CLI-003 for a bad key or an entry over several lines; SND-PROFILE-002 for a layout it won't edit.</returns>
    internal static Result<string> Add(string text, string keyPath, string item)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(keyPath);
        ArgumentNullException.ThrowIfNull(item);
        var parts = keyPath.Split('.');
        if (parts.Any(static p => !IsSegment(p)) || item.AsSpan().ContainsAny('\n', '\r'))
        {
            return SindriErrors.InvalidInput.With($"'{keyPath}' must be a dotted key and its new entry one line");
        }

        var lines = new List<string>(text.Split('\n'));
        var cr = text.Contains("\r\n", StringComparison.Ordinal) ? "\r" : string.Empty;
        var parent = -1;
        for (var i = 0; i < parts.Length; i++)
        {
            var found = Find(lines, parent, parts[i]);
            if (found < 0)
            {
                return Create(lines, parent, (parts[i..], string.Join('.', parts[..i])), $"[{Scalar(item)}]", cr);
            }

            if (i < parts.Length - 1 && Split(lines[found]).Value.Length > 0)
            {
                return Refuse(string.Join('.', parts[..(i + 1)]), "is written in flow style or holds a single value, not a block map");
            }

            parent = found;
        }

        return Append(lines, parent, keyPath, (Scalar(item), cr));
    }

    private static Result<string> Append(List<string> lines, int at, string keyPath, (string Item, string Cr) added)
    {
        var (head, existing, suffix) = Split(lines[at]);
        if (existing.StartsWith('[') && existing.EndsWith(']'))
        {
            var inner = existing[1..^1].Trim().TrimEnd(',');
            lines[at] = $"{head} [{(inner.Length == 0 ? added.Item : inner + ", " + added.Item)}]{suffix}";
        }
        else if (existing.Length == 0 && LastItem(lines, at) is var last and >= 0)
        {
            lines.Insert(last + 1, new string(' ', YamlProfileLines.Indent(lines[last])) + "- " + added.Item + added.Cr);
        }
        else if (existing.Length == 0 && Block(lines, at).Indent < 0)
        {
            lines[at] = $"{head} [{added.Item}]{suffix}";
        }
        else
        {
            return Refuse(keyPath, "is not a list on one line or a block list");
        }

        return string.Join('\n', lines);
    }

    // The first line of the last entry of the block list under the key at `at`, or -1 when there is no such list. An entry of several lines ends the search, and the read-back then refuses the edit.
    private static int LastItem(List<string> lines, int at)
    {
        var first = lines.FindIndex(at + 1, static l => !IsBlankOrComment(l));
        if (first < 0 || !IsListItem(lines[first]) || YamlProfileLines.Indent(lines[first]) < YamlProfileLines.Indent(lines[at]))
        {
            return -1;
        }

        var end = lines.FindIndex(first, l => !IsBlankOrComment(l) && !(IsListItem(l) && YamlProfileLines.Indent(l) == YamlProfileLines.Indent(lines[first])));
        return lines.FindLastIndex((end < 0 ? lines.Count : end) - 1, IsListItem);
    }
}
