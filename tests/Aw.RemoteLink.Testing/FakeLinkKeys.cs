using System.Collections.Concurrent;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Testing;

/// <summary>Gives each computer its own deterministic key, so a test can put that key's line in a computer's <c>authorized_keys</c>.</summary>
public sealed class FakeLinkKeys : ILinkKeys
{
    private readonly ConcurrentDictionary<ComputerId, FakeKeySigner> _keys = new();

    /// <summary>Gets the key of a computer.</summary>
    /// <param name="computer">The computer.</param>
    /// <returns>The key.</returns>
    public FakeKeySigner Of(ComputerId computer) => _keys.GetOrAdd(computer, static id => new FakeKeySigner(id.Value));

    /// <inheritdoc />
    public ValueTask<IKeySigner> KeyFor(ComputerId computer, CancellationToken cancellationToken) => ValueTask.FromResult<IKeySigner>(Of(computer));
}
