using System.Text.RegularExpressions;

namespace Aw.Sindri.Features.RunReviewAction;

/// <summary>
/// Builds the script of a custom review action (#5525 R3): {url}, {number}, {repo}, {head} and {base} become the PR's values, each one single-quoted so a branch named
/// <c language="text">x'; rm -rf ~; '</c> stays one word. One pass: a value that itself holds <c language="text">{base}</c> is never replaced again. Any other brace text stays as written.
/// </summary>
internal static partial class ReviewActionScript
{
    /// <summary>Replaces the placeholders in the template.</summary>
    /// <param name="template">The command with placeholders.</param>
    /// <param name="values">The value of each placeholder name (url, number, repo, head, base).</param>
    /// <returns>The script.</returns>
    internal static string Build(string template, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(values);
        return Placeholder.Replace(template, match => values.TryGetValue(match.Groups["name"].Value, out var value) ? Quote(value) : match.Value);
    }

    /// <summary>One value as one POSIX shell word: wrapped in single quotes, each single quote written as '\'' .</summary>
    /// <param name="value">The value.</param>
    /// <returns>The quoted word.</returns>
    internal static string Quote(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
    }

    [GeneratedRegex("\\{(?<name>url|number|repo|head|base)\\}", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Placeholder { get; }
}
