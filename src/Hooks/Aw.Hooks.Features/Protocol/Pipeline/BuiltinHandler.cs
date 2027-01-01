using System.Text;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed class BuiltinHandler(HookRuntime runtime, HookObservability costs, string name, HookStage stage,
    Func<HookEnvelope, bool> matches, Func<HookCall, Task<HookDecision>> execute, bool optIn) : IHookHandler
{
    public string Name => name;
    public HookStage Stage => stage;
    public bool Handles(HookEnvelope envelope) => matches(envelope);

    public async Task<HookDecision> ExecuteAsync(HookEnvelope envelope, HookExecutionOptions options, CancellationToken cancellationToken)
    {
        if (!Enabled(envelope, options))
        {
            return HookDecision.NeutralAllow();
        }

        if (runtime.Environment.GetVariable("AW_JUDGE_CHILD") is { Length: > 0 }
            && !Tokens.OneOf(name, "block-destructive", "block-push-main", "block-worktree-add", "detect-secrets"))
        {
            return HookDecision.NeutralAllow();
        }

        var call = new HookCall(envelope, runtime, name, cancellationToken);
        if (!HookBudgetPolicy.IsAdvisory(name))
        {
            return FormatGuard(envelope, await Run(call).ConfigureAwait(false));
        }

        var tag = costs.CreateCallTag(envelope.SessionId);
        var eventName = HookEventKindNames.ToCanonicalName(envelope.Event);
        if (costs.ShouldSkipBudget(new(name, eventName, envelope.SessionId, envelope.Provider, tag)))
        {
            return HookDecision.NeutralAllow();
        }

        var start = costs.GetTimestamp();
        var result = await Run(call).ConfigureAwait(false);
        var output = AdvisoryText(result);
        var error = result.StderrText ?? "";
        costs.RecordExecCost(envelope, name, tag, new(0, output, error, Encoding.UTF8.GetByteCount(output), Encoding.UTF8.GetByteCount(error)), start);
        return result;
    }

    private bool Enabled(HookEnvelope envelope, HookExecutionOptions options)
    {
        if (envelope.InputFailOpenLogged && name != "probe-log")
        {
            return false;
        }

        return !optIn || options.Only != null || runtime.Environment.GetVariable("AW_HOOK_" + name.Replace('-', '_').ToUpperInvariant()) == "1";
    }

    private static string AdvisoryText(HookDecision result) => result.PlainTextOutput ?? result.AdditionalContext ?? "";

    private HookDecision FormatGuard(HookEnvelope envelope, HookDecision result)
    {
        if (envelope.Provider != ProviderKind.Claude || result.Verdict != HookVerdict.Deny
            || !Tokens.OneOf(name, "send-gate", "scope-gate", "external-write-guard"))
        {
            return result;
        }

        var json = Codecs.CodecJson.WriteJson(writer =>
        {
            writer.WriteStartObject();
            writer.WriteStartObject("hookSpecificOutput");
            writer.WriteString("hookEventName", "PreToolUse");
            writer.WriteString("permissionDecision", "deny");
            writer.WriteString("permissionDecisionReason", result.Reason);
            writer.WriteEndObject();
            writer.WriteEndObject();
        });
        return result with { ExitedTwo = false, RawJsonOutput = json };
    }

    private async Task<HookDecision> Run(HookCall call)
    {
        try
        {
            var legacy = runtime.Environment.GetVariable("AW_HOOK_LEGACY") == "1" && !Tokens.OneOf(name, "winch", "retention");
            return await (legacy ? call.Legacy() : execute(call)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (call.HostTerminated)
        {
            return call.Interrupted();
        }
    }
}
