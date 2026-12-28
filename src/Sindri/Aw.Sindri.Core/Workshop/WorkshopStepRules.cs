using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Workshop;

/// <summary>The rules one step of a workshop file keeps. A person approves what they read, so no text may hold a character that isn't seen.</summary>
internal static partial class WorkshopStepRules
{
    private const int MaxWords = 100;
    private const int MaxLength = 4000;

    // letters and marks that are drawn as nothing, or as a space, in the categories that Seen lets through
    private static readonly (int First, int Last)[] _blank =
        [(0x034F, 0x034F), (0x115F, 0x1160), (0x17B4, 0x17B5), (0x180B, 0x180F), (0x2800, 0x2800), (0x3164, 0x3164), (0xFE00, 0xFE0F), (0xFFA0, 0xFFA0), (0xE0100, 0xE01EF)];

    /// <summary>The first rule the step breaks, as the end of a sentence that starts with its name.</summary>
    /// <param name="step">The step.</param>
    /// <param name="servers">The names of the servers before it.</param>
    /// <returns>The problem, or null.</returns>
    internal static string? Problem(WorkshopStep step, IReadOnlySet<string> servers) =>
        Named(step) ?? Words(step) ?? Folder(step.Dir, "dir") ?? Folder(step.Settings, "settings") ?? Kind(step) ?? Ports(step, servers);

    /// <summary>A name for a message: itself, or a fixed word when it isn't a plain name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>Text that is safe to print.</returns>
    internal static string Printable(string name) => Name.IsMatch(name) ? name : "?";

    private static string? Named(WorkshopStep step) => Name.IsMatch(step.Name) ? null : "needs a name of 1 to 40 lower-case letters, digits and '-', starting with a letter";

    private static string? Words(WorkshopStep step)
    {
        if (step.Run.Count is 0 or > MaxWords || string.IsNullOrWhiteSpace(step.Run[0]))
        {
            return "needs \"run\": a program and at most 99 arguments";
        }

        return step.Run.All(Seen) ? null : "has a word in \"run\" that is too long or holds a character that isn't seen";
    }

    private static string? Folder(string? path, string field)
    {
        if (path is null)
        {
            return null;
        }

        var inside = path.Length > 0 && path[0] is not ('/' or '~') && Seen(path) && !path.Contains('\\', StringComparison.Ordinal) && !path.Split('/').Contains("..", StringComparer.Ordinal);
        return inside ? null : $"needs a path inside the worktree as \"{field}\"";
    }

    private static string? Kind(WorkshopStep step) => step.Kind switch
    {
        WorkshopStepKind.Server => step.Ready is { } ready && ReadyPath.IsMatch(ready) ? null : "is a server and needs \"ready\", a path that starts with one '/'",
        WorkshopStepKind.Command => step.Ready is null && !step.Open ? null : "is a command, so it has no \"ready\" and no \"open\"",
        _ => "needs \"kind\": command or server",
    };

    private static string? Ports(WorkshopStep step, IReadOnlySet<string> servers)
    {
        foreach (var match in step.Run.SelectMany(static word => WorkshopPorts.Find(word)))
        {
            if (match.Length == 0 && step.Kind != WorkshopStepKind.Server)
            {
                return "is a command and has no port of its own for {port}";
            }

            if (match.Length > 0 && !servers.Contains(match))
            {
                return "uses {port:…} of a server that isn't an earlier step";
            }
        }

        return null;
    }

    private static bool Seen(string text) => text.Length <= MaxLength && text.EnumerateRunes().All(static r => r.Value == ' ' || (!_blank.Any(b => r.Value >= b.First && r.Value <= b.Last) && System.Text.Rune.GetUnicodeCategory(r) is not (UnicodeCategory.Control or UnicodeCategory.SpaceSeparator
        or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse or UnicodeCategory.Surrogate or UnicodeCategory.OtherNotAssigned)));

    [GeneratedRegex("^[a-z][a-z0-9-]{0,39}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Name { get; }

    [GeneratedRegex("^/(?!/)[!-~]{0,500}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ReadyPath { get; }
}
