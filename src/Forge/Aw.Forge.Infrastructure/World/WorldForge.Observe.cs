using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Forge.Infrastructure.GitHub;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.World;

/// <summary>
/// The strict observation over the world (issue 5222, PR 1). What the world can't know (the repository id, the merge base, the
/// required-check policy) is an Unsupported gap until <see cref="SeedObservation"/> gives it, so an unseeded pull request is
/// never a complete reading. A seeded move lands between the two target reads, once, as a push from elsewhere would.
/// </summary>
internal partial class WorldForge
{
    public ValueTask<Result<PullObservation>> Observe(ForgeRef pull, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Guard(pull.Host) is { } refused)
        {
            return Done<PullObservation>(refused);
        }

        var before = Read(pull, (_, p) => Results.Success((Parts: Parts(p), Gaps: Unsupported(p))));
        if (before.IsError)
        {
            return Done<PullObservation>(before.Error);
        }

        var move = Count(() => store.Write(state => Results.Success(Find(state, pull) is { } p && Move(p))));
        var after = Read(pull, (_, p) => Results.Success((p.HeadSha, p.BaseSha)));
        var (parts, gaps) = before.Value;
        if (move.IsSuccess && after.IsSuccess)
        {
            Moved(gaps, "head", parts.Target.Head, after.Value.HeadSha);
            Moved(gaps, "base tip", parts.Target.BaseTip, after.Value.BaseSha);
        }

        return Done(Results.Success(new PullObservation(parts.Target, _clock.GetUtcNow(), gaps, RetryAfter: null, parts.Counts, parts.Threads, parts.Reviews, parts.Comments, parts.Checks, parts.Required, parts.Digest())));
    }

    public Result<Unit> SeedObservation(SeedObservationRequest request) =>
        Guard(request.Pull.Host) is { } refused
            ? refused
            : Write(request.Pull, (_, p) =>
            {
                p.RepoId = request.RepoId;
                p.MergeBase = request.MergeBase;
                p.Required = request.Required is null ? null : [.. request.Required.Select(r => new WorldRequired { Context = r.Context, AppId = r.AppId, Source = r.Source })];
                p.MoveHeadTo = request.MoveHeadTo;
                p.MoveBaseTo = request.MoveBaseTo;
                return Results.Ok();
            });

    // A move is a push from elsewhere: it moves the version stamp like AdvanceHead does, and happens once.
    private static bool Move(WorldPull p)
    {
        var moved = p.MoveHeadTo is not null || p.MoveBaseTo is not null;
        p.HeadSha = p.MoveHeadTo ?? p.HeadSha;
        p.BaseSha = p.MoveBaseTo ?? p.BaseSha;
        p.MoveHeadTo = null;
        p.MoveBaseTo = null;
        p.Stamp += moved ? 1 : 0;
        return moved;
    }

    private static void Moved(List<ObservationGap> gaps, string what, string before, string after)
    {
        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            gaps.Add(new ObservationGap(ObservationGapKind.TargetMoved, "target", $"the {what} moved from {before} to {after} during the reading"));
        }
    }

    private static List<ObservationGap> Unsupported(WorldPull p)
    {
        var gaps = new List<ObservationGap>();
        if (p.RepoId <= 0)
        {
            gaps.Add(new ObservationGap(ObservationGapKind.Unsupported, "target", "no repository id was seeded"));
        }

        if (p.MergeBase is null)
        {
            gaps.Add(new ObservationGap(ObservationGapKind.Unsupported, "merge-base", "no merge base was seeded"));
        }

        if (p.Required is null)
        {
            gaps.Add(new ObservationGap(ObservationGapKind.Unsupported, "policy", "no required-check policy was seeded"));
        }

        return gaps;
    }

    private static ObservationParts Parts(WorldPull p)
    {
        var target = new ObservedTarget(p.RepoId, p.Host, p.Owner, p.Repo, p.Number, p.BaseRef, p.BaseSha, p.MergeBase, p.HeadSha, p.Status, p.Draft, p.Mergeable);
        var threads = p.Threads.Where(t => t.Kind == CommentKind.Thread).Select(t => new ObservedThread(KeyId(t.Key), t.Resolved, t.Outdated, t.Path, t.Line, OriginalCommit: null, Actor(t), t.CreatedAt, t.EditedAt, [], t.Body, ObservationParts.Sha(t.Body), Url: null)).ToList();
        var reviews = p.Threads.Where(t => t.Kind == CommentKind.Review).Select(t => new ObservedReview(KeyId(t.Key), "COMMENTED", Commit: null, Actor(t), t.CreatedAt, t.Body, ObservationParts.Sha(t.Body), Url: null)).ToList();
        var comments = p.Threads.Where(t => t.Kind == CommentKind.Comment).Select(t => new ObservedComment(KeyId(t.Key), Actor(t), t.CreatedAt, t.EditedAt, t.Body, ObservationParts.Sha(t.Body), Url: null)).ToList();
        var checks = (p.Runs ?? []).Select(r => new ObservedCheck(r.Name, IsStatus: false, AppId: null, r.App, r.Conclusion, r.Sha, CompletedAt: null)).ToList();
        var required = new RequiredChecks(p.Required is not null, [.. (p.Required ?? []).Select(r => new RequiredContext(r.Context, r.AppId, r.Source))]);
        var counts = new ObservationCounts(1, threads.Count, threads.Count, threads.Count, reviews.Count, comments.Count, checks.Count);
        return new ObservationParts(target, threads, reviews, comments, checks, required, counts);
    }

    // why: the world has logins only, no account ids; the id stays 0 so nothing can treat a world author as authenticated
    private static ObservedActor Actor(WorldThread t) => new(0, t.Author, t.IsBot ? ActorKind.Bot : ActorKind.User, AppId: null, AppSlug: null);

    private static long KeyId(string key) =>
        long.TryParse(key.AsSpan(key.IndexOf(':', StringComparison.Ordinal) + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : 0;
}
