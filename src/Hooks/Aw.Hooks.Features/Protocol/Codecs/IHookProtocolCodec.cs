using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>Translates between a host provider's native hook wire protocol and the canonical <see cref="HookEnvelope"/>.</summary>
public interface IHookProtocolCodec
{
    /// <summary>The provider handled by this codec.</summary>
    public ProviderKind Provider { get; }

    /// <summary>Decodes raw host stdin JSON into a canonical <see cref="HookEnvelope"/>.</summary>
    /// <param name="rawInput">Raw stdin text.</param>
    /// <param name="options">Invocation options.</param>
    /// <returns>The decoded envelope.</returns>
    public HookEnvelope Decode(string rawInput, HookExecutionOptions options);

    /// <summary>Encodes a normalized <see cref="HookDecision"/> into the provider's stdout, stderr, and exit code.</summary>
    /// <param name="envelope">The decoded envelope.</param>
    /// <param name="decision">The hook decision.</param>
    /// <param name="hookLabel">Hook or script basename for default deny messages.</param>
    /// <returns>Provider-formatted output.</returns>
    public EncodedHookOutput Encode(HookEnvelope envelope, HookDecision decision, string? hookLabel);

    /// <summary>Produces the provider's safe fail-open output when execution cannot continue.</summary>
    /// <param name="eventKind">Parsed event kind, if known.</param>
    /// <param name="rawEventName">Raw provider event name, if known.</param>
    /// <returns>Safe allow output with exit code 0.</returns>
    public EncodedHookOutput EncodeFailOpen(HookEventKind? eventKind, string? rawEventName);
}
