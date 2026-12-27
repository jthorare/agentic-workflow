using Aw.Forge.Core.Pulls;
using Aw.Kernel;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Host.Forge;

/// <summary>The strict reading (issue 5222): the forge's PullObservation mapped into Sindri's own records. Identity comes from authenticated fields only.</summary>
internal sealed partial class ForgePullRequests
{
    public async ValueTask<Result<ObservedPull>> Observe(string link, CancellationToken cancellationToken)
    {
        var parsed = forge.Parse(link);
        if (parsed.IsError)
        {
            return PullErrors.From(parsed.Error);
        }

        var read = await forge.Observe(parsed.Value, cancellationToken).ConfigureAwait(false);
        return read.IsError ? PullErrors.From(read.Error) : Map(parsed.Value.Link, read.Value);
    }

    private static ObservedPull Map(string link, PullObservation o)
    {
        var t = o.Target;
        var target = new ObservedPullTarget(t.RepoId, link, t.Number, t.BaseRef, t.BaseTip, t.MergeBase, t.Head, t.Status == PullStatus.Open, t.Draft, t.Mergeable);
        return new ObservedPull(
            target,
            o.Complete,
            [.. o.Gaps.Select(static g => new ObservedPullGap(g.Kind.ToString(), g.Source, g.Detail))],
            [.. o.Threads.Where(static x => !x.Resolved).Select(static x => x.RootId)],
            [.. o.Reviews.Select(static r => new ObservedPullReview(r.Id, r.State, r.Commit, Actor(r.Author), r.SubmittedAt, r.Body, r.BodyDigest, r.Url) { CanWrite = r.CanWrite })],
            [.. o.Comments.Select(static c => new ObservedPullComment(c.Id, Actor(c.Author), c.CreatedAt, c.EditedAt, c.Body))],
            [.. o.Checks.Select(static c => new ObservedPullCheck(c.Name, c.IsStatus, c.AppId, c.Conclusion) { Replaced = c.Replaced })],
            new ObservedPullPolicy(o.Required.Known, [.. o.Required.Contexts.Select(static c => new ObservedPullRequirement(c.Context, c.AppId))]),
            o.Digest);
    }

    // why: a missing account maps to id 0 and not-a-bot, so nothing can match it against an allowlist
    private static ObservedPullActor Actor(ObservedActor a) => new(a.Id, a.Login, a.Kind == ActorKind.Bot, a.AppId);
}
