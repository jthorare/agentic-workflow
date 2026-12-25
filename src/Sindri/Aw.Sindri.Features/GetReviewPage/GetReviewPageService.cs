using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.GetReviewPage;

/// <summary>
/// The PR review page (PR review page spec §6.2, §6.3, §9). Path segments are checked against GitHub's name rules first (400), then the login (<c language="text">review.login</c>, else the GitHub connection's; SND-REVIEW-007) and the synced repos (SND-REVIEW-004).
/// The forge is read by <see cref="ReviewPageReader"/> (a head that moves is read again), the page is built by <see cref="ReviewPageBuilder"/> and cached by <see cref="ReviewPageCache"/>;
/// when the forge can't be reached the newest cached page answers (the cached answer follows the same document rules), and with none cached the answer is SND-REVIEW-503. A PR the forge does not have is SND-REVIEW-404.
/// </summary>
/// <param name="approvals">The approved profile.</param>
/// <param name="store">The stored record, claims and doc map.</param>
/// <param name="reader">The forge reads.</param>
/// <param name="facts">The facts the page is built from.</param>
/// <param name="cache">The page snapshots and list summaries.</param>
/// <param name="account">The GitHub connection, whose login stands in when 'review.login' is not set.</param>
/// <param name="guide">Optional Jev-backed importance classifier for the guided review breakdown.</param>
internal sealed class GetReviewPageService(IApprovedProfile approvals, IReviewPageStore store, ReviewPageReader reader, ReviewPageFactsReader facts, ReviewPageCache cache, IGitHubAccount account, IReviewGuideClassifier? guide = null) : IService<GetReviewPageRequest, ReviewPageModel>
{
    public async ValueTask<Result<ReviewPageModel>> Handle(GetReviewPageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var pull = new ReviewPullRef(request.Owner, request.Repo, request.Number);
        if (!pull.IsValid)
        {
            return SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"not a GitHub pull request name: {request.Owner}/{request.Repo}#{request.Number}"));
        }

        var approved = await approvals.ForRead(cancellationToken).ConfigureAwait(false);
        if (approved.IsError)
        {
            return approved.Error;
        }

        var review = approved.Value?.Profile.Review;
        var login = await Login(review, cancellationToken).ConfigureAwait(false);
        if (login is null)
        {
            return SindriErrors.ReviewNoLogin.With("Set your GitHub login on the Reviews tab first.");
        }

        var stored = await store.Read(pull, cancellationToken).ConfigureAwait(false);
        if (stored.IsError)
        {
            return stored.Error;
        }

        var ask = new ReviewPageAsk(pull, login, review ?? new PrReviewSettings(), stored.Value, stored.Value.Url ?? string.Create(CultureInfo.InvariantCulture, $"https://github.com/{pull.Owner}/{pull.Repo}/pull/{pull.Number}"));
        var answer = await Answer(ask, request.Cached, cancellationToken).ConfigureAwait(false);
        return answer.IsError ? answer : cache.WithFindings(pull, answer.Value);
    }

    // why: the cached page answers only after every refusal in Handle, and before the first forge call (#6004)
    private async ValueTask<Result<ReviewPageModel>> Answer(ReviewPageAsk ask, bool cached, CancellationToken cancellationToken)
    {
        var shown = cached ? await cache.Shown(ask, cancellationToken).ConfigureAwait(false) : null;
        if (shown is not null)
        {
            return shown;
        }

        return await Page(ask, cancellationToken).ConfigureAwait(false);
    }

    // why: 'review.login' is the owner's override; without it the GitHub connection's login stands in
    private async ValueTask<string?> Login(PrReviewSettings? review, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(review?.Login))
        {
            return review.Login;
        }

        var connection = await account.Current(cancellationToken).ConfigureAwait(false);
        return connection.IsSuccess && !string.IsNullOrWhiteSpace(connection.Value.Login) ? connection.Value.Login : null;
    }

    private async ValueTask<Result<ReviewPageModel>> Page(ReviewPageAsk ask, CancellationToken cancellationToken)
    {
        var read = await reader.Read(ask.Link, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            // why: a missing forge config isn't an offline failure — surface it directly instead of claiming "Offline"
            if (string.Equals(read.Error.Code, SindriErrors.NoForge.Code, StringComparison.Ordinal))
            {
                return read.Error;
            }

            // why: a refused credential or host still serves the cache, but says so; "offline" alone would send the owner looking at their network
            return read.Error.Kind == ErrorKind.NotFound
                ? SindriErrors.ReviewPrNotFound.With("PR not found")
                : await cache.Offline(ask, read.Error.Kind == ErrorKind.Forbidden ? read.Error.Code : null, cancellationToken).ConfigureAwait(false);
        }

        var made = await facts.Read(ask, read.Value, cancellationToken).ConfigureAwait(false);
        var page = ReviewPageBuilder.Build(made);
        page = await WithGuide(ask.Pull, page, made, cancellationToken).ConfigureAwait(false);
        return await cache.Save(ask, page, made, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<ReviewPageModel> WithGuide(ReviewPullRef pull, ReviewPageModel page, ReviewPageFacts made, CancellationToken cancellationToken)
    {
        if (guide is null || !made.Files.Ok || made.Files.Value.Files.Count == 0)
        {
            return page;
        }

        var classified = await cache.GuideForHead(pull, made.Pr.HeadSha, guide.Model, cancellationToken).ConfigureAwait(false)
            ?? await guide.Classify(new ReviewGuideInput(made.Pr.Title, made.Pr.Body, made.Files.Value.Files), cancellationToken).ConfigureAwait(false);
        return ReviewGuideBuilder.ApplyToPage(page, classified, made.Settings.Resolved.Groups.Count > 0, made.Settings.Resolved.Collapse);
    }
}
