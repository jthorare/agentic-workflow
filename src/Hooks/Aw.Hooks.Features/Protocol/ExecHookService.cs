using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol.Codecs;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Hooks.Features.Protocol;

/// <summary>
/// Handles 'aw-hook exec --provider &lt;p&gt; [--event &lt;e&gt;] [--raw] &lt;script&gt; [args...]' during the PR 1–2
/// transition, restricting script execution strictly to the installed hooks directory.
/// </summary>
public sealed class ExecHookService : IService<ExecHookRequest, EncodedHookOutput>
{
    private readonly ProtocolCodecRegistry _codecs;
    private readonly IHookJsonEngine _json;
    private readonly IHookFilesystem _files;
    private readonly IProcessRunner _runner;
    private readonly HookObservability _observability;

    /// <summary>Creates the exec bridge service.</summary>
    internal ExecHookService(
        ProtocolCodecRegistry codecs,
        IHookJsonEngine json,
        IHookFilesystem files,
        IProcessRunner runner,
        HookObservability observability)
    {
        _codecs = codecs;
        _json = json;
        _files = files;
        _runner = runner;
        _observability = observability;
    }

    /// <inheritdoc />
    public async ValueTask<Result<EncodedHookOutput>> Handle(ExecHookRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var provider = request.Options.Provider;
        var codec = _codecs.Get(provider);
        _files.CaptureRawPayload(provider, request.RawStdin);

        var envelope = codec.Decode(request.RawStdin, request.Options);
        if (envelope.ShortCircuit)
        {
            return codec.Encode(envelope, HookDecision.NeutralAllow(), "aw-hook");
        }

        var resolution = _files.ResolveHookScript(request.ScriptPath);
        if (!resolution.Allowed || resolution.ResolvedPath is null)
        {
            var cause = resolution.FailOpenCause ?? FailOpenCauses.HookScriptMissing;
            _observability.WriteFailOpen(new FailOpenRecord($"{ProviderKindNames.ToWireName(provider)}-adapter", cause, provider));
            if (request.Options.CostWrapper)
            {
                return new EncodedHookOutput(127, "", resolution.ErrorMessage ?? "");
            }

            var errMsg = provider == ProviderKind.Codex ? (resolution.ErrorMessage ?? string.Empty) : string.Empty;
            var fallback = codec.EncodeFailOpen(envelope.Event, envelope.RawEventName);
            return fallback with { Stderr = errMsg };
        }

        return await RunResolvedScriptAsync(request, codec, envelope, resolution.ResolvedPath, cancellationToken).ConfigureAwait(false);
    }

    private async Task<EncodedHookOutput> RunResolvedScriptAsync(
        ExecHookRequest request,
        IHookProtocolCodec codec,
        HookEnvelope envelope,
        string resolvedPath,
        CancellationToken ct)
    {
        var hookName = ResolveHookName(request.Options.HookTag, resolvedPath);
        var scriptBase = ExtractFileName(resolvedPath);
        // During migration a script installation without the cost library runs unmetered.
        var record = !request.Options.CostWrapper || _files.ResolveHookScript("lib/hook-cost.sh").Allowed;
        var callTag = record ? _observability.CreateCallTag(envelope.SessionId) : null;
        var budgetCheck = new HookBudgetCheck(
            hookName,
            HookEventKindNames.ToCanonicalName(envelope.Event),
            envelope.SessionId,
            envelope.Provider,
            callTag);

        if (record && _observability.ShouldSkipBudget(budgetCheck))
        {
            return codec.Encode(envelope, HookDecision.NeutralAllow(), scriptBase);
        }

        var startTick = _observability.GetTimestamp();
        var run = await _runner.RunAsync(BuildRunRequest(resolvedPath, request, envelope, callTag), ct).ConfigureAwait(false);
        if (record)
        {
            _observability.RecordExecCost(envelope, hookName, callTag, run, startTick);
        }

        if (request.Options.CostWrapper)
        {
            return new EncodedHookOutput(run.ExitCode, run.Stdout, run.Stderr);
        }

        var decision = ScriptDecisionParser.Parse(run, _json);
        if (decision.IsFailOpen && decision.FailOpenCause is not null)
        {
            var adapterHook = $"{ProviderKindNames.ToWireName(envelope.Provider)}-adapter";
            _observability.WriteFailOpen(new FailOpenRecord(adapterHook, decision.FailOpenCause, envelope.Provider, callTag));
        }

        return codec.Encode(envelope, decision, scriptBase);
    }

    private ProcessRunRequest BuildRunRequest(
        string resolvedPath,
        ExecHookRequest request,
        HookEnvelope envelope,
        string? callTag)
    {
        var wireProvider = ProviderKindNames.ToWireName(envelope.Provider);
        var env = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["AW_PROVIDER"] = wireProvider,
            ["AW_HOOK_PROVIDER"] = wireProvider,
            ["AW_HOOK_CALL"] = string.IsNullOrEmpty(callTag) ? null : callTag,
        };
        if (envelope.InputFailOpenLogged)
        {
            env["AW_FAILOPEN_INPUT_LOGGED"] = "1";
        }

        var scriptArgs = request.ScriptArguments;
        var args = new List<string>(1 + scriptArgs.Count) { resolvedPath };
        args.AddRange(scriptArgs);
        var cwd = _files.DirectoryExists(envelope.WorkingDirectory) ? envelope.WorkingDirectory : null;

        return new ProcessRunRequest
        {
            FileName = "bash",
            Arguments = args,
            WorkingDirectory = cwd,
            StdinText = request.Options.CostWrapper ? request.RawStdin : envelope.CanonicalJson,
            EnvironmentVariables = env,
            ForwardHostSignals = request.Options.CostWrapper,
        };
    }

    private static string ResolveHookName(string? hookTag, string resolvedPath)
    {
        if (!string.IsNullOrEmpty(hookTag))
        {
            return hookTag;
        }

        var name = ExtractFileName(resolvedPath);
        return name.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) ? name[..^3] : name;
    }

    private static string ExtractFileName(string path)
    {
        var slash = path.LastIndexOfAny(['/', '\\']);
        return slash >= 0 && slash + 1 < path.Length ? path[(slash + 1)..] : path;
    }
}
