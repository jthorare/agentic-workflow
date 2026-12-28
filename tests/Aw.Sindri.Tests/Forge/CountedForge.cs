using Aw.Forge.Core.Ports;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Sindri.Tests.Forge;

/// <summary>A forge that counts its whole thread list reads (issue 5604), and can fail them or run something just before one. Everything else goes to the forge it wraps.</summary>
internal sealed class CountedForge(IForge inner) : IForge
{
    /// <summary>How often the whole thread list was read.</summary>
    internal int ThreadReads { get; private set; }

    /// <summary>What a thread read answers when set.</summary>
    internal Error? ThreadsFailure { get; set; }

    /// <summary>What a read of the pull request answers when set.</summary>
    internal Error? PullFailure { get; set; }

    /// <summary>Runs just before a thread read.</summary>
    internal Action? BeforeThreads { get; set; }

    public ForgeKind Kind => inner.Kind;

    public ValueTask<Result<IReadOnlyList<OpenHead>>> ListOpenHeads(ForgeRepo repo, CancellationToken cancellationToken) => inner.ListOpenHeads(repo, cancellationToken);

    public Result<ForgeRef> Parse(string? link) => inner.Parse(link);

    public ValueTask<Result<IReadOnlyList<CommitChecks>>> RecentChecks(ForgeRepo repo, string branch, CancellationToken cancellationToken) => inner.RecentChecks(repo, branch, cancellationToken);

    public ValueTask<Result<PullSnapshot>> GetPull(ForgeRef pull, CancellationToken cancellationToken) =>
        PullFailure is { } failure ? ValueTask.FromResult<Result<PullSnapshot>>(failure) : inner.GetPull(pull, cancellationToken);

    public ValueTask<Result<IReadOnlyList<PullDigest>>> GetPullDigest(IReadOnlyList<ForgeRef> pulls, CancellationToken cancellationToken) => inner.GetPullDigest(pulls, cancellationToken);

    public async ValueTask<Result<IReadOnlyList<ForgeThread>>> ListThreads(ForgeRef pull, CancellationToken cancellationToken)
    {
        ThreadReads++;
        BeforeThreads?.Invoke();
        return ThreadsFailure is { } failure ? failure : await inner.ListThreads(pull, cancellationToken);
    }

    public ValueTask<Result<PullObservation>> Observe(ForgeRef pull, CancellationToken cancellationToken) => inner.Observe(pull, cancellationToken);

    public ValueTask<Result<CheckExcerpt>> CheckLog(ForgeRef pull, string check, CancellationToken cancellationToken) => inner.CheckLog(pull, check, cancellationToken);

    public ValueTask<Result<Delivery>> Reply(ReplyRequest request, CancellationToken cancellationToken) => inner.Reply(request, cancellationToken);

    public ValueTask<Result<Delivery>> React(ReactionRequest request, CancellationToken cancellationToken) => inner.React(request, cancellationToken);

    public ValueTask<Result<PushOutcome>> Push(PushRequest request, CancellationToken cancellationToken) => inner.Push(request, cancellationToken);

    public ValueTask<Result<ForgeRef?>> FindPull(FindPullQuery query, CancellationToken cancellationToken) => inner.FindPull(query, cancellationToken);

    public ValueTask<Result<ForgeRef>> OpenPull(OpenPullRequest request, CancellationToken cancellationToken) => inner.OpenPull(request, cancellationToken);

    public ValueTask<Result<Unit>> UpdatePull(UpdatePullRequest request, CancellationToken cancellationToken) => inner.UpdatePull(request, cancellationToken);

    public ValueTask<Result<Unit>> Retarget(ForgeRef pull, string newBase, CancellationToken cancellationToken) => inner.Retarget(pull, newBase, cancellationToken);

    public ValueTask<Result<MergeOutcome>> Merge(MergeRequest request, CancellationToken cancellationToken) => inner.Merge(request, cancellationToken);

    public ValueTask<Result<Unit>> SetThreadResolved(ForgeRef pull, string thread, bool resolved, CancellationToken cancellationToken) => inner.SetThreadResolved(pull, thread, resolved, cancellationToken);

    public ValueTask<Result<int>> RerunChecks(ForgeRef pull, string sha, CancellationToken cancellationToken) => inner.RerunChecks(pull, sha, cancellationToken);

    public ValueTask<Result<string>> Self(CancellationToken cancellationToken) => inner.Self(cancellationToken);

    public ValueTask<Result<PullEnd>> GetPullEnd(ForgeRef pull, CancellationToken cancellationToken) => inner.GetPullEnd(pull, cancellationToken);

    public ValueTask<Result<string>> DefaultBranch(ForgeRepo repo, CancellationToken cancellationToken) => inner.DefaultBranch(repo, cancellationToken);

    public ValueTask<Result<PullFiles>> Files(ForgeRef pull, CancellationToken cancellationToken) => inner.Files(pull, cancellationToken);

    public ValueTask<Result<string>> FileText(ForgeRef pull, string path, string sha, CancellationToken cancellationToken) => inner.FileText(pull, path, sha, cancellationToken);

    public ValueTask<Result<ReviewOutcome>> SubmitReview(SubmitReviewRequest request, CancellationToken cancellationToken) => inner.SubmitReview(request, cancellationToken);
}
