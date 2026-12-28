using Aw.Kernel;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Features.Search;

namespace Aw.Sindri.Features;

/// <summary><see cref="ISearchedIssues"/> over the stored Linear issues (issue 6088). Past the newest 1,000 only an issue named by its key is read.</summary>
/// <param name="issues">The stored issues.</param>
internal sealed class SearchedLinearIssues(ILinearIssueFacts issues) : ISearchedIssues
{
    private const int PageSize = 200;
    private const int MostPages = 5;

    public async ValueTask<Result<IReadOnlyList<SearchIssueView>>> Stored(string? key, CancellationToken cancellationToken)
    {
        var source = await issues.Source(cancellationToken).ConfigureAwait(false);
        if (source.IsError)
        {
            return source.Error;
        }

        if (!source.Value.Connected)
        {
            return Results.Success<IReadOnlyList<SearchIssueView>>([]);
        }

        var named = await Named(key, cancellationToken).ConfigureAwait(false);
        if (named.IsError)
        {
            return named.Error;
        }

        var newest = await Newest(cancellationToken).ConfigureAwait(false);
        if (newest.IsError)
        {
            return newest.Error;
        }

        var rows = named.Value.Concat(newest.Value).DistinctBy(static r => r.Record, StringComparer.Ordinal);
        return Results.Success<IReadOnlyList<SearchIssueView>>([.. rows.Select(static r => new SearchIssueView(r.Key, r.Title, r.State.Name, r.Url))]);
    }

    // the issue the key names may be older than every page read
    private async ValueTask<Result<IReadOnlyList<LinearIssueRowView>>> Named(string? key, CancellationToken cancellationToken)
    {
        if (key is null)
        {
            return Results.Success<IReadOnlyList<LinearIssueRowView>>([]);
        }

        var read = await issues.Detail(key, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        return Results.Success<IReadOnlyList<LinearIssueRowView>>(read.Value is { Removed: false } detail ? [detail.Row] : []);
    }

    private async ValueTask<Result<IReadOnlyList<LinearIssueRowView>>> Newest(CancellationToken cancellationToken)
    {
        var filter = new LinearIssueFactsFilter(Team: null, Assignee: null, StateTypes: null, Project: null, Cycle: null, PageSize);
        List<LinearIssueRowView> rows = [];
        LinearIssuePosition? position = null;
        for (var page = 0; page < MostPages; page++)
        {
            var read = await issues.Issues(filter, position, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            rows.AddRange(read.Value.Issues);
            if (!read.Value.More || read.Value.Issues.Count == 0)
            {
                break;
            }

            position = new LinearIssuePosition(read.Value.Issues[^1].UpdatedAt, read.Value.Issues[^1].Record);
        }

        return Results.Success<IReadOnlyList<LinearIssueRowView>>(rows);
    }
}
