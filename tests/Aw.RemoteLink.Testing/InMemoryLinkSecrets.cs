using System.Collections.Concurrent;
using System.Security.Cryptography;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Testing;

/// <summary>The phone's store in memory, with a log of everything written so a test can look for a secret that must not be there.</summary>
/// <param name="gate">Holds a write at <see cref="FakeStep.Save"/>.</param>
public sealed class InMemoryLinkSecrets(FakeStepGate gate) : ILinkSecrets
{
    private readonly ConcurrentDictionary<ComputerId, StoredLink> _stored = new();
    private readonly ConcurrentQueue<string> _writes = new();

    /// <summary>Gets or sets a value indicating whether the store refuses every call, as a phone's keychain can.</summary>
    public bool Refuses { get; set; }

    /// <summary>Gets or sets what happens as an entry is read, so a test can act while a dial reads it.</summary>
    public Action? Reading { get; set; }

    /// <summary>Gets what every write put in the store, as text.</summary>
    public IReadOnlyCollection<string> Writes => [.. _writes];

    /// <inheritdoc />
    public ValueTask<StoredLink> Load(ComputerId computer, CancellationToken cancellationToken)
    {
        Reading?.Invoke();
        return Refuses
            ? ValueTask.FromException<StoredLink>(new CryptographicException("the keychain entry wasn't read"))
            : ValueTask.FromResult(_stored.TryGetValue(computer, out var stored) ? stored : StoredLink.Empty);
    }

    /// <inheritdoc />
    public async ValueTask Save(ComputerId computer, StoredLink stored, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stored);
        await gate.Pass(FakeStep.Save, cancellationToken).ConfigureAwait(false);
        _stored[computer] = stored;
        _writes.Enqueue($"{computer}: pin={stored.Pin?.Sha256} credential={stored.Credential?.Value} paired={stored.Paired}");
    }

    /// <inheritdoc />
    public ValueTask Remove(ComputerId computer, CancellationToken cancellationToken)
    {
        if (Refuses)
        {
            return ValueTask.FromException(new CryptographicException("the keychain entry wasn't removed"));
        }

        _ = _stored.TryRemove(computer, out _);
        return ValueTask.CompletedTask;
    }
}
