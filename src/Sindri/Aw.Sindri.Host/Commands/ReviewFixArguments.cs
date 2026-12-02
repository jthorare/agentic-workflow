using System.Globalization;

namespace Aw.Sindri.Host.Commands;

/// <summary>The words of 'sindri review fix' (#4859): the PR as 'owner/repo#number' or 'owner/repo/number', the text, then the flags in any order.</summary>
internal sealed record ReviewFixArguments(string Owner, string Repo, int Number, string Text, string Kind, string? Head, string? Source, string? Path, int? Line, string? Side, string? Item, bool Json)
{
    private static readonly string[] _kinds = ["check", "requirement", "line"];

    /// <summary>Reads the words.</summary>
    /// <param name="pr">The PR.</param>
    /// <param name="text">What needs fixing.</param>
    /// <param name="flags">The flags after the text.</param>
    /// <returns>The arguments, or null when a word is wrong (the caller prints the usage).</returns>
    internal static ReviewFixArguments? Parse(string pr, string text, string[] flags)
    {
        if (Pr(pr) is not { } target || string.IsNullOrWhiteSpace(text) || Flags(flags) is not { } f)
        {
            return null;
        }

        var kind = f.GetValueOrDefault("--kind") ?? "check";
        return ShapeOk(kind, f) && TryLine(f, out var line)
            ? new ReviewFixArguments(target.Owner, target.Repo, target.Number, text, kind, f.GetValueOrDefault("--head"), f.GetValueOrDefault("--source"), f.GetValueOrDefault("--path"), line, f.GetValueOrDefault("--side"), f.GetValueOrDefault("--item"), f.ContainsKey("--json"))
            : null;
    }

    // the kind is known, a given head is 40 hex digits, a given side is new or old
    private static bool ShapeOk(string kind, Dictionary<string, string?> flags) =>
        _kinds.Contains(kind, StringComparer.Ordinal)
        && (flags.GetValueOrDefault("--head") is not { } head || IsSha(head))
        && (flags.GetValueOrDefault("--side") is not { } side || string.Equals(side, "new", StringComparison.Ordinal) || string.Equals(side, "old", StringComparison.Ordinal));

    private static bool TryLine(Dictionary<string, string?> flags, out int? line)
    {
        line = null;
        if (flags.GetValueOrDefault("--line") is not { } text)
        {
            return true;
        }

        var ok = int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number);
        line = ok ? number : null;
        return ok;
    }

    private static (string Owner, string Repo, int Number)? Pr(string pr)
    {
        var cut = pr.LastIndexOfAny(['#', '/']);
        var slash = cut > 0 ? pr.IndexOf('/', StringComparison.Ordinal) : -1;
        if (slash <= 0 || slash >= cut - 1 || !int.TryParse(pr.AsSpan(cut + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 1)
        {
            return null;
        }

        return (pr[..slash], pr[(slash + 1)..cut], number);
    }

    private static bool IsSha(string value) => value.Length == 40 && value.All(char.IsAsciiHexDigit);

    // '--json' alone; every other flag takes the next word. A repeated or unknown flag is wrong.
    private static Dictionary<string, string?>? Flags(string[] flags)
    {
        var found = new Dictionary<string, string?>(StringComparer.Ordinal);
        string[] known = ["--kind", "--head", "--source", "--path", "--line", "--side", "--item"];
        for (var i = 0; i < flags.Length; i++)
        {
            var flag = flags[i];
            var takesValue = known.Contains(flag, StringComparer.Ordinal);
            if (!(takesValue && i + 1 < flags.Length) && !string.Equals(flag, "--json", StringComparison.Ordinal))
            {
                return null;
            }

            if (!found.TryAdd(flag, takesValue ? flags[++i] : null))
            {
                return null;
            }
        }

        return found;
    }
}
