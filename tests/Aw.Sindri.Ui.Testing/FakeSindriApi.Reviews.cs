using Aw.Kernel;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The review calls of the fake (review page spec §6): each answers the API's goldens, the same text the handler serves.</summary>
internal sealed partial class FakeSindriApi
{
    private int _reviewsCalls;
    private readonly List<Uri> _reviewsUrls = [];

    /// <summary>GET /sindri/reviews's answer: the "some" golden by default.</summary>
    public RouteAnswer ReviewsAnswer { get; set; } = RouteAnswer.Api("reviews", "some");

    /// <summary>How many times the Reviews list was read.</summary>
    public int ReviewsCalls => Volatile.Read(ref _reviewsCalls);

    /// <summary>The API base URLs passed to GET /sindri/reviews, in call order.</summary>
    public IReadOnlyList<Uri> ReviewsUrls { get { lock (_gate) { return [.. _reviewsUrls]; } } }

    /// <summary>When set, the Reviews list read waits for it: the page stays loading until the test completes it.</summary>
    public TaskCompletionSource? ReviewsGate { get; set; }

    private readonly List<ReviewLoginSave> _loginSaves = [];
    private int _libraryCalls;

    /// <summary>POST /sindri/reviews/login's answer: the "saved" golden by default.</summary>
    public RouteAnswer ReviewLoginAnswer { get; set; } = RouteAnswer.Api("reviews-login", "saved");

    /// <summary>GET /sindri/library's answer: the "ok" golden by default.</summary>
    public RouteAnswer LibraryAnswer { get; set; } = RouteAnswer.Api("library", "ok");

    /// <summary>The logins the page asked to save, in order.</summary>
    public IReadOnlyList<ReviewLoginSave> ReviewLoginSaves { get { lock (_gate) { return [.. _loginSaves]; } } }

    /// <summary>How many times the library was read.</summary>
    public int LibraryCalls => Volatile.Read(ref _libraryCalls);

    public Task<Result<ReviewLoginSaved>> SaveReviewLogin(Uri api, ReviewLoginSave save, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _loginSaves.Add(save);
        }

