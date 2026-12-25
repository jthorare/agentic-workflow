using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Features.GetWorkflowRun;

namespace Aw.Sindri.Features.WaitForWorkflowRun;

/// <summary>
/// Reads the run until it, or a run it called, asks something, or it ends, or the limit passes. It reads again when the ledger is appended to (at most twice a second on a busy one), and every five seconds for a change
/// that appended nothing. Read-only: the run is read by the run read, so a wait shows what that read shows.
/// </summary>
/// <param name="runs">The run read.</param>
/// <param name="open">The open runs, to find the ones this run called.</param>
/// <param name="ledger">Gives the sequence a read starts from, so no append is missed.</param>
/// <param name="signal">Wakes on every append.</param>
/// <param name="clock">The limit and the pauses.</param>
internal sealed class WaitForWorkflowRunService(IService<GetWorkflowRunRequest, GetWorkflowRunResponse> runs, IWorkflowRunStore open, ILedgerReader ledger, ILedgerSignal signal, TimeProvider clock)
    : IService<WaitForWorkflowRunRequest, WaitForWorkflowRunResponse>
{
    private static readonly TimeSpan _poll = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _settle = TimeSpan.FromMilliseconds(500);

    public async ValueTask<Result<WaitForWorkflowRunResponse>> Handle(WaitForWorkflowRunRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var seconds = request.TimeoutSeconds ?? WaitForWorkflowRunRequest.DefaultTimeoutSeconds;
        if (OutOfRange(seconds, request.After))
        {
            return SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture,
                $"a wait takes timeoutSeconds from 1 to {WaitForWorkflowRunRequest.MaxTimeoutSeconds} and an 'after' of 0 or more"));
        }

        var limit = TimeSpan.FromSeconds(seconds);
        var started = clock.GetTimestamp();
        while (true)
        {
            var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
            if (head.IsError)
            {
                return head.Error;
            }

            var read = await runs.Handle(new GetWorkflowRunRequest(request.Run), cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            var called = await Called(request.Run, cancellationToken).ConfigureAwait(false);
            if (called.IsError)
            {
                return called.Error;
            }

            var waited = clock.GetElapsedTime(started);
            var answer = WaitForWorkflowRunResponse.Of(read.Value, called.Value, request.After ?? 0, head.Value, (int)waited.TotalSeconds);
            if (!answer.TimedOut || waited >= limit)
            {
                return answer;
            }

            await Pause(head.Value, limit - waited, cancellationToken).ConfigureAwait(false);
        }
    }

    // why: a question in a called run stops this one too, and whoever waits here is who must know
    private async ValueTask<Result<IReadOnlyList<GetWorkflowRunResponse>>> Called(WorkflowRunId run, CancellationToken cancellationToken)
    {
        var listed = await open.InFlight(cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var parents = listed.Value.ToLookup(static r => ParentOf(r.Trigger), static r => r.Id, StringComparer.Ordinal);
        var ids = new List<WorkflowRunId> { run };
        var reads = new List<GetWorkflowRunResponse>();
        for (var i = 0; i < ids.Count; i++)
        {
            List<WorkflowRunId> children = [.. parents[ids[i].Value].Where(id => !ids.Contains(id))];
            ids.AddRange(children);
            foreach (var child in children)
            {
                var read = await runs.Handle(new GetWorkflowRunRequest(child), cancellationToken).ConfigureAwait(false);
                if (read.IsError)
                {
                    return read.Error;
                }

                reads.Add(read.Value);
            }
        }

        return Results.Success<IReadOnlyList<GetWorkflowRunResponse>>(reads);
    }

    // empty for a run nothing called
    private static string ParentOf(string trigger) =>
        JsonNode.Parse(trigger) is JsonObject o && o["parentRun"] is JsonValue value && value.TryGetValue<string>(out var parent) ? parent : string.Empty;

    private static bool OutOfRange(int seconds, long? after) => seconds is < 1 or > WaitForWorkflowRunRequest.MaxTimeoutSeconds || after is < 0;

    private async ValueTask Pause(long head, TimeSpan left, CancellationToken cancellationToken)
    {
        var settle = left < _settle ? left : _settle;
        await Task.Delay(settle, clock, cancellationToken).ConfigureAwait(false);
        var rest = left - settle;
        if (rest > TimeSpan.Zero)
        {
            _ = await signal.WaitAfter(head, rest < _poll ? rest : _poll, cancellationToken).ConfigureAwait(false);
        }
    }
}
