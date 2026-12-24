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
        return Placeholder.Replace(template, match => values.TryGetValue(match.Groups["name"].Value, out var value) ? Put(value, QuoteAt(template, match.Index)) : match.Value);
    }

    private enum Context
    {
        Bare,
        Single,
        Double,
    }

    // Each value fits the quoting the author put around the placeholder: bare gets its own single quotes, inside '...' a quote is closed and reopened, inside "..." the four characters
    // the shell still reads are escaped. So git switch "{head}" is as safe as git switch {head}.
    private static string Put(string value, Context context) => context switch
    {
        Context.Single => value.Replace("'", "'\\''", StringComparison.Ordinal),
        Context.Double => EscapeDouble(value),
        Context.Bare => Quote(value),
        _ => throw new ArgumentOutOfRangeException(nameof(context), context, message: null),
    };

    private static string EscapeDouble(string value)
    {
        var text = new System.Text.StringBuilder(value.Length + 8);
        foreach (var c in value)
        {
            if (c is '\\' or '"' or '$' or '`')
            {
                _ = text.Append('\\');
            }

            _ = text.Append(c);
        }

        return text.ToString();
    }

    // The quote state at an index of the template: a backslash outside single quotes skips the next character.
    private static Context QuoteAt(string template, int index)
    {
        var state = Context.Bare;
        for (var i = 0; i < index; i++)
        {
            var c = template[i];
            state = (state, c) switch
            {
                (Context.Bare, '\'') => Context.Single,
                (Context.Bare, '"') => Context.Double,
                (Context.Single, '\'') => Context.Bare,
                (Context.Double, '"') => Context.Bare,
                _ => state,
            };
            if (c == '\\' && state != Context.Single)
            {
                i++;
            }
        }

        return state;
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
