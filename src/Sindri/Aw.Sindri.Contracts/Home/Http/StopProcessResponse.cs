namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>What was released.</summary>
/// <param name="Pid">The stopped process.</param>
/// <param name="Epoch">The released epoch (0 when it held none).</param>
/// <param name="Sequence">The 'process.stopped' event's ledger sequence, or null when nothing was recorded: it held no lease, or its writes were paused.</param>
public sealed record StopProcessResponse(int Pid, long Epoch, long? Sequence)
{
    public IReadOnlyList<string>? AgentsLeft { get; init; }
    public IReadOnlyList<string>? AgentsUnchecked { get; init; }
    public bool AgentsUnconfirmed { get; init; }
}
