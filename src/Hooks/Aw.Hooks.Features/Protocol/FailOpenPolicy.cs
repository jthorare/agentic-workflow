using System.Diagnostics.CodeAnalysis;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol;

/// <summary>
/// Executes in-process <see cref="IHookHandler"/> pipelines in deterministic stage order with per-handler fault isolation
/// and sticky deny semantics (REQ-2, REQ-3).
/// </summary>
/// <param name="failOpen">Zero-payload fail-open log writer.</param>
public sealed class FailOpenPolicy(IFailOpenLogWriter failOpen)
{
    private readonly IFailOpenLogWriter _failOpen = failOpen;

    /// <summary>Runs enabled handlers in deterministic stage order, isolating any throwing handler.</summary>
    /// <param name="handlers">Candidate handlers.</param>
    /// <param name="envelope">Decoded hook envelope.</param>
    /// <param name="options">Invocation options.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The merged final hook decision.</returns>
    public async Task<HookDecision> ExecutePipelineAsync(
        IEnumerable<IHookHandler> handlers,
        HookEnvelope envelope,
        HookExecutionOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(handlers);
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(options);

        var ordered = handlers
            .Where(h => Included(options, h.Name))
            .OrderBy(static h => (int)h.Stage)
            .ThenBy(static h => h.Name, StringComparer.Ordinal)
            .ToList();

        HookDecision? merged = null;
        var contexts = new List<string>();
        foreach (var handler in ordered)
        {
            if (handler.Stage == HookStage.Rewrite && merged?.Verdict == HookVerdict.Deny)
            {
                continue;
            }

            var current = await RunIsolatedAsync(handler, envelope, options, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(current.AdditionalContext))
            {
                contexts.Add(current.AdditionalContext);
            }

            merged = merged is null ? current : MergeDecision(merged, current);
        }

        return CombineContext(merged ?? HookDecision.NeutralAllow(), contexts);
    }

    private static HookDecision CombineContext(HookDecision final, List<string> contexts)
    {
        if (contexts.Count > 0 && final.Verdict != HookVerdict.Deny)
        {
            if (!string.IsNullOrEmpty(final.PlainTextOutput))
            {
                contexts.Insert(0, final.PlainTextOutput);
            }

            final = final with { AdditionalContext = string.Join('\n', contexts), PlainTextOutput = null };
        }

        return final;
    }

    private static bool Included(HookExecutionOptions options, string name) =>
        !options.IsExcluded(name) && (options.Only is null || options.Only.Contains(name));

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Per-handler fault isolation boundary must isolate any handler exception so sibling safety guards still run and the host fails open (REQ-3).")]
    private async Task<HookDecision> RunIsolatedAsync(
        IHookHandler handler,
        HookEnvelope envelope,
        HookExecutionOptions options,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!handler.Handles(envelope))
            {
                return HookDecision.NeutralAllow();
            }

            return await handler.ExecuteAsync(envelope, options, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _failOpen.Write(new FailOpenRecord(handler.Name, FailOpenCauses.Timeout, envelope.Provider));
            return HookDecision.FailOpen(FailOpenCauses.Timeout);
        }
        catch (Exception)
        {
            _failOpen.Write(new FailOpenRecord(handler.Name, FailOpenCauses.HandlerFault, envelope.Provider));
            return HookDecision.FailOpen(FailOpenCauses.HandlerFault);
        }
    }

    private static HookDecision MergeDecision(HookDecision accumulated, HookDecision next)
    {
        if (accumulated.Verdict == HookVerdict.Deny)
        {
            return next.Verdict == HookVerdict.Deny
                ? accumulated with { Reason = MergeText(accumulated.Reason, next.Reason) }
                : accumulated;
        }

        if (next.Verdict == HookVerdict.Deny)
        {
            return next;
        }

        if (next.Verdict == HookVerdict.Ask)
        {
            return next;
        }

        return MergeAllowFields(accumulated, next);
    }

    private static HookDecision MergeAllowFields(HookDecision accumulated, HookDecision next) =>
        accumulated with
        {
            IsFailOpen = accumulated.IsFailOpen && next.IsFailOpen,
            FailOpenCause = accumulated.IsFailOpen && next.IsFailOpen ? accumulated.FailOpenCause : null,
            UpdatedCommand = next.UpdatedCommand ?? accumulated.UpdatedCommand,
            UpdatedInputJson = next.UpdatedInputJson ?? accumulated.UpdatedInputJson,
            SystemMessage = MergeText(accumulated.SystemMessage, next.SystemMessage),
            PlainTextOutput = MergeText(accumulated.PlainTextOutput, next.PlainTextOutput),
        };

    private static string? MergeText(string? first, string? second)
    {
        if (string.IsNullOrEmpty(first))
        {
            return second;
        }

        return string.IsNullOrEmpty(second) ? first : $"{first}\n{second}";
    }
}
