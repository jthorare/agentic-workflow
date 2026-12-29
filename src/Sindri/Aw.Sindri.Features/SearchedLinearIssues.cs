using Aw.Kernel;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Features.Search;

namespace Aw.Sindri.Features;

/// <summary><see cref="ISearchedIssues"/> over the stored Linear issues (issue 6088). Past the newest 1,000 only an issue named by its key is read.</summary>
/// <param name="issues">The stored issues.</param>
internal sealed class SearchedLinearIssues(ILinearIssueFacts issues) : ISearchedIssues
{
    private const int Newest = 1000;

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

        var newest = await issues.Titles(Newest, cancellationToken).ConfigureAwait(false);
        if (newest.IsError)
        {
            return newest.Error;
        }

        var rows = named.Value.Concat(newest.Value.Select(static t => new SearchIssueView(t.Identifier, t.Title, t.StateRaw ?? t.StateType ?? string.Empty, t.Url)));
        return Results.Success<IReadOnlyList<SearchIssueView>>([.. rows.DistinctBy(static r => r.Key, StringComparer.Ordinal)]);
    }

    // the issue the key names may be older than the newest read
    private async ValueTask<Result<IReadOnlyList<SearchIssueView>>> Named(string? key, CancellationToken cancellationToken)
    {
        if (key is null)
        {
            return Results.Success<IReadOnlyList<SearchIssueView>>([]);
        }

        var read = await issues.Detail(key, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        return Results.Success<IReadOnlyList<SearchIssueView>>(read.Value is { Removed: false, Row: var row } ? [new SearchIssueView(row.Key, row.Title, row.State.Name, row.Url)] : []);
    }
}
