using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Infrastructure.Connections.GitHub;

/// <summary>
/// <see cref="IGitHubIssueStateReader"/> and <see cref="IGitHubIssueTitleReader"/> over GitHub REST API using the Connections page's connected GitHub token:
/// checks <c lang="text">GET https://api.github.com/repos/{owner}/{name}/issues/{number}</c> over https with no redirects,
/// returning only keys whose JSON payload explicitly reports <c lang="text">"state": "closed"</c>. Unauthenticated, unreachable,
/// or non-200 responses, and one that takes longer than <see cref="AnswerLimit"/>, are treated as unknown (fail-open: never archives a card on doubt).
/// </summary>
internal sealed class GitHubClosedIssueReader(IConnectionStore store, HttpClient http, IConnectionCredentials credentials, TimeProvider clock, IProfileSource? profiles = null) : IGitHubIssueStateReader, IGitHubIssueTitleReader, IGitHubIssueBodyReader
{

    private const string Preset = "github";
    private IProfileSource? Profiles => profiles;
    private const int MaxConcurrency = 4;

    /// <summary>How long one issue's answer may take: a person waits for it in the add box, and a restore holds the card's lock (issue 5952).</summary>
    internal static TimeSpan AnswerLimit { get; } = TimeSpan.FromSeconds(3);

    public async ValueTask<Result<IReadOnlySet<string>>> Closed(IReadOnlyList<BoardIssueRef> issues, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(issues);
        var parsed = ParseTargets(issues);
        if (parsed.Count == 0)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        var token = await ResolveToken(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(token))
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        var closed = new System.Collections.Concurrent.ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        var options = new ParallelOptions { MaxDegreeOfParallelism = MaxConcurrency, CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(parsed, options, async (target, ct) =>
        {
            if (await IsClosedAsync(IssueUri(target.Owner, target.Repo, target.Number), token, ct).ConfigureAwait(false))
            {
                closed[target.Key] = 0;
            }
        }).ConfigureAwait(false);

        return new HashSet<string>(closed.Keys, StringComparer.OrdinalIgnoreCase);
    }

    public async ValueTask<string?> Title(BoardIssueRef issue, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(issue);
        if (!TryParse(issue, out var owner, out var repo, out var number) || await ResolveToken(cancellationToken).ConfigureAwait(false) is not { } token)
        {
            return null;
        }

        return await Field(IssueUri(owner, repo, number), token, "title", cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<IssueBodyRead> Body(BoardIssueRef issue, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(issue);
        if (!TryParse(issue, out var owner, out var repo, out var number))
        {
            return new IssueBodyRead(IssueBodyStatus.NoIssue);
        }

        if (await ResolveToken(cancellationToken).ConfigureAwait(false) is not { } token)
        {
            return new IssueBodyRead(IssueBodyStatus.NoAccount);
        }

        var (code, text) = await Ask(IssueUri(owner, repo, number), token, "body", cancellationToken).ConfigureAwait(false);
        if (code is HttpStatusCode.OK)
        {
            return new IssueBodyRead(IssueBodyStatus.Read, text ?? string.Empty);
        }

        return new IssueBodyRead(code is HttpStatusCode.NotFound or HttpStatusCode.Gone ? IssueBodyStatus.Missing : IssueBodyStatus.Unreachable);
    }

    private async Task<bool> IsClosedAsync(Uri uri, string token, CancellationToken cancellationToken) =>
        string.Equals(await Field(uri, token, "state", cancellationToken).ConfigureAwait(false), "closed", StringComparison.OrdinalIgnoreCase);

    private static Uri IssueUri(string owner, string repo, int number) =>
        new(string.Create(CultureInfo.InvariantCulture, $"https://api.github.com/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}/issues/{number}"));

    // One text field of the issue's JSON, or null on anything but a 200 that holds it.
    private async Task<string?> Field(Uri uri, string token, string name, CancellationToken cancellationToken) =>
        (await Ask(uri, token, name, cancellationToken).ConfigureAwait(false)).Value;

    // The status GitHub answered with and one text field of a 200; no status when it didn't answer in time or what it sent can't be read.
    private async Task<(HttpStatusCode? Code, string? Value)> Ask(Uri uri, string token, string name, CancellationToken cancellationToken)
    {
        using var limit = new CancellationTokenSource(AnswerLimit, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.UserAgent.ParseAdd("sindri");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, either.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return (response.StatusCode, null);
            }

            var stream = await response.Content.ReadAsStreamAsync(either.Token).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: either.Token).ConfigureAwait(false);
                return (response.StatusCode, doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return (null, null);
        }
    }

    private async ValueTask<string?> ResolveToken(CancellationToken cancellationToken)
    {
        var listed = await store.List(cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return null;
        }

        var live = ConnectionCredentials.Newest(listed.Value.Where(static c => string.Equals(c.Preset, Preset, StringComparison.Ordinal) && c.Status == ConnectionStatus.Connected));
        foreach (var connection in live)
        {
            if (credentials.TokenOf(connection) is { Length: > 0 } token)
            {
                return token;
            }
        }

        return null;
    }

    private static List<(string Key, string Owner, string Repo, int Number)> ParseTargets(IReadOnlyList<BoardIssueRef> issues)
    {
        var list = new List<(string Key, string Owner, string Repo, int Number)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var issue in issues)
        {
            if (TryParse(issue, out var owner, out var repo, out var number) && seen.Add(string.Create(CultureInfo.InvariantCulture, $"{owner}/{repo}#{number}")))
            {
                list.Add((issue.Key, owner, repo, number));
            }
        }

        return list;
    }

    private static bool TryParse(BoardIssueRef issue, out string owner, out string repo, out int number)
    {
        (owner, repo, number) = (string.Empty, string.Empty, 0);
        if (string.IsNullOrWhiteSpace(issue.Repo) || !issue.Key.StartsWith("GH-", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!int.TryParse(issue.Key[3..], NumberStyles.None, CultureInfo.InvariantCulture, out number) || number <= 0)
        {
            return false;
        }

        var parts = issue.Repo.Trim().Split('/');
        if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
        {
            return false;
        }

        (owner, repo) = (parts[0], parts[1]);
        return true;
    }
}