        return Task.FromResult(Answer<ReviewLoginSaved>(api, ReviewRoutes.Login, ReviewLoginAnswer));
    }

    private readonly List<string> _readPulls = [];

    /// <summary>POST /sindri/reviews/repos's answer: the "added" golden by default.</summary>
    public RouteAnswer ReadPullsAnswer { get; set; } = RouteAnswer.Api("reviews-repos", "added");

    /// <summary>The repos the board and Reviews asked to read, in order.</summary>
    public IReadOnlyList<string> ReadPullsRepos { get { lock (_gate) { return [.. _readPulls]; } } }

    public Task<Result<ReadPullsSaved>> ReadPulls(Uri api, ReadPullsSend send, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _readPulls.Add(send.Repo);
        }

        return Task.FromResult(Answer<ReadPullsSaved>(api, ReviewRoutes.Repos, ReadPullsAnswer));
    }

    private readonly Queue<TaskCompletionSource> _libraryGates = new();

    /// <summary>Makes the next library read wait for <paramref name="gate"/> (one gate per read, in call order); the read answers what <see cref="LibraryAnswer"/> was when it started.</summary>
    /// <param name="gate">What the read waits for.</param>
    public void GateNextLibraryRead(TaskCompletionSource gate)
    {
        lock (_gate)
        {
            _libraryGates.Enqueue(gate);
        }
    }

    public async Task<Result<LibraryView>> Library(Uri api, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _libraryCalls);
        var answer = LibraryAnswer;
        TaskCompletionSource? gate;
        lock (_gate)
        {
            _ = _libraryGates.TryDequeue(out gate);
        }

        if (gate is not null)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return Answer<LibraryView>(api, ReviewRoutes.Library, answer);
    }

    public async Task<Result<ReviewList>> Reviews(Uri api, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _reviewsCalls);
        lock (_gate)
        {
            _reviewsUrls.Add(api);
        }

        if (ReviewsGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return Answer<ReviewList>(api, ReviewRoutes.List, ReviewsAnswer);
    }

    private readonly List<LibraryRootAdd> _rootAdds = [];
    private readonly List<(string Name, bool Approve)> _rootRemoves = [];
    private readonly List<LibraryAwSwitch> _awSwitches = [];

    /// <summary>The answer of the three Library writes (add a root, remove one, turn aw on or off): the "added" golden by default.</summary>
    public RouteAnswer LibraryRootAnswer { get; set; } = RouteAnswer.Api("library-roots", "added");

    /// <summary>When set, a Library write waits for it: the section stays on Sending until the test completes it.</summary>
    public TaskCompletionSource? LibraryRootGate { get; set; }

    /// <summary>The roots the section asked to add, in order.</summary>
    public IReadOnlyList<LibraryRootAdd> LibraryRootAdds { get { lock (_gate) { return [.. _rootAdds]; } } }

    /// <summary>The vaults the section asked to remove (name and approve flag), in order.</summary>
    public IReadOnlyList<(string Name, bool Approve)> LibraryRootRemoves { get { lock (_gate) { return [.. _rootRemoves]; } } }

    /// <summary>The aw on/off switches the section asked for, in order.</summary>
    public IReadOnlyList<LibraryAwSwitch> LibraryAwSwitches { get { lock (_gate) { return [.. _awSwitches]; } } }

    public async Task<Result<LibraryRootChanged>> AddLibraryRoot(Uri api, LibraryRootAdd add, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _rootAdds.Add(add);
        }

        return await LibraryWrite(api, ReviewRoutes.LibraryRoots, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LibraryRootChanged>> RemoveLibraryRoot(Uri api, string name, bool approve, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _rootRemoves.Add((name, approve));
        }

        return await LibraryWrite(api, ReviewRoutes.LibraryRoot(name, approve), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LibraryRootChanged>> SetLibraryAw(Uri api, LibraryAwSwitch change, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _awSwitches.Add(change);
        }

        return await LibraryWrite(api, ReviewRoutes.LibraryAw, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<LibraryRootChanged>> LibraryWrite(Uri api, string route, CancellationToken cancellationToken)
    {
        if (LibraryRootGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return Answer<LibraryRootChanged>(api, route, LibraryRootAnswer);
    }

    private readonly List<(string Repo, int Number)> _pageReads = [];
    private readonly List<ReviewFixSend> _fixSends = [];

    /// <summary>GET /sindri/reviews/{owner}/{repo}/{number}'s answer: the "full" golden by default.</summary>
    public RouteAnswer ReviewPageAnswer { get; set; } = RouteAnswer.Api("reviews-pr", "full");

    /// <summary>When set, the page read waits for it: the page stays loading until the test completes it.</summary>
    public TaskCompletionSource? ReviewPageGate { get; set; }

    /// <summary>The PRs whose page was read, in order.</summary>
    public IReadOnlyList<(string Repo, int Number)> ReviewPageReads { get { lock (_gate) { return [.. _pageReads]; } } }

    /// <summary>POST .../fix's answer: a ReviewFixSent body; the babysitter took it by default.</summary>
    public RouteAnswer ReviewFixAnswer { get; set; } = new(System.Net.HttpStatusCode.OK, ReviewFixBodies.Babysitter);

    /// <summary>When set, the fix send waits for it: the sheet stays on Sending until the test completes it.</summary>
    public TaskCompletionSource? ReviewFixGate { get; set; }

    /// <summary>The fix tasks the page asked to send, in order.</summary>
    public IReadOnlyList<ReviewFixSend> ReviewFixSends { get { lock (_gate) { return [.. _fixSends]; } } }

    /// <summary>What a read that asks for the cached page answers; null answers <see cref="ReviewPageAnswer"/>, as with nothing cached.</summary>
    public RouteAnswer? ReviewPageCachedAnswer { get; set; }

    /// <summary>When set, a read that does not ask for the cached page waits for it.</summary>
    public TaskCompletionSource? ReviewPageFreshGate { get; set; }

    /// <summary>Per page read, in order: true when it asked for the cached page.</summary>
    public IReadOnlyList<bool> ReviewPageAsks { get { lock (_gate) { return [.. _pageAsks]; } } }

    private readonly List<bool> _pageAsks = [];

    public async Task<Result<ReviewPage>> ReadReviewPage(Uri api, string repo, int number, bool cached, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _pageReads.Add((repo, number));
            _pageAsks.Add(cached);
        }

        if (ReviewPageGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!cached && ReviewPageFreshGate is { } fresh)
        {
            await fresh.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return Answer<ReviewPage>(api, ReviewRoutes.Page(repo, number), cached ? ReviewPageCachedAnswer ?? ReviewPageAnswer : ReviewPageAnswer);
    }

    private readonly List<ReviewFindingSend> _findingSends = [];

    /// <summary>Every finding posted, in order.</summary>
    public IReadOnlyList<ReviewFindingSend> FindingSends
    {
        get
        {
            lock (_gate)
            {
                return [.. _findingSends];
            }
        }
    }

    /// <summary>While set, a post waits for it.</summary>
    public TaskCompletionSource? ReviewFindingGate { get; set; }

    /// <summary>What a post answers.</summary>
    public RouteAnswer ReviewFindingAnswer { get; set; } = new(System.Net.HttpStatusCode.OK, """{"already":false}""");

    /// <summary>The "run failed checks again" presses, in order.</summary>
    public IReadOnlyList<ReviewRerunSend> RerunSends
    {
        get
        {
            lock (_gate)
            {
                return [.. _rerunSends];
            }
        }
    }

    private readonly List<ReviewRerunSend> _rerunSends = [];

    public RouteAnswer ReviewRerunAnswer { get; set; } = new(System.Net.HttpStatusCode.OK, """{"rerun":1}""");

    public Task<Result<ReviewRerunSent>> RerunReviewChecks(Uri api, string repo, int number, ReviewRerunSend send, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _rerunSends.Add(send);
        }

        return Task.FromResult(Answer<ReviewRerunSent>(api, ReviewRoutes.RerunChecks(repo, number), ReviewRerunAnswer));
    }

    public async Task<Result<ReviewFindingPosted>> PostReviewFinding(Uri api, string repo, int number, ReviewFindingSend send, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _findingSends.Add(send);
        }

        if (ReviewFindingGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return Answer<ReviewFindingPosted>(api, ReviewRoutes.Comment(repo, number), ReviewFindingAnswer);
    }

    private readonly List<(string Repo, int Number, SubmitPullReviewSend Send)> _reviewSubmits = [];

    /// <summary>Every pull request review submitted, in order.</summary>
    public IReadOnlyList<(string Repo, int Number, SubmitPullReviewSend Send)> ReviewSubmits
    {
        get
        {
            lock (_gate)
            {
                return [.. _reviewSubmits];
            }
        }
    }

    /// <summary>What SubmitPullReview answers.</summary>
    public RouteAnswer SubmitPullReviewAnswer { get; set; } = new(System.Net.HttpStatusCode.OK, """{"already":false}""");

    public Task<Result<SubmitPullReviewResult>> SubmitPullReview(Uri api, string repo, int number, SubmitPullReviewSend send, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _reviewSubmits.Add((repo, number, send));
        }

        return Task.FromResult(Answer<SubmitPullReviewResult>(api, ReviewRoutes.Submit(repo, number), SubmitPullReviewAnswer));
    }

    public async Task<Result<ReviewFixSent>> SendReviewFix(Uri api, string repo, int number, ReviewFixSend send, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _fixSends.Add(send);
        }

        if (ReviewFixGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return Answer<ReviewFixSent>(api, ReviewRoutes.Fix(repo, number), ReviewFixAnswer);
    }
}
