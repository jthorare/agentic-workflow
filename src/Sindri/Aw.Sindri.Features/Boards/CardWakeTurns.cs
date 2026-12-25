using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the delivery remembers between its passes, for one process.</summary>
internal sealed class CardWakeTurns
{
    private static readonly TimeSpan _after = TimeSpan.FromSeconds(30);

    private readonly Dictionary<LaunchId, DateTimeOffset> _sent = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _refused = [];

    // why: the turn-ended mark stays until the prompt hook runs, so one mark takes one message
    internal bool Due(LaunchId launch, DateTimeOffset turn, DateTimeOffset now) =>
        !(_sent.TryGetValue(launch, out var used) && used == turn) && !(_refused.TryGetValue(launch, out var at) && now - at < _after);

    internal void Sent(LaunchId launch, DateTimeOffset turn) => _sent[launch] = turn;

    internal void Refused(LaunchId launch, DateTimeOffset now) => _refused[launch] = now;
}
