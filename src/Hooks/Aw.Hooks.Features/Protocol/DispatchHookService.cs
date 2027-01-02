using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol.Codecs;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Hooks.Features.Protocol;

/// <summary>
/// Handles 'aw-hook &lt;event&gt; --provider &lt;p&gt;': decodes host stdin via the provider codec,
/// executes all enabled handlers inside fault-isolated boundaries, records costs, and encodes provider output.
/// </summary>
public sealed class DispatchHookService : IService<DispatchHookRequest, EncodedHookOutput>
{
    private readonly ProtocolCodecRegistry _codecs;
    private readonly FailOpenPolicy _policy;
    private readonly IEnumerable<IHookHandler> _handlers;
    private readonly IHookFilesystem _files;
    private readonly HookObservability _observability;

    /// <summary>Creates the dispatch service.</summary>
    /// <param name="codecs">Provider codec registry.</param>
    /// <param name="policy">Per-handler fault-isolation policy.</param>
    /// <param name="handlers">Registered in-process handlers.</param>
    /// <param name="files">Filesystem port for raw payload capture.</param>
    /// <param name="observability">Fail-open, cost, and clock facade.</param>
    internal DispatchHookService(
        ProtocolCodecRegistry codecs,
        FailOpenPolicy policy,
        IEnumerable<IHookHandler> handlers,
        IHookFilesystem files,
        HookObservability observability)
    {
        _codecs = codecs;
        _policy = policy;
        _handlers = handlers;
        _files = files;
        _observability = observability;
    }

    private static bool InterruptedGuard(HookExecutionOptions options, HookDecision decision) =>
        options.Provider == ProviderKind.Claude && decision.FailOpenCause == FailOpenCauses.HostTerm
        && options.Only is { Count: 1 } selected && selected.Overlaps(["send-gate", "scope-gate", "external-write-guard", "outbox-flush"]);

    /// <inheritdoc />
    public async ValueTask<Result<EncodedHookOutput>> Handle(DispatchHookRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var startTick = _observability.GetTimestamp();
        var codec = _codecs.Get(request.Options.Provider);
        _files.CaptureRawPayload(request.Options.Provider, request.RawStdin);

        // Standalone session-start commands can run without a host payload.
        var emptyContext = string.IsNullOrWhiteSpace(request.RawStdin) && request.Options.Only is { Count: 1 } selected
            && (selected.Contains("git-context") || selected.Contains("judge-health") || selected.Contains("sindri-nudge"));
        var envelope = codec.Decode(emptyContext ? "{}" : request.RawStdin, request.Options);
        if (envelope.ShortCircuit)
        {
            return codec.Encode(envelope, HookDecision.NeutralAllow(), "aw-hook");
        }

        var decision = await _policy.ExecutePipelineAsync(_handlers, envelope, request.Options, cancellationToken).ConfigureAwait(false);
        var encoded = InterruptedGuard(request.Options, decision)
            ? new EncodedHookOutput(143, "", "")
            : codec.Encode(envelope, decision, "aw-hook");
        _observability.RecordDispatchCost(envelope, encoded, startTick);
        return encoded;
    }
}
