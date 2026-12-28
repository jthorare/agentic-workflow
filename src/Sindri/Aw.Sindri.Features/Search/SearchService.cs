using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.Search;

/// <summary>
/// The palette's pull requests and issues (issue 6088): the open pull requests of Context's stored records and the stored tracker issues, never waiting for git, GitHub or Linear.
/// A source that can't be read is named in <see cref="SearchResponse.Failed"/> and the other still answers.
/// A call that could only find nothing (too little or too much text, a session outside the profile's repos) is refused, so it never reads as "there is nothing".
/// </summary>
/// <param name="pulls">The stored pull requests.</param>
/// <param name="issues">The stored issues.</param>
/// <param name="callers">The current caller.</param>
/// <param name="profile">The profile, for the repos a session may search from.</param>
internal sealed class SearchService(IReviewFacts pulls, ISearchedIssues issues, ICallerContextAccessor callers, IApprovedProfile profile) : IService<SearchRequest, SearchResponse>
{
    private const int PerKind = 8;
    private const int LongestQuery = 500;

    // why: cut here, before a session's fence goes around a title, so a later line limit never cuts the fence's end off
    private const int LongestTitle = 300;

    public async ValueTask<Result<SearchResponse>> Handle(SearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Q is { Length: > LongestQuery })
        {
            return SindriErrors.InvalidInput.With("the text to search for can have at most 500 characters");
        }

        if (SearchWords.Of(request.Q) is not { } words)
        {
            return SindriErrors.InvalidInput.With("type three letters or a digit of what to find");
        }

        if (await Outside(cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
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

    // why: a session reads its own repo's records only, so without one of the profile's repos every search would come back empty
    private async ValueTask<Error?> Outside(CancellationToken cancellationToken)
    {
        if (callers.Current is not { Class: CallerClass.Session, IsMate: false } session)
        {
            return null;
        }

        var live = await profile.Latest(cancellationToken).ConfigureAwait(false);
        if (live.IsError)
        {
            return live.Error;
        }

        var known = session.Repo is { } repo && (live.Value?.Profile.Repos ?? []).Any(r => string.Equals(r.Name, repo.Value, StringComparison.Ordinal));
        return known ? null : SindriErrors.InvalidInput.With("a session searches from a repo of the profile (fix: run it in a checkout of one, or add this one with 'sindri repo add <path>')");
    }

    private static string Cut(string title) =>
        title.Length <= LongestTitle ? title : title[..(char.IsHighSurrogate(title[LongestTitle - 1]) ? LongestTitle - 1 : LongestTitle)];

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
        var best = Best(graded);
        return best.IsError ? best.Error : Results.Success<IReadOnlyList<SearchPullView>>([.. best.Value.Select(static p => p with { Title = Cut(p.Title) })]);
    }

    private async ValueTask<Result<IReadOnlyList<SearchIssueView>>> Issues(SearchWords words, CancellationToken cancellationToken)
    {
        var stored = await issues.Stored(words.Key, cancellationToken).ConfigureAwait(false);
        if (stored.IsError)
        {
            return stored.Error;
        }

        var best = Best(stored.Value.Select(v => (View: v, Grade: words.Grade(v))));
        return best.IsError ? best.Error : Results.Success<IReadOnlyList<SearchIssueView>>([.. best.Value.Select(static v => v with { Title = Cut(v.Title) })]);
    }

    // why: a stable order, so among equal grades the newest stays first
    private static Result<IReadOnlyList<TView>> Best<TView>(IEnumerable<(TView View, int? Grade)> graded) =>
        Results.Success<IReadOnlyList<TView>>([.. graded.Where(static g => g.Grade is not null).OrderBy(static g => g.Grade).Take(PerKind).Select(static g => g.View)]);
}
