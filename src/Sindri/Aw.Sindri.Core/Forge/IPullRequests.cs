using Aw.Kernel;

namespace Aw.Sindri.Core.Forge;

/// <summary>
/// The pull requests Sindri follows and opens (PR babysitter spec PB10 and §10.2, BD1): Sindri's own port over the forge, with only what its
/// steps and effects need and Sindri's types and strings. Its adapters sit in the Host, the one project that may reference the forge package.
/// Everything the forge returns (a check's log, a title) is untrusted text. Every member answers an error rather than throwing: SND-FORGE-001
/// when the approved profile names no forge, SND-FORGE-002 when the forge or the profile's host list refuses the call, SND-FORGE-003 when the
/// pull request isn't there, SND-FORGE-004 when the forge can't be reached, SND-FORGE-005 when the forge refuses this one repo.
/// </summary>
public interface IPullRequests
{
    /// <summary>Reads a pull request: its state, its head, its checks, its review decision and whether it merges. It does not read the review threads; <see cref="Threads"/> does.</summary>
    /// <param name="link">The pull request's link, as 'fact:pr' holds it.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pull request, or the error.</returns>
    public ValueTask<Result<PullView>> Get(string link, CancellationToken cancellationToken);

    /// <summary>Whether one pull request is still open, in one request.</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>How it stands, or the forge's error.</returns>
    public ValueTask<Result<PullEnding>> Ending(string link, CancellationToken cancellationToken);

    /// <summary>Reads the lines of one check's log that explain its failure, capped and scrubbed by the forge port. The text is untrusted.</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="check">The check's name, as <see cref="PullChecks.Failing"/> lists it.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The excerpt, or the error.</returns>
    public ValueTask<Result<CheckExcerpt>> CheckLog(string link, string check, CancellationToken cancellationToken);

    /// <summary>Pushes a workspace commit to the pull request's head branch, with a lease on the tip the caller saw. Never rebases, never forces past the lease, never pushes to a fork.</summary>
    /// <param name="push">The push.</param>
    /// <param name="cancellationToken">Cancels the push.</param>
    /// <returns>How it ended when git itself worked, or the error.</returns>
    public ValueTask<Result<PullPushOutcome>> Push(PullPush push, CancellationToken cancellationToken);

    /// <summary>Asks the forge to run the failed checks of a commit again.</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="sha">The commit whose failed checks run again.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>How many checks were asked to run again, or the error.</returns>
    public ValueTask<Result<int>> RerunChecks(string link, string sha, CancellationToken cancellationToken);

    /// <summary>Reads the newest commits of a branch of the pull request's repository with their checks.</summary>
    /// <param name="link">The pull request's link, which names the repository.</param>
    /// <param name="branch">The branch, such as the pull request's base branch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The commits, newest first, or the error.</returns>
    public ValueTask<Result<IReadOnlyList<BranchCommitChecks>>> RecentChecks(string link, string branch, CancellationToken cancellationToken);

    /// <summary>The login Sindri acts as on the forge.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The login, or the error.</returns>
    public ValueTask<Result<string>> Self(CancellationToken cancellationToken);

    /// <summary>Lists the pull request's review threads, review bodies and top-level comments, oldest first. The texts are untrusted.</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The threads, or the error.</returns>
    public ValueTask<Result<IReadOnlyList<PullThread>>> Threads(string link, CancellationToken cancellationToken);

    /// <summary>Merges a pull request if its head is still the one the caller saw and the forge's rules allow it.</summary>
    /// <param name="request">The merge.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>How it ended, or the error.</returns>
    public ValueTask<Result<PullMergeOutcome>> Merge(PullMerge request, CancellationToken cancellationToken);

    /// <summary>Replies on a thread or on the pull request, once per marker. The forge adapter redacts the text.</summary>
    /// <param name="request">The reply.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Whether it was posted now or before, or the error.</returns>
    public ValueTask<Result<PullDelivery>> Reply(PullReply request, CancellationToken cancellationToken);

    /// <summary>Resolves or unresolves a review thread. Asking for what the thread already is succeeds.</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="thread">The thread's key, as <see cref="Threads"/> gives it.</param>
    /// <param name="resolved">True to resolve, false to open it again.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or the error.</returns>
    public ValueTask<Result<Unit>> SetThreadResolved(string link, string thread, bool resolved, CancellationToken cancellationToken);

    /// <summary>Reacts to a thread, once per marker.</summary>
    /// <param name="request">The reaction.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Whether it was posted now or before, or the error.</returns>
    public ValueTask<Result<PullDelivery>> React(PullReaction request, CancellationToken cancellationToken);

