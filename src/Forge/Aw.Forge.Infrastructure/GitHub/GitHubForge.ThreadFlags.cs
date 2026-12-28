using System.Text.Json;
using Aw.Forge.Core;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>What ListThreads reads in full or not at all (issue 5444): the inline comments and the thread flags.</summary>
internal sealed partial class GitHubForge
{
    // Every item of one list of the pull (inline comments, reviews, top-level comments), or an error: never the first pages alone.
    // A thread's root is an inline comment and Reply looks for its marker in these lists, so a list cut short would drop threads
    // or post a reply twice without a word.
    private static async ValueTask<Result<IReadOnlyList<JsonElement>>> Whole(GitHubApi api, ForgeRef pull, string path, string what, CancellationToken cancellationToken)
    {
        var pages = await api.Pages(pull.Host, path + "?per_page=100", GitHubObservation.PageLimit, static _ => false, cancellationToken).ConfigureAwait(false);
        if (pages.IsError)
        {
            return pages.Error;
        }

        return pages.Value.More
            ? ForgeErrors.Rejected.With(Inv.S($"the pull request has more than {GitHubObservation.PageLimit * 100} {what}; they were not all read"))
            : Results.Success<IReadOnlyList<JsonElement>>([.. pages.Value.Replies.SelectMany(static r => r.Body.Items())]);
    }

    private static ValueTask<Result<IReadOnlyList<JsonElement>>> InlineComments(GitHubApi api, ForgeRef pull, CancellationToken cancellationToken) =>
        Whole(api, pull, Inv.S($"{RepoPath(pull)}/pulls/{pull.Number}/comments"), "inline comments", cancellationToken);

    private ValueTask<Result<IReadOnlyList<JsonElement>>> Reviews(ForgeRef pull, CancellationToken cancellationToken) =>
        Whole(_api, pull, Inv.S($"{RepoPath(pull)}/pulls/{pull.Number}/reviews"), "reviews", cancellationToken);

    private static ValueTask<Result<IReadOnlyList<JsonElement>>> TopLevelComments(GitHubApi api, ForgeRef pull, CancellationToken cancellationToken) =>
        Whole(api, pull, Inv.S($"{RepoPath(pull)}/issues/{pull.Number}/comments"), "top-level comments", cancellationToken);

    // The resolved and outdated flag of every review thread, keyed by its root comment (issue 5444). It reads every page of the
    // connection; a page that fails, a cursor that is missing or repeats and pages past the limit are errors, because a thread
    // with no flag reads as open. A count that differs from the forge's totalCount is read once more (a thread added or deleted
    // while the pages were read is normal on a busy pull request). When the second read ends on its last page with the same
    // number of threads, the threads are what the forge holds and its totalCount is the odd one: they are trusted, so a pull
    // whose totalCount is wrong for good still answers. Two reads that disagree with each other are an error.
    private async ValueTask<Result<Dictionary<long, (bool Resolved, bool Outdated)>>> ThreadFlags(ForgeRef pull, CancellationToken cancellationToken)
    {
        var first = await WalkThreadFlags(pull, cancellationToken).ConfigureAwait(false);
        if (first.IsError || first.Value.Total is not { } expected || expected == first.Value.Nodes)
        {
            return first.IsError ? first.Error : first.Value.Flags;
        }

        var second = await WalkThreadFlags(pull, cancellationToken).ConfigureAwait(false);
        if (second.IsError)
        {
            return second.Error;
        }

        var again = second.Value;
        return again.Total == again.Nodes || again.Nodes == first.Value.Nodes
            ? again.Flags
            : ForgeErrors.Rejected.With(Inv.S($"two reads of the review threads disagree: {first.Value.Nodes} of {expected}, then {again.Nodes} of {again.Total}"));
    }

    private async ValueTask<Result<ThreadFlagPages.Walk>> WalkThreadFlags(ForgeRef pull, CancellationToken cancellationToken)
    {
        var walk = new ThreadFlagPages.Walk();
        for (var page = 1; !walk.Done; page++)
        {
            var reply = await _api.Query(pull.Host, ThreadFlagPages.Body(pull, walk.Cursor), cancellationToken).ConfigureAwait(false);
            if (reply.IsError)
            {
                return reply.Error;
            }

            if (!reply.Value.Ok)
            {
                return GitHubApi.Fail(reply.Value);
            }

            if (reply.Value.Body.At("errors") is not null || ThreadFlagPages.Connection(reply.Value.Body) is not { } connection)
            {
                return ForgeErrors.Rejected.With(Inv.S($"the thread flags could not be read (page {page})"));
            }

            AddFlags(connection, walk);
            var step = ThreadFlagPages.Advance(walk, connection, page, GitHubObservation.PageLimit);
            if (step is ThreadFlagPages.Step.BadCursor or ThreadFlagPages.Step.PageLimit)
            {
                return ForgeErrors.Rejected.With(step == ThreadFlagPages.Step.BadCursor
                    ? Inv.S($"page {page} of the thread flags named a next page with a missing or repeated cursor")
                    : Inv.S($"the thread flags have pages left after the {GitHubObservation.PageLimit}-page limit"));
            }
        }

        return walk;
    }

    private static void AddFlags(JsonElement connection, ThreadFlagPages.Walk walk)
    {
        foreach (var node in (connection.At("nodes") ?? default).Items())
        {
            var first = (node.At("comments")?.At("nodes") ?? default).Items().FirstOrDefault();
            walk.Flags[first.Long("databaseId")] = (node.Flag("isResolved"), node.Flag("isOutdated"));
            walk.Nodes++;
        }
    }
}
