using System.Collections.Concurrent;
using System.Security.Cryptography;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Testing;

/// <summary>Gives each computer its own deterministic key, so a test can put that key's line in a computer's 'authorized_keys'.</summary>
public sealed class FakeLinkKeys : ILinkKeys
{
    private readonly ConcurrentDictionary<ComputerId, FakeKeySigner> _keys = new();

    /// <summary>Gets or sets a value indicating whether every key is refused, as a phone's keychain can.</summary>
    public bool Refuses { get; set; }

    /// <summary>Gets or sets what happens as a key is asked for, so a test can act while a dial reads it.</summary>
    public Action? Reading { get; set; }

    /// <summary>Gets the key of a computer.</summary>
    /// <param name="computer">The computer.</param>
    /// <returns>The key.</returns>
    public FakeKeySigner Of(ComputerId computer) => _keys.GetOrAdd(computer, static id => new FakeKeySigner(id.Value));

    /// <inheritdoc />
    public ValueTask<IKeySigner> KeyFor(ComputerId computer, CancellationToken cancellationToken)
    {
        Reading?.Invoke();
        return Refuses
            ? ValueTask.FromException<IKeySigner>(new CryptographicException("the phone couldn't read its key"))
            : ValueTask.FromResult<IKeySigner>(Of(computer));
    }
}