    /// <summary>
    /// Pushes a branch to the repository before any pull request exists, with a lease on the tip the caller saw (a null lease means the branch must not exist yet).
    /// Never forces past the lease. A host outside the profile's list is SND-FORGE-002.
    /// </summary>
    /// <param name="push">The push.</param>
    /// <param name="cancellationToken">Cancels the push.</param>
    /// <returns>How it ended when git itself worked, or the error.</returns>
    public ValueTask<Result<PullPushOutcome>> PushBranch(PullBranchPush push, CancellationToken cancellationToken);

    /// <summary>Finds the open pull request for a head branch (and the marker its body carries, when the query names one).</summary>
    /// <param name="query">What to look for.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The pull request, a success with null when there is none, or the error.</returns>
    public ValueTask<Result<OpenedPull?>> Find(FindPull query, CancellationToken cancellationToken);

    /// <summary>Lists a repository's open pull requests with their head branches, so a caller with many branches asks once.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The open pull requests.</returns>
    public ValueTask<Result<IReadOnlyList<OpenHead>>> OpenHeads(PullRepo repo, CancellationToken cancellationToken);

    /// <summary>Opens a pull request. The head branch must already be on the remote at the head sha. A marker is added to the body, so Find can recognise the pull request later.</summary>
    /// <param name="request">The pull request to open.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The new pull request, or the error.</returns>
    public ValueTask<Result<OpenedPull>> Open(OpenPull request, CancellationToken cancellationToken);

    /// <summary>Changes a pull request's title and body; a null keeps what it has. A new body replaces the old one whole (the marker too, so the caller keeps it).</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="title">The new title, or null.</param>
    /// <param name="body">The new body, or null.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or the error.</returns>
    public ValueTask<Result<Unit>> Update(string link, string? title, string? body, CancellationToken cancellationToken);

    /// <summary>Points a pull request at another base branch.</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="newBase">The branch name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or the error.</returns>
    public ValueTask<Result<Unit>> Retarget(string link, string newBase, CancellationToken cancellationToken);

    /// <summary>Reads a repository's default branch name.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The branch name, or the error.</returns>
    public ValueTask<Result<string>> DefaultBranch(PullRepo repo, CancellationToken cancellationToken);

    /// <summary>Reads the newest commit of a branch of a repository.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="branch">The branch name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The newest commit sha, or the error.</returns>
    public ValueTask<Result<string>> BranchHead(PullRepo repo, string branch, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the cheap digest of many pull requests, in order. The adapter sends them to the forge at most <see cref="DigestBatchSize"/> at a time, so a long
    /// list is several calls; one link the forge refuses or can't find fails the whole read.
    /// </summary>
    /// <param name="links">The pull requests' links.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>One digest per link, in order, or the error.</returns>
    public ValueTask<Result<IReadOnlyList<PullDigest>>> Digest(IReadOnlyList<string> links, CancellationToken cancellationToken);

    /// <summary>Lists the files a pull request changes, up to the forge's cap. The patches are untrusted text.</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The files, and whether the cap cut the list, or the error.</returns>
    public ValueTask<Result<PullFiles>> Files(string link, CancellationToken cancellationToken);

    /// <summary>Reads a file's text at a commit, capped at 1 MiB. The text is untrusted.</summary>
    /// <param name="link">The pull request's link, which names the repository.</param>
    /// <param name="path">The file's path.</param>
    /// <param name="sha">The commit.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The text, or the error (SND-FORGE-003 for a missing, binary or removed file).</returns>
    public ValueTask<Result<string>> FileText(string link, string path, string sha, CancellationToken cancellationToken);

    /// <summary>Posts a review as the credential the port holds, once per marker, only if the head is still the expected one. The forge adapter redacts the text.</summary>
    /// <param name="review">The review.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>How it ended, or the error.</returns>
    public ValueTask<Result<PullReviewOutcome>> SubmitReview(PullReview review, CancellationToken cancellationToken);

    /// <summary>The most pull requests one forge call carries in <see cref="Digest"/>.</summary>
    public const int DigestBatchSize = 20;

    /// <summary>
    /// Reads a pull request strictly for a readiness decision (issue 5222): every page of every source at the pinned head, the
    /// base branch's required checks, and the target read before and after. Read-only. An incomplete reading is a success whose
    /// gaps say why; an error means nothing usable was read.
    /// </summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="cancellationToken">Cancels the reading; a cancelled reading never returns a result.</param>
    /// <returns>The reading, or the error.</returns>
    public ValueTask<Result<Reviews.Readiness.ObservedPull>> Observe(string link, CancellationToken cancellationToken);
}
