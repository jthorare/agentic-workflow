using System.Globalization;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>Parsed arguments of 'sindri review fix' (#4859) and the PR reference parser shared with 'sindri review action'.</summary>
/// <param name="Pull">The target PR.</param>
/// <param name="Body">The request body for POST /sindri/reviews/{owner}/{repo}/{number}/fix.</param>
/// <param name="Json">Print raw JSON.</param>
/// <param name="NoStart">Never start serve when it is down.</param>
internal sealed record ReviewFixArgs(ReviewPullRef Pull, ReviewFixBody Body, bool Json, bool NoStart)
{
    private static readonly HashSet<string> _valueFlags = new(["--head", "--kind", "--source", "--file", "--line", "--side", "--item"], StringComparer.Ordinal);

    internal static ReviewFixArgs? Parse(string[] args)
    {
        if (Positional(args) is not { } headArgs || ReadFlags(args[2..], _valueFlags) is not { } parsed)
        {
            return null;
        }

        if (!parsed.Values.TryGetValue("--head", out var head) || string.IsNullOrWhiteSpace(head))
        {
            return null;
        }

        var (lineOk, line) = ParseLine(parsed.Values);
        if (!lineOk)
        {
            return null;
        }

        var values = parsed.Values;
        var body = new ReviewFixBody(Kind(values), headArgs.Second, head, values.GetValueOrDefault("--source"), values.GetValueOrDefault("--file"), line, values.GetValueOrDefault("--side"), values.GetValueOrDefault("--item"));
        return new ReviewFixArgs(headArgs.Pr.Pull, body, parsed.Json, parsed.NoStart);
    }

    internal static ((ReviewPullRef Pull, string Url) Pr, string Second)? Positional(string[] args)
    {
        if (args.Length < 2 || args[0].StartsWith('-') || args[1].StartsWith('-'))
        {
            return null;
        }

        return ParsePr(args[0]) is { } pr ? (pr, args[1]) : null;
    }

    internal static (ReviewPullRef Pull, string Url)? ParsePr(string text)
    {
        if (Uri.TryCreate(text, UriKind.Absolute, out var uri)
            && (string.Equals(uri.Scheme, "http", StringComparison.Ordinal) || string.Equals(uri.Scheme, "https", StringComparison.Ordinal)))
        {
            return ParseUrl(uri, text);
        }

        return ParseSlug(text);
    }

    internal static (Dictionary<string, string> Values, bool Json, bool NoStart)? ReadFlags(string[] rest, HashSet<string> valueFlags)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        bool json = false, noStart = false;
        for (var i = 0; i < rest.Length; i++)
        {
            var arg = rest[i];
            if (string.Equals(arg, "--json", StringComparison.Ordinal))
            {
                json = true;
            }
            else if (string.Equals(arg, "--no-start", StringComparison.Ordinal))
            {
                noStart = true;
            }
            else if (valueFlags.Contains(arg) && i + 1 < rest.Length)
            {
                values[arg] = rest[++i];
            }
            else
            {
                return null;
            }
        }

        return (values, json, noStart);
    }

    private static (ReviewPullRef Pull, string Url)? ParseUrl(Uri uri, string raw)
    {
        var parts = uri.AbsolutePath.Trim('/').Split('/');
        if (parts.Length != 4 || !string.Equals(parts[2], "pull", StringComparison.Ordinal))
        {
            return null;
        }

        return int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && ReviewPullRef.TryParse($"{parts[0]}/{parts[1]}", number) is { } pull
            ? (pull, raw)
            : null;
    }

    private static (ReviewPullRef Pull, string Url)? ParseSlug(string text)
    {
        var parts = text.Split('#');
        if (parts.Length != 2 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return null;
        }

        return ReviewPullRef.TryParse(parts[0], number) is { } pull
            ? (pull, string.Create(CultureInfo.InvariantCulture, $"https://github.com/{pull.Owner}/{pull.Repo}/pull/{pull.Number}"))
            : null;
    }

    private static (bool Ok, int? Value) ParseLine(Dictionary<string, string> values)
    {
        if (!values.TryGetValue("--line", out var text))
        {
            return (true, null);
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? (true, n) : (false, null);
    }

    private static string Kind(Dictionary<string, string> values) =>
        values.GetValueOrDefault("--kind") ?? (values.ContainsKey("--source") ? "check" : "line");
}
