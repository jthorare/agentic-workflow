using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Testing.Forge;

/// <summary>
/// An in-memory <see cref="IPullRequests"/> over a list of pull requests on allowed hosts. Held to <see cref="PullRequestsContract"/>. A test seeds a pull request
/// with <see cref="Add(PullRepo, string, string)"/> and reads what the port did from <see cref="Calls"/> and <see cref="Pulls"/>.
/// </summary>
/// <param name="hosts">The hosts the profile allows.</param>
public sealed class FakePullRequests(IEnumerable<string> hosts) : IPullRequests
{
    private readonly HashSet<string> _hosts = new(hosts, StringComparer.Ordinal);
    private readonly List<FakePull> _pulls = [];
    private readonly Dictionary<string, string> _tips = new(StringComparer.Ordinal);
    private readonly HashSet<string> _delivered = new(StringComparer.Ordinal);

    /// <summary>Gets or sets an error that Find, Open, Update and PushBranch answer when set.</summary>
    public Error? Failure { get; set; }

    /// <summary>Gets or sets what <see cref="SubmitReview"/> answers after it has posted: the review arrived and its answer was lost.</summary>
    public Error? ReviewAnswerLost { get; set; }

    /// <summary>Gets or sets what a <see cref="SubmitReview"/> waits for before it reads and posts.</summary>
    public TaskCompletionSource? ReviewGate { get; set; }

    /// <summary>Gets how many <see cref="SubmitReview"/> calls have arrived.</summary>
    public int ReviewsEntered { get; private set; }

    /// <summary>Gets or sets an error that <see cref="Get"/> answers when set (the forge is unreachable).</summary>
    public Error? GetFailure { get; set; }

    /// <summary>Gets the errors <see cref="Get"/> answers for a pull request of the repo named by the key ("owner/name"), whatever its number (the forge turns that repo away).</summary>
    public IDictionary<string, Error> GetFailuresByRepo { get; } = new Dictionary<string, Error>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the head commits successive <see cref="Get"/> calls move the pull request to, one per call, until the queue is empty (a pull request that moves while it is read).</summary>
    public Queue<string> HeadScript { get; } = new();

    /// <summary>Gets or sets an error that <see cref="Files"/> answers when set.</summary>
    public Error? FilesFailure { get; set; }

    /// <summary>Gets or sets an error that <see cref="Threads"/> answers when set.</summary>
    public Error? ThreadsFailure { get; set; }

    /// <summary>Gets the requests Open received, in order.</summary>
    public IList<OpenPull> Opened { get; } = [];

    /// <summary>Gets the branch pushes PushBranch received, in order.</summary>
    public IList<PullBranchPush> Pushed { get; } = [];

    /// <summary>Gets or sets what PushBranch answers when the lease holds.</summary>
    public PullPushOutcome PushOutcome { get; set; } = PullPushOutcome.Pushed;

    /// <summary>Gets the (link, title, body) triples Update received, in order.</summary>
    public IList<(string Link, string? Title, string? Body)> Updated { get; } = [];

    /// <summary>Gets the replies Reply received, in order (a repeated marker is listed too: the fake answers AlreadyDelivered for it).</summary>
    public IList<PullReply> Replies { get; } = [];

    /// <summary>Gets the operations called, in order.</summary>
    public IList<string> Calls { get; } = [];

