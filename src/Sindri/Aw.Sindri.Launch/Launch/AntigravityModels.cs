using System.Text.RegularExpressions;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Reads the output of 'agy models': tab- or column-separated lines '&lt;slug&gt;\t&lt;Display Name&gt;', ignoring spinner and status headers such as 'Fetching available models...'.</summary>
internal static partial class AntigravityModels
{
    /// <summary>Parses the output of 'agy models'.</summary>
    /// <param name="output">The command's stdout, or null when it failed.</param>
    /// <returns>The discovered models, in printed order; empty when no model lines were parsed.</returns>
    public static IReadOnlyList<ModelFacts> Read(string? output)
    {
        var models = new List<ModelFacts>();
        if (string.IsNullOrWhiteSpace(output))
        {
            return models;
        }

        foreach (var raw in Escapes.Replace(output, string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("Fetching ", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (Row.Match(line) is { Success: true } row && models.TrueForAll(m => !string.Equals(m.Slug, row.Groups["id"].Value, StringComparison.Ordinal)))
            {
                models.Add(new ModelFacts(row.Groups["id"].Value, row.Groups["name"].Value.Trim(), ModelSource.Discovered) { Efforts = EffortLevels.Antigravity });
            }
        }

        return models;
    }

    [GeneratedRegex(@"\x1B\[[0-9;]*[A-Za-z]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Escapes { get; }

    [GeneratedRegex(@"^(?<id>[A-Za-z0-9][A-Za-z0-9._:/@+-]*)(?:\t+|\s{2,})(?<name>\S.*)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Row { get; }
}
