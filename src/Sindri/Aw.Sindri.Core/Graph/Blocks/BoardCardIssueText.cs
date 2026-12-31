using System.Text;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The text of a card's GitHub issue as 'board_card' hands it on (issue 6181). Strangers write it, so it is fenced here, where it enters a run:
/// every place that later shows or passes on a node's output then has it fenced, the ones that add no fence of their own included.
/// </summary>
internal static class BoardCardIssueText
{
    /// <summary>The most characters of an issue's text a run takes; a node's whole output is cut at 64 KB, and fencing makes a text longer.</summary>
    public const int MaxCharacters = 8_000;

    // the other half of a node's 64 KB stays for the card's own outputs
    private const int MaxStoredBytes = NodeRunLimits.PayloadBytes / 2;

    private const string Source = "github:issue";

    public static async ValueTask<(string Body, string State)> Read(
        IGitHubIssueBodyReader? reader, Func<string, string, string>? untrusted, BoardIssueRef? issue, CancellationToken cancellationToken)
    {
        if (issue is null)
        {
            return (string.Empty, "no-issue");
        }

        if (reader is null || untrusted is null)
        {
            return (string.Empty, "no-account");
        }

        var read = await reader.Body(issue, cancellationToken).ConfigureAwait(false);
        return read.Status switch
        {
            IssueBodyStatus.Read when read.Text.Length == 0 => (string.Empty, "empty"),
            IssueBodyStatus.Read => Fenced(untrusted, read.Text),
            IssueBodyStatus.NoIssue => (string.Empty, "no-issue"),
            IssueBodyStatus.NoAccount => (string.Empty, "no-account"),
            IssueBodyStatus.Missing => (string.Empty, "missing"),
            IssueBodyStatus.UntrustedAuthor => (string.Empty, "untrusted-author"),
            IssueBodyStatus.Unreachable => (string.Empty, "unreachable"),
            _ => (string.Empty, "unreachable"),
        };
    }

    // a key from another tracker is not-github; a card without a key, or without a repo, has no issue to read
    public static ValueTask<(string Body, string State)> ForCard(IGitHubIssueBodyReader? reader, Func<string, string, string>? untrusted, string? key, string? repo, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(key))
        {
            return Read(reader, untrusted, issue: null, cancellationToken);
        }

        if (!key.StartsWith("GH-", StringComparison.OrdinalIgnoreCase))
        {
            return ValueTask.FromResult((string.Empty, "not-github"));
        }

        return Read(reader, untrusted, repo is { Length: > 0 } ? new BoardIssueRef(key, repo) : null, cancellationToken);
    }

    public static bool Asked(JsonObject config) => config["issueText"] is JsonValue value && value.TryGetValue<bool>(out var asked) && asked;

    // why: the fence writes '"' as '&quot;' and the stored JSON writes its '&' as '\u0026', so 8,000 characters can pass the 64 KB
    // at which a node's whole output is cut and no later step can read it
    private static (string Body, string State) Fenced(Func<string, string, string> untrusted, string text)
    {
        var length = Math.Min(text.Length, MaxCharacters);
        while (true)
        {
            var kept = Cut(text, length);
            var body = untrusted(Source, kept);
            var bytes = Encoding.UTF8.GetByteCount(JsonValue.Create(body).ToJsonString());
            if (bytes <= MaxStoredBytes)
            {
                return (body, kept.Length == text.Length ? "ok" : "cut");
            }

            length = (int)((long)kept.Length * MaxStoredBytes / bytes);
        }
    }

    // why: a cut between the two halves of a character would leave a half that no JSON writer can carry
    private static string Cut(string text, int length) =>
        length >= text.Length ? text : text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
}