    /// <summary>Gets the log CheckLog answers for a check by name; a check not listed answers "log of NAME".</summary>
    public IDictionary<string, string> CheckLogs { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets or sets an error that <see cref="CheckLog"/> answers when set.</summary>
    public Error? CheckLogFailure { get; set; }

    /// <summary>Gets or sets what runs before <see cref="CheckLog"/> answers, such as a push that moves the head meanwhile.</summary>
    public Action? BeforeCheckLog { get; set; }

    /// <summary>Gets the merges asked for, in order.</summary>
    public IList<PullMerge> Merges { get; } = [];

    /// <summary>Gets or sets a status Merge answers instead of merging; null merges when the expected head holds.</summary>
    public PullMergeStatus? MergeStatus { get; set; }

    /// <summary>Gets or sets the reason a <see cref="MergeStatus"/> answer carries.</summary>
    public string? MergeReason { get; set; }

    /// <summary>Gets or sets an outcome Push answers instead of checking its lease; null checks it.</summary>
    public PullPushOutcome? PushAnswer { get; set; }

    /// <summary>Gets the pushes asked for, in order.</summary>
    public IList<PullPush> Pushes { get; } = [];

    /// <summary>Gets the re-runs asked for (link and commit), in order.</summary>
    public IList<(string Link, string Sha)> Reruns { get; } = [];

    /// <summary>Gets or sets the error <see cref="Self"/> answers, or null for the login.</summary>
    public Error? SelfError { get; set; }

    /// <summary>Gets or sets the login <see cref="Self"/> answers.</summary>
    public string SelfLogin { get; set; } = "sindri";

    /// <summary>Gets or sets a task <see cref="Self"/> awaits first (a test makes the forge hang with it).</summary>
    public Func<CancellationToken, Task>? BeforeSelf { get; set; }

    /// <summary>Gets the default branch per repository; a repository not listed has "main".</summary>
    public IDictionary<PullRepo, string> DefaultBranches { get; } = new Dictionary<PullRepo, string>();

    /// <summary>Gets how many links each <see cref="Digest"/> call carried, in order.</summary>
    public IList<int> DigestSizes { get; } = [];

    /// <summary>Gets the pull requests, with what Open and Update gave them.</summary>
    public IReadOnlyList<FakePull> Pulls => _pulls;

    /// <summary>Adds an open pull request.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="head">The head branch.</param>
    /// <param name="headSha">The head's tip.</param>
    /// <returns>The pull request.</returns>
    public FakePull Add(PullRepo repo, string head, string headSha)
    {
        ArgumentNullException.ThrowIfNull(repo);
        var pull = new FakePull(repo, _pulls.Count + 1, head, headSha);
        _pulls.Add(pull);
        return pull;
    }

    /// <summary>Adds an open pull request with a given number.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="number">The pull request number.</param>
    /// <param name="head">The head branch.</param>
    /// <param name="headSha">The head's tip.</param>
    /// <returns>The pull request.</returns>
    public FakePull Add(PullRepo repo, int number, string head, string headSha)
    {
        ArgumentNullException.ThrowIfNull(repo);
        var pull = new FakePull(repo, number, head, headSha);
        _pulls.Add(pull);
        return pull;
    }

    /// <summary>Puts an open pull request on the fake forge, as if the request had opened it.</summary>
    /// <param name="request">What it was opened with.</param>
    /// <returns>The pull request.</returns>
    public OpenedPull Seed(OpenPull request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var pull = Add(request.Repo, request.Head, request.HeadSha);
        pull.Title = request.Title;
        pull.Body = request.Body;
        pull.Draft = request.Draft;
        pull.Labels = [.. request.Labels ?? []];
        pull.Marker = request.Marker;
        pull.Base = request.Base;
        _tips[$"{request.Repo.Host}/{request.Repo.Owner}/{request.Repo.Name}#{request.Head}"] = request.HeadSha;
        return new OpenedPull(pull.Link, pull.Number);
    }

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<OpenHead>>> OpenHeads(PullRepo repo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repo);
        Calls.Add("OpenHeads");
        if (Refuse(repo.Host) is { } refused)
        {
            return ValueTask.FromResult<Result<IReadOnlyList<OpenHead>>>(refused);
        }

        return ValueTask.FromResult(GetFailuresByRepo.TryGetValue($"{repo.Owner}/{repo.Name}", out var failure)
            ? failure
            : Results.Success<IReadOnlyList<OpenHead>>([.. _pulls.Where(p => p.Repo == repo && p.State == PullState.Open)
                .Select(p => new OpenHead(p.Number, p.HeadUnknown ? string.Empty : p.Head, p.HeadUnknown ? null : (p.HeadRepo ?? (p.Repo.Owner + "/" + p.Repo.Name)), p.Draft, p.OpenedAt))]));
    }

    public ValueTask<Result<PullEnding>> Ending(string link, CancellationToken cancellationToken)
    {
        Calls.Add("Ending");
        return GetFailure is { } failure
            ? ValueTask.FromResult<Result<PullEnding>>(failure)
            : ValueTask.FromResult(Locate(link).Map(static p => new PullEnding(p.State, p.EndedAt)));
    }

    public ValueTask<Result<PullView>> Get(string link, CancellationToken cancellationToken)
    {
        Calls.Add("Get");
        if (GetFailure is { } failure)
        {
            return ValueTask.FromResult<Result<PullView>>(failure);
        }

        if (Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries) is [var owner, var name, ..]
            && GetFailuresByRepo.TryGetValue($"{owner}/{name}", out var repoFailure))
        {
            return ValueTask.FromResult<Result<PullView>>(repoFailure);
        }

