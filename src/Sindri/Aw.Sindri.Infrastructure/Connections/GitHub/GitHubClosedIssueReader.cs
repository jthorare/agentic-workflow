using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Infrastructure.Connections.GitHub;

/// <summary>
/// <see cref="IGitHubIssueStateReader"/> and <see cref="IGitHubIssueTitleReader"/> over GitHub REST API using the Connections page's connected GitHub token:
/// checks <c lang="text">GET https://api.github.com/repos/{owner}/{name}/issues/{number}</c> over https with no redirects,
/// returning only keys whose JSON payload explicitly reports <c lang="text">"state": "closed"</c>. Unauthenticated, unreachable,
/// or non-200 responses, and one that takes longer than <see cref="AnswerLimit"/>, are treated as unknown (fail-open: never archives a card on doubt).
/// An issue's text (<see cref="IGitHubIssueBodyReader"/>, GraphQL) fails closed: it is given only when its author, and the last editor of an edited text,
/// can write to the repo or are named in <c lang="text">boards.trustedIssueAuthors</c>. An earlier edit that a later one covered is not looked at.
/// The read of an issue's state or title names the ETag of the answer it holds, and GitHub doesn't count its "not changed" (#7044). Who may write is always read in full.
/// </summary>
internal sealed partial class GitHubClosedIssueReader(IConnectionStore store, HttpClient http, IConnectionCredentials credentials, TimeProvider clock, IProfileSource? profiles = null) : IGitHubIssueStateReader, IGitHubIssueTitleReader, IGitHubIssueBodyReader
{
    private const string Preset = "github";
    private const int MaxConcurrency = 4;
    private const string IssueQuery = "query($owner:String!,$name:String!,$number:Int!){repository(owner:$owner,name:$name){issue(number:$number){body lastEditedAt author{__typename login} editor{__typename login}}}}";
    private static readonly Uri _graphQl = new("https://api.github.com/graphql");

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
                foreach (var key in target.Keys)
                {
                    closed[key] = 0;
                }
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

        var (status, found) = await Issue(owner, repo, number, token, cancellationToken).ConfigureAwait(false);
        if (found is null)
        {
            return new IssueBodyRead(status);
        }

