using System.Globalization;
using Aw.Sindri.Core.PublicText;

namespace Aw.Sindri.Features.PublicCheck;

/// <summary>A file's, folder's or branch's own name can be the private text, and every finding of it would repeat that name.</summary>
internal static class HiddenSources
{
    private const string Removed = " (removed line)";

    internal static IReadOnlyList<PublicFinding> Of(IReadOnlyList<PublicFinding> findings, Func<string, bool> isPrivate)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        return
        [
            .. findings
                .OrderBy(static f => f.Source, StringComparer.Ordinal).ThenBy(static f => f.Line).ThenBy(static f => f.Rule)
                .Select(f => f with { Source = Shown(f.Source, names, isPrivate) }),
        ];
    }

    // 'commit <sha> <path>' keeps the commit, so the file can still be found
    private static string Shown(string source, Dictionary<string, string> names, Func<string, bool> isPrivate)
    {
        var words = source.Split(' ', 3);
        var (kept, name) = words is ["commit", var sha, var rest] ? ($"commit {sha} ", rest) : (string.Empty, source);
        var removed = name.EndsWith(Removed, StringComparison.Ordinal) ? Removed : string.Empty;
        name = name[..^removed.Length];
        if (!names.TryGetValue(name, out var shown))
        {
            shown = isPrivate(name) ? string.Create(CultureInfo.InvariantCulture, $"(hidden name {names.Count + 1})") : name;
            names[name] = shown;
        }

        return kept + shown + removed;
    }
}
