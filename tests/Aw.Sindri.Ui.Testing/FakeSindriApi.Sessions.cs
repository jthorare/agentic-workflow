using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The session reads of the fake (collector spec CA-1, CA-2): each answers the API's goldens (<see cref="SessionAnswers"/>), the same text the handler serves.</summary>
internal sealed partial class FakeSindriApi
{
    /// <summary>When set, both session reads answer this instead of the golden (a 503 problem, an odd body).</summary>
    public RouteAnswer? SessionAnswer { get; set; }

    /// <summary>What GET /sessions answers.</summary>
    /// <returns>The answer.</returns>
    internal RouteAnswer SessionListAnswer() => SessionAnswer ?? SessionAnswers.List();

    /// <summary>What GET /sessions/{provider}/{id} answers.</summary>
    /// <param name="provider">The provider.</param>
    /// <param name="id">The session id.</param>
    /// <returns>The answer.</returns>
    internal RouteAnswer SessionOneAnswer(string provider, string id) => SessionOneBody?.Invoke(provider, id) ?? SessionAnswer ?? SessionAnswers.One(provider, id);

    /// <summary>When set, answers a one-session read before the shared answer does; return null to fall through.</summary>
    public Func<string, string, RouteAnswer?>? SessionOneBody { get; set; }

    private int _sessionsCalls;
    private int _sessionCalls;

    /// <summary>How many times the session list was read.</summary>
    public int SessionsCalls => Volatile.Read(ref _sessionsCalls);

    /// <summary>How many times one session was read.</summary>
    public int SessionCalls => Volatile.Read(ref _sessionCalls);

    /// <summary>The query of the latest list read; null before the first.</summary>
    public SessionQuery? LastSessionsQuery { get; private set; }

    /// <summary>The ref (provider/id) of the latest one-session read; null before the first.</summary>
    public string? LastSessionRef { get; private set; }

    /// <summary>When set, the list read waits on it before answering (the page shows its reading state meanwhile).</summary>
    public TaskCompletionSource? SessionsGate { get; set; }

    /// <summary>The latest list read, done when it has answered.</summary>
    public Task LastSessionsRead { get; private set; } = Task.CompletedTask;

    public Task<Result<SessionList>> Sessions(Uri api, SessionQuery query, CancellationToken cancellationToken)
    {
        var read = ReadSessions(api, query, cancellationToken);
        LastSessionsRead = read;
        return read;
    }

    private async Task<Result<SessionList>> ReadSessions(Uri api, SessionQuery query, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _sessionsCalls);
        LastSessionsQuery = query;
        await WaitFor(SessionsGate, cancellationToken).ConfigureAwait(false);
        return Answer<SessionList>(api, SessionRoutes.List(query), SessionListAnswer());
    }

    public Task<Result<SessionView>> Session(Uri api, string provider, string id, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _sessionCalls);
        LastSessionRef = provider + "/" + id;
        return Task.FromResult(Answer<SessionView>(api, SessionRoutes.One(provider, id), SessionOneAnswer(provider, id)));
    }

    private readonly List<string> _removedSessionWorktrees = [];

    /// <summary>When set, RemoveSessionWorktree answers this refusal.</summary>
    public Error? RemoveSessionWorktreeError { get; set; }

    /// <summary>When set, RemoveSessionWorktree records its call and then waits for it.</summary>
    public TaskCompletionSource? RemoveSessionWorktreeGate { get; set; }

    /// <summary>Every act id RemoveSessionWorktree was asked for, in order.</summary>
    public IReadOnlyList<string> RemovedSessionWorktrees { get { lock (_gate) { return [.. _removedSessionWorktrees]; } } }

    public async Task<Result<RemovedSessionWorktree>> RemoveSessionWorktree(Uri api, string actId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _removedSessionWorktrees.Add(actId);
        }

        await WaitFor(RemoveSessionWorktreeGate, cancellationToken).ConfigureAwait(false);
        return RemoveSessionWorktreeError is { } refused ? refused
            : NotReceived<RemovedSessionWorktree>(api) is { } unanswered ? unanswered
            : new RemovedSessionWorktree(actId, "/work/wt/" + actId);
    }

    private readonly List<string> _endedMessageCalls = [];

    /// <summary>What GET /sessions/{provider}/{id}/last-message answers.</summary>
    public RouteAnswer EndedMessageAnswer { get; set; } = RouteAnswer.Api("sessions-id-last-message", "missing");

    /// <summary>Every read of an ended session's last message, in order, as provider/id.</summary>
    public IReadOnlyList<string> EndedMessageCalls { get { lock (_gate) { return [.. _endedMessageCalls]; } } }

    public Task<Result<StepMessageView>> EndedSessionMessage(Uri api, string provider, string id, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _endedMessageCalls.Add(provider + "/" + id);
        }

        return Task.FromResult(Answer<StepMessageView>(api, SessionRoutes.LastMessage(provider, id), EndedMessageAnswer));
    }
}
