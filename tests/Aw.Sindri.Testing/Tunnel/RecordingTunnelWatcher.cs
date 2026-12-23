using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Testing.Tunnel;

/// <summary>Keeps every change a keeper reports, oldest first.</summary>
public sealed class RecordingTunnelWatcher : ITunnelWatcher
{
    private readonly Lock _gate = new();
    private readonly List<TunnelStatus> _told = [];

    /// <summary>Gets the changes so far.</summary>
    public IReadOnlyList<TunnelStatus> Told
    {
        get
        {
            lock (_gate)
            {
                return [.. _told];
            }
        }
    }

    /// <summary>Gets the phases so far.</summary>
    public IReadOnlyList<TunnelPhase> Phases => [.. Told.Select(static t => t.Phase)];

    /// <inheritdoc />
    public ValueTask Tell(TunnelStatus status, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _told.Add(status);
        }

        return ValueTask.CompletedTask;
    }
}
