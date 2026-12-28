using Aw.Kernel;
using Aw.Sindri.Core.Forge;
using Results = Aw.Kernel.Results;

namespace Aw.Sindri.Host.Forge;

/// <summary>
/// The <see cref="IPullRequests"/> Sindri registers: each call asks <see cref="EffectiveForge"/> for the approved profile's 'workflow.forge' block
/// (falling back to GitHub on github.com when a GitHub connection exists) and goes to the adapter it names (<see cref="ForgePullRequests"/>);
/// otherwise it falls back to <see cref="NoForgePullRequests"/>. Approving a profile or connecting GitHub switches the forge without a restart,
/// and the adapter is built once per distinct block.
/// </summary>
/// <param name="effective">Resolves the effective forge configuration.</param>
/// <param name="environment">Reads an environment variable.</param>
/// <param name="clock">The clock.</param>
/// <param name="connected">The environment with the connected GitHub account behind it, read for github.com only.</param>
internal sealed class ConfiguredPullRequests(EffectiveForge effective, Func<string, string?> environment, TimeProvider clock, Func<string, string?>? connected = null) : IPullRequests
{
    private static readonly NoForgePullRequests _none = new();

    private readonly Lock _gate = new();
    private (string Key, IPullRequests Adapter)? _built;

    public ValueTask<Result<PullView>> Get(string link, CancellationToken cancellationToken)
        => Call(pulls => pulls.Get(link, cancellationToken), cancellationToken);

    public ValueTask<Result<CheckExcerpt>> CheckLog(string link, string check, CancellationToken cancellationToken)
        => Call(pulls => pulls.CheckLog(link, check, cancellationToken), cancellationToken);

    public ValueTask<Result<PullPushOutcome>> Push(PullPush push, CancellationToken cancellationToken)
        => Call(pulls => pulls.Push(push, cancellationToken), cancellationToken);

    public ValueTask<Result<IReadOnlyList<BranchCommitChecks>>> RecentChecks(string link, string branch, CancellationToken cancellationToken)
        => Call(pulls => pulls.RecentChecks(link, branch, cancellationToken), cancellationToken);

    public ValueTask<Result<int>> RerunChecks(string link, string sha, CancellationToken cancellationToken)
        => Call(pulls => pulls.RerunChecks(link, sha, cancellationToken), cancellationToken);

    public ValueTask<Result<string>> Self(CancellationToken cancellationToken)
        => Call(pulls => pulls.Self(cancellationToken), cancellationToken);

    public ValueTask<Result<IReadOnlyList<PullThread>>> Threads(string link, CancellationToken cancellationToken)
        => Call(pulls => pulls.Threads(link, cancellationToken), cancellationToken);

    public ValueTask<Result<PullMergeOutcome>> Merge(PullMerge request, CancellationToken cancellationToken)
        => Call(pulls => pulls.Merge(request, cancellationToken), cancellationToken);

    public ValueTask<Result<PullDelivery>> Reply(PullReply request, CancellationToken cancellationToken)
        => Call(pulls => pulls.Reply(request, cancellationToken), cancellationToken);

    public ValueTask<Result<PullDelivery>> React(PullReaction request, CancellationToken cancellationToken)
        => Call(pulls => pulls.React(request, cancellationToken), cancellationToken);

    public ValueTask<Result<Unit>> SetThreadResolved(string link, string thread, bool resolved, CancellationToken cancellationToken)
        => Call(pulls => pulls.SetThreadResolved(link, thread, resolved, cancellationToken), cancellationToken);

    public ValueTask<Result<PullPushOutcome>> PushBranch(PullBranchPush push, CancellationToken cancellationToken)
        => Call(pulls => pulls.PushBranch(push, cancellationToken), cancellationToken);

    public ValueTask<Result<OpenedPull?>> Find(FindPull query, CancellationToken cancellationToken)
        => Call(pulls => pulls.Find(query, cancellationToken), cancellationToken);

    public ValueTask<Result<PullEnding>> Ending(string link, CancellationToken cancellationToken)
        => Call(pulls => pulls.Ending(link, cancellationToken), cancellationToken);

    public ValueTask<Result<IReadOnlyList<OpenHead>>> OpenHeads(PullRepo repo, CancellationToken cancellationToken)
        => Call(pulls => pulls.OpenHeads(repo, cancellationToken), cancellationToken);

    public ValueTask<Result<OpenedPull>> Open(OpenPull request, CancellationToken cancellationToken)
        => Call(pulls => pulls.Open(request, cancellationToken), cancellationToken);

    public ValueTask<Result<Unit>> Update(string link, string? title, string? body, CancellationToken cancellationToken)
        => Call(pulls => pulls.Update(link, title, body, cancellationToken), cancellationToken);

    public ValueTask<Result<Unit>> Retarget(string link, string newBase, CancellationToken cancellationToken)
        => Call(pulls => pulls.Retarget(link, newBase, cancellationToken), cancellationToken);

    public ValueTask<Result<string>> DefaultBranch(PullRepo repo, CancellationToken cancellationToken)
        => Call(pulls => pulls.DefaultBranch(repo, cancellationToken), cancellationToken);

    public ValueTask<Result<string>> BranchHead(PullRepo repo, string branch, CancellationToken cancellationToken)
        => Call(pulls => pulls.BranchHead(repo, branch, cancellationToken), cancellationToken);

    public ValueTask<Result<IReadOnlyList<PullDigest>>> Digest(IReadOnlyList<string> links, CancellationToken cancellationToken)
        => Call(pulls => pulls.Digest(links, cancellationToken), cancellationToken);

    public ValueTask<Result<PullFiles>> Files(string link, CancellationToken cancellationToken)
        => Call(pulls => pulls.Files(link, cancellationToken), cancellationToken);

    public ValueTask<Result<Core.Reviews.Readiness.ObservedPull>> Observe(string link, CancellationToken cancellationToken)
        => Call(pulls => pulls.Observe(link, cancellationToken), cancellationToken);

    public ValueTask<Result<string>> FileText(string link, string path, string sha, CancellationToken cancellationToken)
        => Call(pulls => pulls.FileText(link, path, sha, cancellationToken), cancellationToken);

    public ValueTask<Result<PullReviewOutcome>> SubmitReview(PullReview review, CancellationToken cancellationToken)
        => Call(pulls => pulls.SubmitReview(review, cancellationToken), cancellationToken);

    private async ValueTask<Result<T>> Call<T>(Func<IPullRequests, ValueTask<Result<T>>> call, CancellationToken cancellationToken)
    {
        var pulls = await Resolve(cancellationToken).ConfigureAwait(false);
        return pulls.IsError ? pulls.Error : await call(pulls.Value).ConfigureAwait(false);
    }

    private async ValueTask<Result<IPullRequests>> Resolve(CancellationToken cancellationToken)
    {
        var resolved = await effective.Current(cancellationToken).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        if (resolved.Value is not { } settings)
        {
            return _none;
        }

        var key = string.Join('\n', settings.Adapter, string.Join(',', settings.Hosts ?? []), settings.Credential);
        lock (_gate)
        {
            if (_built is { } built && built.Key == key)
            {
                return Results.Success(built.Adapter);
            }
        }

        var forge = ForgeAdapters.Create(settings, ForgeEnvironment.For(settings, environment, connected), clock);
        if (forge.IsError)
        {
            return forge.Error;
        }

        IPullRequests adapter = new ForgePullRequests(forge.Value);
        lock (_gate)
        {
            _built = (key, adapter);
        }

        return Results.Success(adapter);
    }
}
