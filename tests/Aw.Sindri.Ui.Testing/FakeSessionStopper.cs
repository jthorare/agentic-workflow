using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The in-memory stop route: records provider/id, and refuses with a long sentence when the test says so.</summary>
internal sealed class FakeSessionStopper : ISessionStopper
{
    /// <summary>What a refused stop says.</summary>
    public const string Refusal = "Its terminal could not be ended: the tmux server did not answer in the time it has, and one process of the agent still runs (fix: end it in its own terminal)";

    private readonly List<string> _stopped = [];

    /// <summary>Sessions stopped, provider/id, in order.</summary>
    public IReadOnlyList<string> Stopped => _stopped;

    /// <summary>When true, every stop is refused.</summary>
    public bool Refuse { get; set; }

    public Task<SessionStopAnswer> Stop(Uri api, string provider, string id, CancellationToken cancellationToken)
    {
        if (Refuse)
        {
            return Task.FromResult(SessionStopAnswer.Failed(Refusal));
        }

        _stopped.Add(provider + "/" + id);
        return Task.FromResult(new SessionStopAnswer(Stopped: true));
    }

    public Task<SessionCommandsView?> Commands(Uri api, string provider, string id, CancellationToken cancellationToken) =>
        Task.FromResult<SessionCommandsView?>(new SessionCommandsView([], More: 0));
}
