using Aw.Kernel.Services;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.CreateItem;
using Aw.Sindri.Features.GetLibrary;
using Aw.Sindri.Features.GetLibraryDoc;
using Aw.Sindri.Features.GetReviewPage;
using Aw.Sindri.Features.GetReviewReadiness;
using Aw.Sindri.Features.LibraryRoots;
using Aw.Sindri.Features.ListReviews;
using Aw.Sindri.Features.ReadPullRequests;
using Aw.Sindri.Features.ReviewListFacts;
using Aw.Sindri.Features.RunReviewAction;
using Aw.Sindri.Features.SendReviewFix;
using Aw.Sindri.Features.SetReviewLogin;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the PR review page (PR review page spec §6.1, §9): the Reviews list, the library page and the login save.</summary>
internal static class ReviewServiceCollectionExtensions
{
    /// <summary>Adds SetReviewLogin behind the command chain, and the approval it settles.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddReviewCommands(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<IValidator<SetReviewLoginRequest>, AcceptAllValidator<SetReviewLoginRequest>>()
            .AddCommand<SetReviewLoginRequest, SetReviewLoginResponse, SetReviewLoginService>()
            .AddScoped<IValidator<ReadPullRequestsRequest>, AcceptAllValidator<ReadPullRequestsRequest>>()
            .AddCommand<ReadPullRequestsRequest, ReadPullRequestsResponse, ReadPullRequestsService>()
            .AddScoped<IValidator<SendReviewFixRequest>, SendReviewFixValidator>()
            .AddCommand<SendReviewFixRequest, SendReviewFixResponse, SendReviewFixService>()
            .AddScoped<IValidator<PostReviewFinding.PostReviewFindingRequest>, PostReviewFinding.PostReviewFindingValidator>()
            .AddCommand<PostReviewFinding.PostReviewFindingRequest, PostReviewFinding.PostReviewFindingResponse, PostReviewFinding.PostReviewFindingService>()
            .AddScoped<SubmitPullReview.ReviewSubmittedRecorder>()
            .AddScoped<IValidator<SubmitPullReview.SubmitPullReviewRequest>, AcceptAllValidator<SubmitPullReview.SubmitPullReviewRequest>>()
            // calls GitHub over HTTPS and serializes per-marker via ReviewTurns, so it never holds the 5 s CommandGateLock
            .AddUngatedCommand<SubmitPullReview.SubmitPullReviewRequest, SubmitPullReview.SubmitPullReviewResponse, SubmitPullReview.SubmitPullReviewService>()
            .AddScoped<IValidator<RunReviewActionRequest>, RunReviewActionValidator>()
            .AddCommand<RunReviewActionRequest, RunReviewActionResponse, RunReviewActionService>()
            .AddScoped<IValidator<RecordReviewReceipt.RecordReviewReceiptRequest>, AcceptAllValidator<RecordReviewReceipt.RecordReviewReceiptRequest>>()
            .AddCommand<
                RecordReviewReceipt.RecordReviewReceiptRequest,
                RecordReviewReceipt.RecordReviewReceiptResponse,
                RecordReviewReceipt.RecordReviewReceiptService>()
            .AddScoped<ReviewPullLinks>().AddScoped<FixThreadPoster>().AddScoped<FixRoute>().AddScoped<FixSentRecorder>().AddScoped<FixTargets>()
            .AddScoped<IFixItems, FixItemMaker>().AddScoped<IReviewRepos, ContextReviewRepos>()
            .AddScoped<LibraryProfileWrite>()
            .AddScoped<IValidator<AddLibraryRootRequest>, AcceptAllValidator<AddLibraryRootRequest>>().AddCommand<AddLibraryRootRequest, LibraryRootResponse, AddLibraryRootService>()
            .AddScoped<IValidator<RemoveLibraryRootRequest>, AcceptAllValidator<RemoveLibraryRootRequest>>().AddCommand<RemoveLibraryRootRequest, LibraryRootResponse, RemoveLibraryRootService>()
            .AddScoped<IValidator<SetLibraryAwRequest>, AcceptAllValidator<SetLibraryAwRequest>>().AddCommand<SetLibraryAwRequest, LibraryRootResponse, SetLibraryAwService>();
    }

    /// <summary>Adds ListReviews behind the query chain, its facts over Context and the summary reader.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddReviewQueries(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<ReviewAccountReader>()
            .AddScoped<IValidator<ListReviewsRequest>, AcceptAllValidator<ListReviewsRequest>>()
            .AddQuery<ListReviewsRequest, ListReviewsResponse, ListReviewsService>()
            .AddScoped<IValidator<GetReviewPageRequest>, AcceptAllValidator<GetReviewPageRequest>>()
            .AddQuery<GetReviewPageRequest, ReviewPageModel, GetReviewPageService>()
            .AddScoped<IValidator<GetReviewReadinessRequest>, AcceptAllValidator<GetReviewReadinessRequest>>()
            .AddQuery<GetReviewReadinessRequest, GetReviewReadinessResponse, GetReviewReadinessService>()
            .AddProjectProofReader()
            .AddScoped<IReviewPageStore, ContextReviewPageStore>()
            .AddScoped<ReviewPageReader>()
            .AddScoped<ReviewPageFactsReader>()
            .AddScoped<ReviewPageCache>()
            .AddScoped<ReviewPageLibraryReader>()
            .AddScoped<IReviewFacts, ContextReviewFacts>()
            .AddScoped<IReviewLibraryState, ContextLibraryState>()
            .AddScoped<IReviewProjects, ProjectReviewNames>()
            // the list reads what is stored; serve's ReviewHeadHost reads the rest from the forge (#5996)
            .AddSingleton<ReviewSummaryReader>().AddSingleton<ReviewHeadReads>().AddSingleton<ReviewCiSignal>().AddSingleton<StoredReviewSummaries>()
            .AddScoped<IValidator<GetLibraryRequest>, AcceptAllValidator<GetLibraryRequest>>()
            .AddQuery<GetLibraryRequest, GetLibraryResponse, GetLibraryService>()
            .AddScoped<ILibraryPageFacts, ContextLibraryPageFacts>()
            .AddScoped<IValidator<GetLibraryDocRequest>, AcceptAllValidator<GetLibraryDocRequest>>()
            .AddQuery<GetLibraryDocRequest, GetLibraryDocResponse, GetLibraryDocService>()
            .AddScoped<ILibraryDocFacts, ContextLibraryDocFacts>();
    }
}
