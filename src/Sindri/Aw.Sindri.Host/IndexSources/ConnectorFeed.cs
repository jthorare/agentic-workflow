using System.Text.RegularExpressions;
using Aw.Connectors.Core;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using ContextCursor = Aw.Context.Core.Sources.SourceCursor;

namespace Aw.Sindri.Host.IndexSources;

/// <summary>
/// The Host's adapter from a connector to Context's record feed (owned-index spec §5.2: the only place Sindri touches Aw.Connectors.Core). It maps a page of <see cref="ConnectorItem"/> onto <see cref="RecordItem"/>: the key, kind,
/// state and version into Context's types, the connector's 'owner/name' into the profile repo and the audience 'repo:&lt;owner&gt;/&lt;name&gt;', and a 'touches' link's 'path:&lt;owner&gt;/&lt;name&gt;/&lt;path&gt;' into 'path:&lt;profile repo&gt;/&lt;path&gt;'.
/// A record of a repo the profile doesn't match is dropped and counted (<see cref="SkippedNotInProfile"/>), as is a record Context's key rules refuse.
/// </summary>
/// <param name="source">The source this feed reads ('github').</param>
/// <param name="connector">The connector it pulls.</param>
/// <param name="place">The source's own mapping from a record to its repo and audience; null skips the record (default deny).</param>
/// <param name="scrubbers">Cleans every title and text before the record leaves the feed; null for none.</param>
/// <param name="linearTeams">The Linear team keys ('context.sources.linear.teams') whose issue keys a pull request's title and text link to; null or empty links none.</param>
internal sealed partial class ConnectorFeed(SourceId source, IConnector connector, Func<ConnectorItem, Placement?> place, Scrubbers? scrubbers = null, IReadOnlyCollection<string>? linearTeams = null) : RecordFeed(source)
{
    private int _skipped;

    /// <summary>Gets what to call when the source refuses the token (AW-CONNECTORS-002), so a remembered one isn't sent again; null for nothing.</summary>
    internal Action? TokenRefused { get; init; }

    /// <summary>How many records this feed dropped because their repo isn't in the profile.</summary>
    internal int SkippedNotInProfile => Volatile.Read(ref _skipped);

    /// <inheritdoc />
    public override async ValueTask<Result<RecordPage>> Pull(RecordPull pull, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pull);
        var after = pull.After is { } cursor ? new Aw.Connectors.Core.SourceCursor(cursor.Value) : null;
        var read = await connector.Pull(after, pull.Limit, pull.Before, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            if (string.Equals(read.Error.Code, ConnectorsErrors.Unauthorized.Code, StringComparison.Ordinal))
            {
                TokenRefused?.Invoke();
            }

            return read.Error;
        }