        if (HeadScript.Count > 0 && Locate(link) is { IsSuccess: true } located)
        {
            located.Value.HeadSha = HeadScript.Dequeue();
        }

        return Done(Locate(link).Map(View));
    }

    private static PullView View(FakePull p) =>
        new(p.Link, p.State, p.HeadSha, p.Mergeable, p.ReviewDecision, p.Checks ?? new PullChecks(p.FailingChecks.Count > 0 ? PullChecksState.Failing : p.ChecksState, p.ChecksSha ?? p.HeadSha, [.. p.FailingChecks], Passed: 0, Pending: 0), p.Labels, p.Base, p.BaseSha, p.Title, p.Author, p.Draft, p.HeadUnknown ? string.Empty : p.Head, p.Body, p.HeadUnknown ? null : (p.HeadRepo ?? (p.Repo.Owner + "/" + p.Repo.Name))) { OpenedAt = p.OpenedAt };

    /// <summary>What a log read says it left out.</summary>
    public int MoreFailures { get; set; }

    /// <summary>Whether a log read says it was cut.</summary>
    public bool CutLog { get; set; }

    /// <inheritdoc />
    public ValueTask<Result<CheckExcerpt>> CheckLog(string link, string check, CancellationToken cancellationToken)
    {
        Calls.Add("CheckLog");
        BeforeCheckLog?.Invoke();
        if (CheckLogFailure is { } failure)
        {
            return ValueTask.FromResult<Result<CheckExcerpt>>(failure);
        }

        return Done(Locate(link).Map(_ => new CheckExcerpt(CheckLogs.TryGetValue(check, out var log) ? log : $"log of {check}", MoreFailures, CutLog)));
    }

    /// <inheritdoc />
    public ValueTask<Result<PullPushOutcome>> Push(PullPush push, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(push);
        Calls.Add("Push");
        Pushes.Add(push);
        return Done(Locate(push.Link).Map(p =>
        {
            if (PushAnswer is { } forced)
            {
                return forced;
            }

            if (p.HeadSha != push.LeaseSha)
            {
                return PullPushOutcome.HeadMoved;
            }

            p.HeadSha = push.Sha;
            return PullPushOutcome.Pushed;
        }));
    }

    /// <summary>Gets the commits of branches, newest first, by branch name.</summary>
    public IDictionary<string, IReadOnlyList<BranchCommitChecks>> BranchChecks { get; } = new Dictionary<string, IReadOnlyList<BranchCommitChecks>>(StringComparer.Ordinal);

    /// <summary>Gets or sets an error that <see cref="RecentChecks"/> answers when set (the branch can't be read).</summary>
    public Error? RecentFailure { get; set; }

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<BranchCommitChecks>>> RecentChecks(string link, string branch, CancellationToken cancellationToken)
    {
        Calls.Add("RecentChecks");
        if (RecentFailure is { } down)
        {
            return Done<IReadOnlyList<BranchCommitChecks>>(down);
        }

        return Done(Locate(link).Map(_ => BranchChecks.TryGetValue(branch, out var commits) ? commits : []));
    }

    /// <summary>Gets or sets how many failed checks a re-run takes.</summary>
    public int RerunTaken { get; set; }

    /// <summary>Gets the failed checks a re-run leaves out.</summary>
    public IList<PullRefusedCheck> RerunLeft { get; } = [];

    /// <summary>Gets or sets what a re-run is refused with; null takes it.</summary>
    public Error? RerunRefusal { get; set; }

    /// <inheritdoc />
    public ValueTask<Result<PullRerun>> RerunChecks(string link, string sha, CancellationToken cancellationToken)
    {
        Calls.Add("RerunChecks");
        Reruns.Add((link, sha));
        return RerunRefusal is { } refusal ? Done<PullRerun>(refusal) : Done(Locate(link).Map(_ => new PullRerun(RerunTaken, [.. RerunLeft])));
    }

    /// <summary>Plays the reviewer: adds an inline thread to the pull request at a link.</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="body">The thread's text.</param>
    /// <returns>The thread's key.</returns>
    public string SeedThread(string link, string body)
    {
        var pull = Locate(link).Value;
        var key = string.Create(CultureInfo.InvariantCulture, $"thread-{pull.Threads.Count + 1}");
        pull.Threads.Add(new PullThread(key, PullCommentKind.Thread, "reviewer", "MEMBER", IsBot: false, Resolved: false, Outdated: false, "src/a.cs", body, [], new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero).AddMinutes(pull.Threads.Count), Line: 12, EditedAt: null, $"{pull.Link}#{key}"));
        return key;
    }

    /// <inheritdoc />
    public async ValueTask<Result<string>> Self(CancellationToken cancellationToken)
    {
        Calls.Add("Self");
        if (BeforeSelf is { } wait)
        {
            await wait(cancellationToken).ConfigureAwait(false);
        }

        return SelfError is { } error ? error : SelfLogin;
    }

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<PullThread>>> Threads(string link, CancellationToken cancellationToken)
    {
        Calls.Add("Threads");
        if (ThreadsFailure is { } threadsFailure)
        {
            return ValueTask.FromResult<Result<IReadOnlyList<PullThread>>>(threadsFailure);
        }

        return Done(Locate(link).Map<IReadOnlyList<PullThread>>(p => [.. p.Threads]));
    }

    /// <summary>Gets or sets an error that <see cref="Merge"/> answers when set.</summary>
    public Error? MergeFailure { get; set; }

    /// <summary>Gets or sets whether the merge behind <see cref="MergeFailure"/> still happens: a lost answer.</summary>
    public bool MergeLandsAnyway { get; set; }

    /// <summary>Gets or sets an error that <see cref="Get"/> answers from the moment <see cref="Merge"/> is called.</summary>
    public Error? GetFailureAfterMerge { get; set; }

    /// <summary>Gets or sets what runs during <see cref="Merge"/> after the call is recorded.</summary>
    public Action? OnMerge { get; set; }

    /// <inheritdoc />
    public ValueTask<Result<PullMergeOutcome>> Merge(PullMerge request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Calls.Add("Merge");
        Merges.Add(request);
        OnMerge?.Invoke();
        GetFailure = GetFailureAfterMerge ?? GetFailure;
        if (MergeFailure is { } failure)
        {
            if (MergeLandsAnyway)
            {
                _ = Locate(request.Link).Map(static p => p.State = PullState.Merged);
            }

            return ValueTask.FromResult<Result<PullMergeOutcome>>(failure);
        }

        return Done(Locate(request.Link).Map(p => Outcome(p, request.ExpectedHead)));
    }

    private PullMergeOutcome Outcome(FakePull p, string expectedHead)
    {
        if (MergeStatus is { } forced)
        {
            if (MergeLandsAnyway)
            {
                p.State = PullState.Merged;
            }

            return new PullMergeOutcome(forced, MergedSha: null, MergeReason ?? "set by the test");
        }

        if (p.State != PullState.Open)
        {
            return new PullMergeOutcome(PullMergeStatus.Blocked, MergedSha: null, "already merged or closed");
        }

        if (p.HeadSha != expectedHead)
        {
            return new PullMergeOutcome(PullMergeStatus.HeadMoved, MergedSha: null, Reason: null);
        }

        p.State = PullState.Merged;
        return new PullMergeOutcome(PullMergeStatus.Merged, new string('m', 40), Reason: null);
    }

    /// <inheritdoc />
    public ValueTask<Result<PullDelivery>> Reply(PullReply request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Calls.Add("Reply");
        Replies.Add(request);
        return Done(Locate(request.Link).Map(_ => Deliver($"reply|{request.Link}|{request.ThreadKey}|{request.Marker}")));
    }

    /// <inheritdoc />
    public ValueTask<Result<PullDelivery>> React(PullReaction request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Calls.Add("React");
        return Done(Locate(request.Link).Map(_ => Deliver($"react|{request.Link}|{request.ThreadKey}|{request.Marker}")));
    }

    /// <inheritdoc />
    public ValueTask<Result<PullPushOutcome>> PushBranch(PullBranchPush push, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(push);
        Calls.Add("PushBranch");
        Pushed.Add(push);
        if (Failure is { } failure)
        {
            return Done<PullPushOutcome>(failure);
        }

        if (Refuse(push.Repo.Host) is { } refused)
        {
            return Done<PullPushOutcome>(refused);
        }

        var key = $"{push.Repo.Host}/{push.Repo.Owner}/{push.Repo.Name}#{push.Branch}";
        var has = _tips.TryGetValue(key, out var tip);
        if (push.LeaseSha is null ? has : tip != push.LeaseSha)
        {
            return Done(Results.Success(PullPushOutcome.HeadMoved));
        }

        if (PushOutcome != PullPushOutcome.Pushed)
        {
            return Done(Results.Success(PushOutcome));
        }

        _tips[key] = push.Sha;
        return Done(Results.Success(PullPushOutcome.Pushed));
    }

    /// <inheritdoc />
    public ValueTask<Result<OpenedPull?>> Find(FindPull query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        Calls.Add("Find");
        if (Failure is { } failure)
        {
            return Done<OpenedPull?>(failure);
        }

        if (Refuse(query.Repo.Host) is { } refused)
        {
            return Done<OpenedPull?>(refused);
        }

        var found = _pulls.FirstOrDefault(p => p.State == PullState.Open && p.Repo == query.Repo && p.Head == query.Head && (query.Marker is null || p.Marker == query.Marker));
        return Done(Results.Success(found is null ? null : new OpenedPull(found.Link, found.Number)));
    }

    /// <inheritdoc />
    public ValueTask<Result<OpenedPull>> Open(OpenPull request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Calls.Add("Open");
        if (Refuse(request.Repo.Host) is { } refused)
        {
            return Done<OpenedPull>(refused);
        }

        Opened.Add(request);
        return Done(Results.Success(Seed(request)));
    }

    /// <inheritdoc />
    public ValueTask<Result<Unit>> Update(string link, string? title, string? body, CancellationToken cancellationToken)
    {
        Calls.Add("Update");
        if (Failure is { } failure)
        {
            return Done<Unit>(failure);
        }

        Updated.Add((link, title, body));
        return Done(Locate(link).Map(p =>
        {
            p.Title = title ?? p.Title;
            p.Body = body ?? p.Body;
            return Unit.Value;
        }));
    }

    /// <inheritdoc />
    public ValueTask<Result<Unit>> Retarget(string link, string newBase, CancellationToken cancellationToken)
    {
        Calls.Add("Retarget");
        return Done(Locate(link).Map(p =>
        {
            p.Base = newBase;
            return Unit.Value;
        }));
    }

    /// <inheritdoc />
    public ValueTask<Result<string>> DefaultBranch(PullRepo repo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repo);
        Calls.Add("DefaultBranch");
        return Done(Refuse(repo.Host) is { } refused ? refused : Results.Success(DefaultBranches.TryGetValue(repo, out var branch) ? branch : "main"));
    }

    /// <inheritdoc />
    public ValueTask<Result<string>> BranchHead(PullRepo repo, string branch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repo);
        Calls.Add("BranchHead");
        if (RecentFailure is { } down)
        {
            return Done<string>(down);
        }

        if (Refuse(repo.Host) is { } refused)
        {
            return Done<string>(refused);
        }

        return BranchChecks.TryGetValue(branch, out var commits) && commits.Count > 0
            ? Done(Results.Success(commits[0].Sha))
            : Done<string>(SindriErrors.ForgeUnavailable.With($"Unknown branch {branch}"));
    }

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<PullDigest>>> Digest(IReadOnlyList<string> links, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(links);
        Calls.Add("Digest");
        if (Failure is { } failure)
        {
            return Done<IReadOnlyList<PullDigest>>(failure);
        }

        var digests = new List<PullDigest>(links.Count);
        foreach (var link in links)
        {
            var located = Locate(link);
            if (located.IsError)
            {
                return Done<IReadOnlyList<PullDigest>>(located.Error);
            }

            var p = located.Value;
            var checks = p.FailingChecks.Count > 0 ? PullChecksState.Failing : PullChecksState.None;
            digests.Add(new PullDigest(p.Link, p.State, p.HeadSha, checks, p.Threads.Count, $"{p.HeadSha}|{p.State}|{checks}|{p.Threads.Count}|{p.Base}"));
        }

        for (var from = 0; from < links.Count; from += IPullRequests.DigestBatchSize)
        {
            DigestSizes.Add(Math.Min(IPullRequests.DigestBatchSize, links.Count - from));
        }

        return Done(Results.Success<IReadOnlyList<PullDigest>>(digests));
    }

    /// <summary>Plays the forge: sets the changed files of the pull request at a link, with each file's text at the head by path.</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="files">The files.</param>
    /// <param name="texts">The text of each file at the head, by path.</param>
    public void SeedFiles(string link, IReadOnlyList<PullFile> files, IReadOnlyDictionary<string, string> texts) =>
        SeedFiles(link, files, texts, baseTexts: null, capReached: false);

    /// <summary>Plays the forge: sets the changed files of the pull request at a link, with their texts at the head and at the base.</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="files">The files.</param>
    /// <param name="texts">The text of each file at the head, by path.</param>
    /// <param name="baseTexts">The text of each file at the base, by the path the file had there; null for none.</param>
    /// <param name="capReached">Whether the pull request has more files than the forge lists.</param>
    public void SeedFiles(string link, IReadOnlyList<PullFile> files, IReadOnlyDictionary<string, string> texts, IReadOnlyDictionary<string, string>? baseTexts, bool capReached)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(texts);
        var pull = Locate(link).Value;
        pull.Files = files;
        pull.FilesCapReached = capReached;
        pull.FileTexts.Clear();
        foreach (var (path, text) in texts)
        {
            pull.FileTexts[path] = text;
        }

        pull.BaseTexts.Clear();
        foreach (var (path, text) in baseTexts ?? new Dictionary<string, string>(StringComparer.Ordinal))
        {
            pull.BaseTexts[path] = text;
        }
    }

    /// <summary>Plays CI: sets the check runs Get reports on the pull request at a link.</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="runs">The runs.</param>
    public void SeedRuns(string link, IReadOnlyList<PullCheckRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var pull = Locate(link).Value;
        var failing = runs.Where(static r => _failingConclusions.Contains(r.Conclusion)).Select(static r => r.Name).ToList();
        var pending = runs.Count(static r => r.Conclusion == "pending");
        var passed = runs.Count(static r => _passingConclusions.Contains(r.Conclusion));
        var state = runs.Count == 0 ? PullChecksState.None
            : failing.Count > 0 ? PullChecksState.Failing
            : pending > 0 ? PullChecksState.Pending
            : PullChecksState.Passing;
        pull.Checks = new PullChecks(state, pull.HeadSha, failing, passed, pending, runs);
    }

    /// <summary>The strict readings Observe returns, by link; a seeded pull with none is not found.</summary>
    public IDictionary<string, Core.Reviews.Readiness.ObservedPull> Observations { get; } = new Dictionary<string, Core.Reviews.Readiness.ObservedPull>(StringComparer.Ordinal);

    /// <inheritdoc />
    public ValueTask<Result<Core.Reviews.Readiness.ObservedPull>> Observe(string link, CancellationToken cancellationToken)
    {
        Calls.Add("Observe");
        return Done(Locate(link).Bind(p => Observations.TryGetValue(link, out var seen)
            ? Results.Success(seen)
            : Results.Failure<Core.Reviews.Readiness.ObservedPull>(SindriErrors.ForgeNotFound.With("no strict reading seeded for " + link))));
    }

    /// <inheritdoc />
    public ValueTask<Result<PullFiles>> Files(string link, CancellationToken cancellationToken)
    {
        Calls.Add("Files");
        if (FilesFailure is { } filesFailure)
        {
            return ValueTask.FromResult<Result<PullFiles>>(filesFailure);
        }

        return Done(Locate(link).Map(p => new PullFiles(p.Files, p.FilesCapReached)));
    }

    /// <inheritdoc />
    public ValueTask<Result<string>> FileText(string link, string path, string sha, CancellationToken cancellationToken)
    {
        Calls.Add("FileText");
        return Done(Locate(link).Bind(p => FileTextOf(p, path, sha)));
    }

    /// <summary>When set, <see cref="SubmitReview"/> refuses with this error before recording any review.</summary>
    public Error? ReviewFailure { get; set; }

    /// <inheritdoc />
    public async ValueTask<Result<PullReviewOutcome>> SubmitReview(PullReview review, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);
        Calls.Add("SubmitReview");
        ReviewsEntered++;
        if (ReviewFailure is { } reviewFailure)
        {
            return reviewFailure;
        }
        // why: the real forge reads and then writes, so what was read before the wait is what the post goes by
        var seen = Locate(review.Link) is { IsSuccess: true } at && at.Value.Reviews.ContainsKey(review.Marker);
        if (ReviewGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return await Done(Locate(review.Link).Map(p =>
        {
            if (seen)
            {
                return PullReviewOutcome.AlreadyDelivered;
            }

            if (p.HeadSha != review.ExpectedHead)
            {
                return PullReviewOutcome.HeadMoved;
            }

            if (review.Comments.Any(c => !InDiff(p, c)))
            {
                return PullReviewOutcome.LineRejected;
            }

            p.Reviews[review.Marker] = review;
            var key = string.Create(CultureInfo.InvariantCulture, $"review-{p.Reviews.Count}");
            p.Threads.Add(new PullThread(key, PullCommentKind.Review, "sindri", "MEMBER", IsBot: false, Resolved: false, Outdated: false, Path: null, review.Body, [review.Marker], new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero).AddMinutes(p.Threads.Count), Line: null, EditedAt: null, $"{p.Link}#{key}"));
            return PullReviewOutcome.Posted;
        }).Bind(outcome => ReviewAnswerLost is { } lost && outcome == PullReviewOutcome.Posted ? (Result<PullReviewOutcome>)lost : outcome)).ConfigureAwait(false);
    }

    // why: the same sets the forge's check summary uses (GitHubForge.Summarise); Sindri's testing project can't reference the forge package, so they are repeated here.
    private static readonly string[] _failingConclusions = ["failure", "timed_out", "cancelled", "action_required", "startup_failure"];

    private static readonly string[] _passingConclusions = ["success", "neutral", "skipped"];

    private static readonly Regex _hunk = new(@"^@@ -\d+(?:,\d+)? \+(?<start>\d+)(?:,(?<count>\d+))? @@", RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // why: the head's text is under the file's path; the base's text is under the path the file had before a rename. Any other sha reads as the head, like the world.
    private static Result<string> FileTextOf(FakePull pull, string path, string sha)
    {
        var atBase = sha == pull.BaseSha && sha != pull.HeadSha;
        if (atBase)
        {
            var file = pull.Files.FirstOrDefault(f => (f.PreviousPath ?? f.Path) == path);
            return file is not null && pull.BaseTexts.TryGetValue(path, out var baseText)
                ? baseText
                : SindriErrors.ForgeNotFound.With($"no text for '{path}' at {sha}");
        }

        return pull.FileTexts.TryGetValue(path, out var text)
            ? text
            : SindriErrors.ForgeNotFound.With($"no text for '{path}' at {sha}");
    }

    // why: a line comment lands only on a new-side line a hunk of the file's patch covers: "@@ -a,b +c,d @@" covers c..c+d-1 (d missing is 1); a file with no patch takes none.
    private static bool InDiff(FakePull pull, PullReviewComment comment)
    {
        var patch = pull.Files.FirstOrDefault(f => f.Path == comment.Path)?.Patch;
        if (patch is null)
        {
            return false;
        }

        foreach (Match hunk in _hunk.Matches(patch))
        {
            var start = int.Parse(hunk.Groups["start"].Value, CultureInfo.InvariantCulture);
            var count = hunk.Groups["count"].Success ? int.Parse(hunk.Groups["count"].Value, CultureInfo.InvariantCulture) : 1;
            if (comment.Line >= start && comment.Line < start + count)
            {
                return true;
            }
        }

        return false;
    }

    private PullDelivery Deliver(string key) => _delivered.Add(key) ? PullDelivery.Delivered : PullDelivery.AlreadyDelivered;

    private static ValueTask<Result<T>> Done<T>(Result<T> result) => ValueTask.FromResult(result);

    private Error? Refuse(string host) =>
        _hosts.Contains(host) ? null : SindriErrors.ForgeRefused.With($"host '{host}' is not in the forge hosts");

    private Result<FakePull> Locate(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri))
        {
            return SindriErrors.ForgeRefused.With("link: not an absolute URL");
        }

        if (Refuse(uri.IdnHost) is { } refused)
        {
            return refused;
        }

        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts is not [var owner, var name, "pull", var number] || !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            return SindriErrors.ForgeRefused.With("path: expected owner/repo/pull/number");
        }

        var repo = new PullRepo(uri.IdnHost, owner, name);
        return _pulls.FirstOrDefault(p => p.Repo == repo && p.Number == n) is { } pull
            ? pull
            : SindriErrors.ForgeNotFound.With(string.Create(global::System.Globalization.CultureInfo.InvariantCulture, $"no pull request {owner}/{name}#{n}"));
    }
}
