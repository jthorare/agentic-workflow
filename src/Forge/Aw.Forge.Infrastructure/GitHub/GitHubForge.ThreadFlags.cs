using System.Text.Json;
using Aw.Forge.Core;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>What ListThreads reads in full or not at all (issue 5444): the inline comments and the thread flags.</summary>
internal sealed partial class GitHubForge
{
    // Every inline comment of the pull: a thread's root comment is one of them, so a list cut short would drop threads without a word.
    private async ValueTask<Result<IReadOnlyList<JsonElement>>> InlineComments(ForgeRef pull, CancellationToken cancellationToken)
    {
        var pages = await _api.Pages(pull.Host, Inv.S($"{RepoPath(pull)}/pulls/{pull.Number}/comments?per_page=100"), GitHubObservation.PageLimit, static _ => false, cancellationToken).ConfigureAwait(false);
        if (pages.IsError)
        {
            return pages.Error;
        }

        return pages.Value.More
            ? ForgeErrors.Rejected.With(Inv.S($"the pull request has more than {GitHubObservation.PageLimit * 100} inline comments; they were not all read"))
            : Results.Success<IReadOnlyList<JsonElement>>([.. pages.Value.Replies.SelectMany(static r => r.Body.Items())]);
    }

    // The resolved and outdated flag of every review thread, keyed by its root comment (issue 5444). It reads every page of the
    // connection; a page that fails, a cursor that is missing or repeats and pages past the limit are errors, because a thread
    // with no flag reads as open. A count that differs from the forge's own is read once more (a thread added or deleted while
    // the pages were read is normal on a busy pull request), then it is an error too.
    private async ValueTask<Result<Dictionary<long, (bool Resolved, bool Outdated)>>> ThreadFlags(ForgeRef pull, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var read = await WalkThreadFlags(pull, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            var walk = read.Value;
            if (walk.Total is not { } expected || expected == walk.Nodes)
            {
                return walk.Flags;
            }

            if (attempt == 2)
            {
                return ForgeErrors.Rejected.With(Inv.S($"read {walk.Nodes} of the {expected} review threads the forge reported, twice"));
            }
        }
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
