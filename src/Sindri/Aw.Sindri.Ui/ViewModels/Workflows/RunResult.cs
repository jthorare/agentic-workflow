using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// What a run produced, for a person (#6549): the pull request its agents named and the first line of the last agent's answer, which in a build-and-review workflow is the
/// review's verdict. Agents answer in free text, so both are read from that text. A pure function: no Avalonia, no API calls.
/// </summary>
internal static partial class RunResult
{
    private const int LineMax = 160;

    /// <summary>
    /// The pull request the run made, or null. An agent's answer may cite others, so a link is taken only when it follows "pull request:" (the newest one), or when the
    /// answers name no other.
    /// </summary>
    /// <param name="answers">The agent steps' outputs, newest first.</param>
    /// <returns>The link and its number.</returns>
    internal static (Uri Url, string Number)? PullRequest(IReadOnlyList<JsonElement> answers)
    {
        var named = answers.SelectMany(Texts).SelectMany(static t => PrAddress().Matches(t)).ToList();
        var own = named.FirstOrDefault(static m => m.Groups["label"].Success)
            ?? (named.Select(static m => m.Groups["url"].Value).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 ? named[0] : null);
        return own is null ? null : (new Uri(own.Groups["url"].Value), own.Groups["number"].Value);
    }

    /// <summary>The first line of the newest answer's summary or headline, without its Markdown; empty when no agent step answered one.</summary>
    /// <param name="answers">The agent steps' outputs, newest first.</param>
    /// <returns>The line.</returns>
    internal static string Verdict(IReadOnlyList<JsonElement> answers)
    {
        var line = answers.Count == 0 ? string.Empty : FirstLine(Property(answers[0], "summary") ?? Property(answers[0], "headline") ?? string.Empty);
        return line.Length > LineMax ? line[..LineMax] + "…" : line;
    }

    /// <summary>The successful agent steps' outputs, newest first.</summary>
    /// <param name="run">The run.</param>
    /// <param name="types">The block type of each node.</param>
    /// <returns>The outputs.</returns>
    internal static IReadOnlyList<JsonElement> Answers(WorkflowRunView run, IReadOnlyDictionary<string, string> types) =>
        [.. run.Nodes.Reverse()
            .Where(n => string.Equals(n.Status, "succeeded", StringComparison.Ordinal) && string.Equals(types.GetValueOrDefault(n.Node), "run_agent", StringComparison.Ordinal))
            .Select(static n => n.Output)
            .OfType<JsonElement>()];

    /// <summary>A step that produced nothing (null or {}) is left out; null when no step produced anything.</summary>
    /// <param name="outputs">The outputs as served.</param>
    /// <returns>What is left.</returns>
    internal static JsonElement? Produced(JsonElement? outputs)
    {
        if (outputs is not { ValueKind: JsonValueKind.Object } steps)
        {
            return outputs;
        }

        var kept = steps.EnumerateObject()
            .Where(static p => p.Value.ValueKind == JsonValueKind.Object ? p.Value.GetPropertyCount() > 0 : p.Value.ValueKind != JsonValueKind.Null)
            .Select(static p => string.Create(CultureInfo.InvariantCulture, $"\"{JsonEncodedText.Encode(p.Name)}\":{p.Value.GetRawText()}"))
            .ToList();
        return kept.Count == 0 ? null : JsonElement.Parse("{" + string.Join(',', kept) + "}");
    }

    /// <summary>The runs list's Result cell: the served text, with the steps that produced nothing left out of a JSON object.</summary>
    /// <param name="result">The served text.</param>
    /// <returns>The words.</returns>
    internal static string ListResult(string result)
    {
        if (!result.StartsWith('{'))
        {
            return result;
        }

        try
        {
            var outputs = JsonElement.Parse(result);
            var left = Produced(outputs);
            return left is null ? string.Empty : left.Value.GetRawText();
        }
        catch (JsonException)
        {
            return result;   // the server cuts a long result: show it as it came
        }
    }

    private static string FirstLine(string text) =>
        text.Split('\n').Select(static l => l.Trim().Trim('#', '*', ' ')).FirstOrDefault(static l => l.Length > 0) ?? string.Empty;

    private static string? Property(JsonElement answer, string name) =>
        answer.ValueKind == JsonValueKind.Object && answer.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static IEnumerable<string> Texts(JsonElement answer) =>
        answer.ValueKind == JsonValueKind.Object
            ? answer.EnumerateObject().Where(static p => p.Value.ValueKind == JsonValueKind.String).Select(static p => p.Value.GetString() ?? string.Empty)
            : [];

    [GeneratedRegex(@"(?<label>pull request:\s*)?(?<url>https://github\.com/[\w.-]+/[\w.-]+/pull/(?<number>\d+))", RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PrAddress();
}
