using System.Globalization;
using Aw.Context.Core.Audience;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Library;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.ReviewListFacts;

/// <summary>
/// The Reviews list's facts over Context (PR review page spec §6.1, §5.6): the open PR records of the repos in <c language="text">context.sources.github.repos</c> that the current caller's audiences allow, each with its
/// claims, the GitHub source's state and the library's counts. It reads stored data only; nothing calls GitHub. The audience rule is the one the projects facts apply: a human reads every repo of the profile,
/// a session its own repo's.
/// </summary>
/// <param name="approvals">The approved profile.</param>
/// <param name="callers">The current caller.</param>
/// <param name="engine">Context's facade: settings, sync progress, the open PR records and the library.</param>
/// <param name="library">The library header's state.</param>
/// <param name="connections">Whether GitHub is connected.</param>
/// <param name="views">The boards, for the repos they name.</param>
internal sealed class ContextReviewFacts(IApprovedProfile approvals, ICallerContextAccessor callers, IContextEngine engine, IReviewLibraryState library, IConnectionStore connections, IViewReader views) : IReviewFacts
{
    private const string GithubSource = "github";
    private const string LibrarySource = "library";
    private const string PullKeyPrefix = "github:pr/";
    private static readonly ReviewLibraryFacts _emptyLibrary = new(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: []);

    public ValueTask<Result<ReviewFactsSnapshot>> Read(CancellationToken cancellationToken) => ReadCore(includeLibrary: true, cancellationToken);

    public ValueTask<Result<ReviewFactsSnapshot>> ReadPulls(CancellationToken cancellationToken) => ReadCore(includeLibrary: false, cancellationToken);

