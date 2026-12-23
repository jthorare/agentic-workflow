using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Testing;

/// <summary>Deterministic bytes for <see cref="IRemoteEntropy"/>: each call answers the next counter value repeated, so two calls never match and a test can predict them.</summary>
public sealed class SequentialRemoteEntropy : IRemoteEntropy
{
    private int _next;

    /// <inheritdoc/>
    public byte[] Bytes(int count)
    {
        var value = (byte)Interlocked.Increment(ref _next);
        var bytes = new byte[count];
        Array.Fill(bytes, value);
        return bytes;
    }
}
