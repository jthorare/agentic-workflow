using System.Text;
using Aw.Hooks.Core.Ids;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol;

/// <summary>Groups fail-open logging, cost recording, budget gating, and monotonic timing for hook services.</summary>
internal sealed class HookObservability(
    IFailOpenLogWriter failOpen,
    IHookCostRecorder costs,
    IHookBudgetGate budget,
    TimeProvider clock)
{
    private readonly IFailOpenLogWriter _failOpen = failOpen;
    private readonly IHookCostRecorder _costs = costs;
    private readonly IHookBudgetGate _budget = budget;
    private readonly TimeProvider _clock = clock;

    internal long GetTimestamp() => _clock.GetTimestamp();

    internal string? CreateCallTag(SafeId? sessionId) => _costs.CreateCallTag(sessionId);

    internal bool ShouldSkipBudget(HookBudgetCheck check) => _budget.ShouldSkip(check);

    internal void WriteFailOpen(FailOpenRecord record) => _failOpen.Write(record);

    internal void RecordExecCost(HookEnvelope envelope, string hookName, string? callTag, ProcessRunResult run, long startTick)
    {
        var elapsedUs = (long)_clock.GetElapsedTime(startTick).TotalMicroseconds;
        _costs.Record(new HookCostEntry
        {
            Hook = hookName,
            EventName = HookEventKindNames.ToCanonicalName(envelope.Event),
            SessionId = envelope.SessionId,
            Provider = envelope.Provider,
            ExitCode = run.ExitCode,
            ElapsedMicroseconds = Math.Max(0, elapsedUs),
            OutputBytes = run.OutputBytes,
            ErrorBytes = run.ErrorBytes,
            CallTag = callTag,
        });
    }

    internal void RecordDispatchCost(HookEnvelope envelope, EncodedHookOutput output, long startTick)
    {
        var elapsedUs = (long)_clock.GetElapsedTime(startTick).TotalMicroseconds;
        var callTag = _costs.CreateCallTag(envelope.SessionId);
        _costs.Record(new HookCostEntry
        {
            Hook = "aw-hook",
            EventName = HookEventKindNames.ToCanonicalName(envelope.Event),
            SessionId = envelope.SessionId,
            Provider = envelope.Provider,
            ExitCode = output.ExitCode,
            ElapsedMicroseconds = Math.Max(0, elapsedUs),
            OutputBytes = Encoding.UTF8.GetByteCount(output.Stdout),
            ErrorBytes = Encoding.UTF8.GetByteCount(output.Stderr),
            CallTag = callTag,
        });
    }
}