        var page = read.Value;
        var items = Items(page.Items, pull.NotBefore, pull.Before);
        var removed = page.Removed.Select(static key => RecordKey.TryFrom(key, out var k) ? (RecordKey?)k : null).OfType<RecordKey>().ToList();
        return ContextCursor.TryFrom(page.Next.Value, out var next)
            ? new RecordPage(items, removed, next, page.CursorReset)
            : ConnectorsErrors.Invalid.With("the connector's cursor is longer than Context keeps (1024 characters); list fewer repos");
    }

    /// <inheritdoc />
    public override ValueTask<RecordReread> Reread(IReadOnlyList<RecordKey> keys, CancellationToken cancellationToken) => Reread(keys, new Dictionary<RecordKey, string>(), cancellationToken);

    /// <inheritdoc />
    public override async ValueTask<RecordReread> Reread(IReadOnlyList<RecordKey> keys, IReadOnlyDictionary<RecordKey, string> knownHeads, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(knownHeads);
        if (connector is not IPullRereader rereader || keys.Count == 0)
        {
            return RecordReread.None;
        }

        var heads = knownHeads.ToDictionary(static p => p.Key.Value, static p => p.Value, StringComparer.Ordinal);
        var read = await rereader.Reread([.. keys.Select(static k => k.Value)], heads, cancellationToken).ConfigureAwait(false);
        return new RecordReread(Items(read.Items, notBefore: null, before: null), read.Asked, read.Failed);   // a stored record is read again whatever the window
    }

    // The page's records inside the window and the profile, mapped; the rest are counted or dropped.
    private List<RecordItem> Items(IReadOnlyList<ConnectorItem> read, DateTimeOffset? notBefore, DateTimeOffset? before)
    {
        var items = new List<RecordItem>(read.Count);
        foreach (var item in read.Where(i => (notBefore is not { } start || i.UpdatedAt >= start) && (before is not { } end || i.UpdatedAt < end)))
        {
            if (place(item) is not { } placement)
            {
                _ = Interlocked.Increment(ref _skipped);
            }
            else if (Map(Scrubbed(item), placement) is { } mapped)
            {
                items.Add(mapped);
            }
        }

        return items;
    }

    private RecordItem? Map(ConnectorItem item, Placement placement)
    {
        if (!RecordKey.TryFrom(item.Key, out var key) || !SourceVersion.TryFrom(item.Version, out var version) || Kind(item.Kind) is not { } kind)
        {
            return null;
        }

        var links = item.Links.Select(link => Link(link, placement)).OfType<RecordLink>().Concat(IssueKeys(item)).ToList();
        return new RecordItem(key, kind, item.Title, item.Text, item.Author, item.Url, State(item.State), item.StateRaw, item.CreatedAt, item.UpdatedAt, item.ClosedAt, version, links, placement.Repo, placement.Audience, Pull: Pull(item.Pull));
    }

    private static PullFacts? Pull(ConnectorPullFacts? facts) =>
        facts is null ? null : new PullFacts(facts.RequestedReviewers, facts.HeadSha, [.. facts.Reviews.Select(static r => new ReviewedCommit(r.Login, r.Commit, r.NewCommits, r.State))], facts.Mergeable, facts.HeadRef, facts.HeadRepo, facts.Labels, facts.Comments);

    // A pull request's Linear issue keys ("ENG-12") in its title and text, of the listed teams only, each once (projects page spec §4.5, source 2): the read side resolves the key through the
    // stored issue's identifier, as Linear's own GitHub integration matches.
    private IEnumerable<RecordLink> IssueKeys(ConnectorItem item)
    {
        if (linearTeams is not { Count: > 0 } || !string.Equals(item.Kind, "pr", StringComparison.Ordinal))
        {
            return [];
        }

        return IssueKey.Matches(item.Title + "\n" + item.Text)
            .Select(static m => m.Value)
            .Where(k => linearTeams.Contains(k[..k.IndexOf('-', StringComparison.Ordinal)], StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .Select(static k => new RecordLink("linear:issue-key/" + k, RecordLinkKind.Relates, Title: null));
    }

    [GeneratedRegex(@"\b[A-Z][A-Z0-9]+-\d+\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex IssueKey { get; }

    // A blocked field keeps its raw text on purpose: the sync driver cleans again and must see the block.
    private ConnectorItem Scrubbed(ConnectorItem item)
    {
        if (scrubbers is null)
        {
            return item;
        }

        var text = scrubbers.Ingest.Clean(item.Text, singleLine: false);
        var title = scrubbers.Ingest.Clean(item.Title, singleLine: true);
        return text.Blocked || title.Blocked ? item : item with { Text = text.Text, Title = title.Text };
    }

    private static RecordKind? Kind(string kind) => kind switch
    {
        "issue" => RecordKind.Issue,
        "pr" => RecordKind.Pr,
        "message" => RecordKind.Message,
        "comment" => RecordKind.Comment,
        _ => null,
    };

    private static RecordState? State(string state) => state switch
    {
        "open" => RecordState.Open,
        "closed" => RecordState.Closed,
        "merged" => RecordState.Merged,
        "draft" => RecordState.Draft,
        _ => null,
    };

    private static RecordLink? Link(ConnectorLink link, Placement placement)
    {
        var kind = link.Kind switch
        {
            "closes" => RecordLinkKind.Closes,
            "relates" => RecordLinkKind.Relates,
            "touches" => RecordLinkKind.Touches,
            _ => (RecordLinkKind?)null,
        };
        if (kind is not { } known)
        {
            return null;
        }

        var own = placement.SourceRepo is { } repo ? "path:" + repo + "/" : null;
        return known != RecordLinkKind.Touches
            ? new RecordLink(link.Key, known, Title: null)
            : own is not null && placement.Repo is { } profileRepo && link.Key.StartsWith(own, StringComparison.OrdinalIgnoreCase)
                ? new RecordLink($"path:{profileRepo.Value}/{link.Key[own.Length..]}", known, Title: null)
                : null;
    }
}