        return await Trusted(found, owner, repo, token, cancellationToken).ConfigureAwait(false)
            ? new IssueBodyRead(IssueBodyStatus.Read, found.Body)
            : new IssueBodyRead(IssueBodyStatus.UntrustedAuthor);
    }

    // GraphQL, not REST: only GraphQL says who edited a body last, and one answer holds the text and its authors together.
    private async Task<(IssueBodyStatus Status, FoundIssue? Found)> Issue(string owner, string repo, int number, string token, CancellationToken cancellationToken)
    {
        var asked = new JsonObject
        {
            ["query"] = IssueQuery,
            ["variables"] = new JsonObject { ["owner"] = owner, ["name"] = repo, ["number"] = number },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, _graphQl) { Content = new StringContent(asked.ToJsonString(), Encoding.UTF8, "application/json") };
        var answer = await Answer(request, token, cancellationToken).ConfigureAwait(false);
        if (Property(answer, "errors") is { ValueKind: JsonValueKind.Array } errors)
        {
            var gone = errors.EnumerateArray().Any(static e => string.Equals(Text(e, "type"), "NOT_FOUND", StringComparison.Ordinal));
            return (gone ? IssueBodyStatus.Missing : IssueBodyStatus.Unreachable, null);
        }

        if (Property(Property(Property(answer, "data"), "repository"), "issue") is not { ValueKind: JsonValueKind.Object } issue)
        {
            return (IssueBodyStatus.Unreachable, null);
        }

        var editor = Login(Property(issue, "editor"));
        var edited = editor is not null || Text(issue, "lastEditedAt") is not null;
        return (IssueBodyStatus.Read, new FoundIssue(Text(issue, "body") ?? string.Empty, Login(Property(issue, "author")), editor, edited));
    }

    // The author, and the last editor of an edited body. Somebody who can't be checked isn't trusted.
    private async Task<bool> Trusted(FoundIssue issue, string owner, string repo, string token, CancellationToken cancellationToken)
    {
        var named = await Named(cancellationToken).ConfigureAwait(false);
        if (!await Trusts(issue.Author).ConfigureAwait(false))
        {
            return false;
        }

        return !issue.Edited
            || string.Equals(issue.Editor, issue.Author, StringComparison.OrdinalIgnoreCase)
            || await Trusts(issue.Editor).ConfigureAwait(false);

        async Task<bool> Trusts(string? login) =>
            login is not null
            && (named.Any(name => !string.IsNullOrWhiteSpace(name) && string.Equals(name.Trim(), login, StringComparison.OrdinalIgnoreCase))
                || await CanWrite(owner, repo, login, token, cancellationToken).ConfigureAwait(false));
    }

    private async Task<IReadOnlyList<string>> Named(CancellationToken cancellationToken)
    {
        if (profiles is null)
        {
            return [];
        }

        var live = await profiles.Load(cancellationToken).ConfigureAwait(false);
        return live.IsSuccess ? live.Value.Profile.Boards?.TrustedIssueAuthors ?? [] : [];
    }

    // GitHub names "maintain" as "write" and "triage" as "read" in this field
    private async Task<bool> CanWrite(string owner, string repo, string login, string token, CancellationToken cancellationToken)
    {
        var uri = new Uri($"https://api.github.com/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}/collaborators/{Uri.EscapeDataString(login)}/permission");
        var permission = await Field(uri, token, "permission", cancellationToken, fresh: true).ConfigureAwait(false);
        return string.Equals(permission, "admin", StringComparison.Ordinal) || string.Equals(permission, "write", StringComparison.Ordinal);
    }

    // a GitHub App's login is written "name[bot]", so that no person's login stands for it
    private static string? Login(JsonElement? actor) =>
        Text(actor, "login") is { Length: > 0 } login
            ? string.Equals(Text(actor, "__typename"), "Bot", StringComparison.Ordinal) ? login + "[bot]" : login
            : null;

    private async Task<bool> IsClosedAsync(Uri uri, string token, CancellationToken cancellationToken) =>
        string.Equals(await Field(uri, token, "state", cancellationToken).ConfigureAwait(false), "closed", StringComparison.OrdinalIgnoreCase);

    private static Uri IssueUri(string owner, string repo, int number) =>
        new(string.Create(CultureInfo.InvariantCulture, $"https://api.github.com/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}/issues/{number}"));

    // One text field of a JSON answer, or null on anything but a 200 that holds it. A fresh read uses no kept answer.
    private async Task<string?> Field(Uri uri, string token, string name, CancellationToken cancellationToken, bool fresh = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        var kept = fresh ? null : _kept.Find(token, uri.AbsoluteUri);
        if (kept is not null)
        {
            request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(kept.Tag));
        }

        return Text(await Answer(request, token, cancellationToken, kept, keepAs: fresh ? null : uri.AbsoluteUri).ConfigureAwait(false), name);
    }

    // The JSON of a 200, or the kept answer when GitHub says that it still holds; null when GitHub answered otherwise, didn't answer in time or sent what can't be read.
    private async Task<JsonElement?> Answer(HttpRequestMessage request, string token, CancellationToken cancellationToken, KeptAnswer<JsonElement>? kept = null, string? keepAs = null)
    {
        using var limit = new CancellationTokenSource(AnswerLimit, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        try
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.UserAgent.ParseAdd("sindri");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, either.Token).ConfigureAwait(false);
            if (kept is not null && response.StatusCode == HttpStatusCode.NotModified)
            {
                return kept.Value;
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                return null;
            }

            var answer = await Parse(response, either.Token).ConfigureAwait(false);
            Remember(token, keepAs, response, answer);
            return answer;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    private static JsonElement? Property(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } found && found.TryGetProperty(name, out var value) ? value : null;

    private static string? Text(JsonElement? parent, string name) =>
        Property(parent, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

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

    private static List<(string[] Keys, string Owner, string Repo, int Number)> ParseTargets(IReadOnlyList<BoardIssueRef> issues)
    {
        var parsed = new List<(string Key, string Owner, string Repo, int Number)>();
        foreach (var issue in issues)
        {
            if (TryParse(issue, out var owner, out var repo, out var number))
            {
                parsed.Add((issue.Key, owner, repo, number));
            }
        }

        return [.. parsed
            .GroupBy(static t => string.Create(CultureInfo.InvariantCulture, $"{t.Owner}/{t.Repo}#{t.Number}"), StringComparer.OrdinalIgnoreCase)
            .Select(static g => (g.Select(static t => t.Key).ToArray(), g.First().Owner, g.First().Repo, g.First().Number))];
    }

    private static bool TryParse(BoardIssueRef issue, out string owner, out string repo, out int number)
    {
        (owner, repo) = (string.Empty, string.Empty);
        if (!issue.TryGitHub(out var slug, out number) || string.IsNullOrWhiteSpace(slug))
        {
            return false;
        }

        var parts = slug.Split('/');
        if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
        {
            return false;
        }

        (owner, repo) = (parts[0], parts[1]);
        return true;
    }

    private sealed record FoundIssue(string Body, string? Author, string? Editor, bool Edited);
}
