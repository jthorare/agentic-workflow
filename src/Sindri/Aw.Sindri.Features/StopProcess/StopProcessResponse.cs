namespace Aw.Sindri.Features.StopProcess;

/// <summary>What was released.</summary>
/// <param name="Pid">The stopped process.</param>
/// <param name="Epoch">The released epoch (0 when it held none).</param>
/// <param name="Sequence">The 'process.stopped' event's ledger sequence, or null when nothing was recorded: it held no lease, or its writes were paused.</param>
public sealed record StopProcessResponse(int Pid, long Epoch, long? Sequence)
{
    /// <summary>After a stop that ends every agent session: the launches whose session is still there. Null when none is left, or when the stop ends only some.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? AgentsLeft { get; init; }

    /// <summary>After a stop that ends every agent session: the launches whose session the host could not be asked about, so nobody knows whether they ended. Null when there is none.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? AgentsUnchecked { get; init; }

    /// <summary>True when ending the sessions ran out of its 20 seconds or failed, so nobody knows whether one is left.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool AgentsUnconfirmed { get; init; }
}
