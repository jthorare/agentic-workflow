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
        if (optIn && options.Only is null && runtime.Environment.GetVariable("AW_HOOK_" + name.Replace('-', '_').ToUpperInvariant()) != "1")
        {
            return HookDecision.NeutralAllow();
        }

        if (runtime.Environment.GetVariable("AW_JUDGE_CHILD") is { Length: > 0 } && !Tokens.OneOf(name, "block-destructive", "block-push-main", "block-worktree-add", "detect-secrets"))
        {
            return HookDecision.NeutralAllow();
        }

        var call = new HookCall(envelope, runtime, name, cancellationToken);
        if (!HookBudgetPolicy.IsAdvisory(name))
        {
            return await Run(call).ConfigureAwait(false);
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

    private static string AdvisoryText(HookDecision result) => result.PlainTextOutput ?? result.AdditionalContext ?? "";

    private Task<HookDecision> Run(HookCall call) =>
        runtime.Environment.GetVariable("AW_HOOK_LEGACY") == "1" && !Tokens.OneOf(name, "winch", "retention")
            ? call.Legacy() : execute(call);
}
