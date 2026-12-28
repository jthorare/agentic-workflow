using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The in-memory session control: which sessions were stopped or interrupted, in order, and a refusal when the test says so.</summary>
internal sealed class FakeSessionControl : ISessionControl
{
    private readonly List<string> _stopped = [];
    private readonly List<string> _interrupted = [];

    /// <summary>Refs stopped, in order.</summary>
    public IReadOnlyList<string> Stopped => _stopped;

    /// <summary>Refs interrupted, in order.</summary>
    public IReadOnlyList<string> Interrupted => _interrupted;

    /// <summary>When true, every call answers false.</summary>
    public bool Refuse { get; set; }

    /// <summary>What the agents still run; null when Sindri doesn't say.</summary>
    public SessionCommandsView? Running { get; set; } = new([], More: 0);

    /// <summary>When set, a stop waits for it.</summary>
    public Task? Hold { get; set; }

    /// <summary>When true, a stop finds the agent gone.</summary>
    public bool Gone { get; set; }

    public async Task<SessionStopAnswer> Stop(string sessionRef, CancellationToken cancellationToken)
    {
        if (Hold is { } hold)
        {
            await hold.WaitAsync(cancellationToken);
        }

        if (Refuse)
        {
            return SessionStopAnswer.Failed(string.Empty);
        }

        _stopped.Add(sessionRef);
        return new SessionStopAnswer(Stopped: true, Gone);
    }

    public Task<SessionCommandsView?> Commands(string sessionRef, CancellationToken cancellationToken) => Task.FromResult(Running);

    public Task<bool> Interrupt(string sessionRef, CancellationToken cancellationToken)
    {
        if (!Refuse)
        {
            _interrupted.Add(sessionRef);
        }

        return Task.FromResult(!Refuse);
    }
}
