using System.Text.RegularExpressions;

namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// ARCH-JSON-CLOSED-001 (issue 5664): SindriJsonContext.cs takes no new row, because every team's pull requests met in it.
/// The list holds the types it may still declare; removing one from the file is fine.
/// </summary>
internal static partial class ClosedContextRules
{
    public const string Id = "ARCH-JSON-CLOSED-001";

    private const string Fix = "put the row in the context of your area instead: SindriEngineJsonContext.cs (linux), "
        + "SindriBoardsJsonContext.cs (work) or SindriRemoteJsonContext.cs (mac), all in src/Sindri/Aw.Sindri.Host";

    public static IReadOnlyList<Violation> Check(string context, IReadOnlyCollection<string> allowed) =>
        [.. Row.Matches(context).Select(m => m.Groups["type"].Value).Distinct(StringComparer.Ordinal)
            .Where(type => !allowed.Contains(type, StringComparer.Ordinal))
            .Select(type => new Violation(Id, $"SindriJsonContext.cs has a new row for {type}; the file is closed for new rows", Fix))];

    [GeneratedRegex(@"JsonSerializable\(\s*typeof\((?<type>[^()]+)\)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Row { get; }
}
