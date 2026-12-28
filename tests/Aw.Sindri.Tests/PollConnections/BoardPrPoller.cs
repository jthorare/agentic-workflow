using Aw.Kernel;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.Polling;

namespace Aw.Sindri.Tests.PollConnections;

/// <summary>A GitHub poller that returns the scripted events of a kind and moves the cursor to "next".</summary>
internal sealed class BoardPrPoller : IEventPoller
{
    public string Preset => "github";

    public Dictionary<EventKind, IReadOnlyList<PolledEvent>> Events { get; } = [];

    public List<EventKind> Polled { get; } = [];

    public ValueTask<IReadOnlyList<string>> Repos(Connection connection, CancellationToken cancellationToken) =>
        ValueTask.FromResult<IReadOnlyList<string>>(["acme/web", "acme/other"]);

    public ValueTask<Result<PollResult>> Poll(Connection connection, EventKind kind, string? cursor, CancellationToken cancellationToken)
    {
        Polled.Add(kind);
        return ValueTask.FromResult<Result<PollResult>>(new PollResult(Events.GetValueOrDefault(kind) ?? [], "next", RateLimited: false, RetryAfter: null));
    }
}
