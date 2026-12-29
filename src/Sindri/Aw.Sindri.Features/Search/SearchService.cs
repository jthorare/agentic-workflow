using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.Search;

/// <summary>
/// The palette's pull requests and issues (issue 6088): the open pull requests of Context's stored records and the stored tracker issues, never waiting for git, GitHub or Linear.
/// A source that can't be read is named in <see cref="SearchResponse.Failed"/> and the other still answers.
/// </summary>
/// <param name="pulls">The stored pull requests.</param>
/// <param name="issues">The stored issues.</param>
internal sealed class SearchService(IReviewFacts pulls, ISearchedIssues issues) : IService<SearchRequest, SearchResponse>
{
    private const int PerKind = 8;

    public async ValueTask<Result<SearchResponse>> Handle(SearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (SearchWords.Of(request.Q) is not { } words)
        {
            return new SearchResponse([], [], []);
        }

        var foundPulls = await Pulls(words, cancellationToken).ConfigureAwait(false);
        var foundIssues = await Issues(words, cancellationToken).ConfigureAwait(false);
        List<string> failed = [];
        if (foundPulls.IsError)
        {
            failed.Add("pull requests");
        }

        if (foundIssues.IsError)
        {
            failed.Add("issues");
        }

        return new SearchResponse(foundPulls.IsError ? [] : foundPulls.Value, foundIssues.IsError ? [] : foundIssues.Value, failed);
    }

    private async ValueTask<Result<IReadOnlyList<SearchPullView>>> Pulls(SearchWords words, CancellationToken cancellationToken)
    {
        var read = await pulls.OpenPulls(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var graded = read.Value.OrderByDescending(static p => p.UpdatedAt)
            .Select(static p => new SearchPullView(p.Repo, p.Number, p.Title, p.Url))
            .Select(p => (View: p, Grade: words.Grade(p)));
        return Best(graded);
    }

    private async ValueTask<Result<IReadOnlyList<SearchIssueView>>> Issues(SearchWords words, CancellationToken cancellationToken)
    {
        var stored = await issues.Stored(words.Key, cancellationToken).ConfigureAwait(false);
        return stored.IsError ? stored.Error : Best(stored.Value.Select(v => (View: v, Grade: words.Grade(v))));
    }

    // why: a stable order, so among equal grades the newest stays first
    private static Result<IReadOnlyList<TView>> Best<TView>(IEnumerable<(TView View, int? Grade)> graded) =>
        Results.Success<IReadOnlyList<TView>>([.. graded.Where(static g => g.Grade is not null).OrderBy(static g => g.Grade).Take(PerKind).Select(static g => g.View)]);
}