    public async ValueTask<Result<IReadOnlyList<ReviewPull>>> OpenPulls(CancellationToken cancellationToken)
    {
        var read = await ReviewScopes.Read(approvals, callers, engine, cancellationToken).ConfigureAwait(false);
        return read.IsError ? read.Error : await Pulls(read.Value.Settings.GitHub?.Repos ?? [], read.Value.Audience, includeClaims: false, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ReviewFactsSnapshot>> ReadCore(bool includeLibrary, CancellationToken cancellationToken)
    {
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("the Reviews list needs a caller");
        }

        var read = await ReviewScopes.Read(approvals, callers, engine, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var (settings, scope, audience) = read.Value;
        var progress = await engine.Progress(scope, cancellationToken).ConfigureAwait(false);
        var pulls = progress.IsError ? progress.Error : await Pulls(settings.GitHub?.Repos ?? [], audience, includeLibrary, cancellationToken).ConfigureAwait(false);
        if (pulls.IsError)
        {
            return pulls.Error;
        }

        var libraryFacts = includeLibrary
            ? await library.Read(settings, scope, audience, progress.Value.FirstOrDefault(static p => p.Source.Value == LibrarySource), cancellationToken).ConfigureAwait(false)
            : _emptyLibrary;
        var github = progress.Value.FirstOrDefault(static p => p.Source.Value == GithubSource);
        return new ReviewFactsSnapshot(pulls.Value, github is null ? null : new ProjectSourceFreshness(github.Source.Value, github.Usable, github.LastSync, github.LastCode), libraryFacts)
        {
            Unread = await Unread(settings, scope, cancellationToken).ConfigureAwait(false),
        };
    }

    // why: the offer is extra; a connection or board read that fails makes none and leaves the pull requests standing
    private async ValueTask<IReadOnlyList<string>> Unread(ContextSettings settings, ContextScope scope, CancellationToken cancellationToken)
    {
        if (!ReviewConnectRules.HasProfileToken(scope.Settings))
        {
            var listed = await connections.List(cancellationToken).ConfigureAwait(false);
            if (listed.IsError || !listed.Value.Any(static c => string.Equals(c.Preset, GithubSource, StringComparison.Ordinal) && c.Status == ConnectionStatus.Connected))
            {
                return [];
            }
        }

        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        return boards.IsError ? [] : UnreadPullRepos.Of(boards.Value.Where(static b => !b.Archived).Select(static b => b.Repo), Listed(settings), [.. scope.Repos.Select(static r => r.Name.Value)]);
    }

    private static IReadOnlyList<string> Listed(ContextSettings settings) => settings.GitHub?.Repos ?? [];

    private async ValueTask<Result<IReadOnlyList<ReviewPull>>> Pulls(IReadOnlyList<string> repos, AudienceScope audience, bool includeClaims, CancellationToken cancellationToken)
    {
        var records = await engine.OpenPulls(audience, cancellationToken).ConfigureAwait(false);
        if (records.IsError)
        {
            return records.Error;
        }

        var parsed = new List<(RecordKey Key, ReviewPull Pull)>();
        foreach (var record in records.Value)
        {
            if (Parse(record, repos) is { } pull)
            {
                parsed.Add((record.Key, pull));
            }
        }

        if (!includeClaims)
        {
            return Results.Success<IReadOnlyList<ReviewPull>>([.. parsed.Select(static p => p.Pull)]);
        }

        // why: one batched read for all the kept PRs, not one library call per PR (#2154)
        var claims = await Claims([.. parsed.Select(static p => p.Key)], audience, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<ReviewPull> pulls = [.. parsed.Select(p => p.Pull with { Claims = claims.TryGetValue(p.Key, out var own) ? own : [] })];
        return Results.Success(pulls);
    }

    // why: the record key is github:pr/<owner>/<repo>/<number>, which names the GitHub repo even when the record's own repo is the profile's name for the checkout
    private static ReviewPull? Parse(StoredRecord record, IReadOnlyList<string> repos)
    {
        if (!TryKey(record.Key.Value, out var repo, out var number) || !repos.Contains(repo, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        var (head, requested, reviews) = Reviewers(record.Pull);
        var (mergeable, headRef, labels, comments) = Kept(record.Pull);
        return new ReviewPull(
            repo, number, record.Title, record.Author ?? string.Empty, record.State == RecordState.Draft, record.CreatedAt ?? record.SyncedAt, record.UpdatedAt ?? record.CreatedAt ?? record.SyncedAt,
            head, requested, reviews, ReviewersRead: record.Pull is not null, Claims: [], record.Url, mergeable, headRef, labels, comments)
        {
            ProfileRepo = Named(record),
            HeadRepo = record.Pull?.HeadRepo,
        };
    }

    private static Core.Ids.RepoName? Named(StoredRecord record) => Core.Ids.RepoName.TryFrom(record.Repo?.Value, out var name) ? name : null;

    // What the stored facts keep besides the reviewers: the merge flag, the head branch, the labels and the comment count (null for a record stored before one was kept).
    private static (bool? Mergeable, string? HeadRef, IReadOnlyList<string>? Labels, int? Comments) Kept(PullFacts? facts) => (facts?.Mergeable, facts?.HeadRef, facts?.Labels, facts?.Comments);

    private static (string? Head, IReadOnlyList<string> Requested, IReadOnlyList<ReviewedAt> Reviews) Reviewers(PullFacts? facts) =>
        facts is null ? (null, [], []) : (facts.HeadSha, facts.RequestedReviewers, [.. facts.Reviews.Select(static r => new ReviewedAt(r.Login, r.Commit, r.NewCommits, r.State))]);

    private static bool TryKey(string key, out string repo, out int number)
    {
        repo = string.Empty;
        number = 0;
        if (!key.StartsWith(PullKeyPrefix, StringComparison.Ordinal) || key[PullKeyPrefix.Length..].Split('/') is not [var owner, var name, var last])
        {
            return false;
        }

        repo = owner + "/" + name;
        return int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    // why: a failed read leaves every PR with no claims and the list still loads; a PR with no entry in the map is one the library could not read
    private async ValueTask<IReadOnlyDictionary<RecordKey, IReadOnlyList<ReviewClaim>>> Claims(IReadOnlyList<RecordKey> prs, AudienceScope audience, CancellationToken cancellationToken)
    {
        var claims = await engine.Claims(prs, audience, cancellationToken).ConfigureAwait(false);
        IEnumerable<KeyValuePair<RecordKey, IReadOnlyList<LibraryClaim>>> read = claims.IsError ? [] : claims.Value;
        return read.ToDictionary(static e => e.Key, static e => (IReadOnlyList<ReviewClaim>)[.. e.Value.Select(static c => new ReviewClaim(c.Resolution.Ref, c.Resolution.Status == LibraryRefStatus.Resolved))]);
    }
}
