namespace Aw.Sindri.Core.Remote;

/// <summary>How many wrong pair codes the remote port turned away past its limit since Sindri started. They write nothing to the ledger, so this count in memory is the owner's only sign that something keeps guessing.</summary>
public sealed class RemoteWrongCodes
{
    private int _refused;

    /// <summary>Gets the count since Sindri started.</summary>
    public int Refused => Volatile.Read(ref _refused);

    /// <summary>Counts one more.</summary>
    public void Add() => Interlocked.Increment(ref _refused);
}
