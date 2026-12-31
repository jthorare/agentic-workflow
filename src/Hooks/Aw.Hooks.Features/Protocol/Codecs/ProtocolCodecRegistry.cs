using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>Resolves the protocol codec for a given <see cref="ProviderKind"/>.</summary>
public sealed class ProtocolCodecRegistry
{
    private readonly Dictionary<ProviderKind, IHookProtocolCodec> _codecs;

    /// <summary>Creates a registry from registered provider codecs.</summary>
    /// <param name="codecs">The registered codecs.</param>
    public ProtocolCodecRegistry(IEnumerable<IHookProtocolCodec> codecs)
    {
        ArgumentNullException.ThrowIfNull(codecs);
        _codecs = codecs.ToDictionary(static c => c.Provider);
    }

    /// <summary>Returns the codec for <paramref name="provider"/>.</summary>
    /// <param name="provider">The host provider.</param>
    /// <returns>The matching codec.</returns>
    public IHookProtocolCodec Get(ProviderKind provider) => _codecs[provider];
}
