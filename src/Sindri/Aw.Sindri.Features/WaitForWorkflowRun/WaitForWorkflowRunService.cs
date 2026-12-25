using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Features.GetWorkflowRun;

namespace Aw.Sindri.Features.WaitForWorkflowRun;

/// <summary>
/// Reads the run until it asks something or ends, or the limit passes. It reads again when the ledger is appended to (at most twice a second on a busy one), and every five seconds for a change
/// that appended nothing. Read-only: the run is read by the run read, so a wait shows what that read shows.
/// </summary>
/// <param name="runs">The run read.</param>
/// <param name="ledger">Gives the sequence a read starts from, so no append is missed.</param>
/// <param name="signal">Wakes on every append.</param>
/// <param name="clock">The limit and the pauses.</param>
internal sealed class WaitForWorkflowRunService(IService<GetWorkflowRunRequest, GetWorkflowRunResponse> runs, ILedgerReader ledger, ILedgerSignal signal, TimeProvider clock)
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

            var waited = clock.GetElapsedTime(started);
            var answer = WaitForWorkflowRunResponse.Of(read.Value, request.After ?? 0, (int)waited.TotalSeconds);
            if (!answer.TimedOut || waited >= limit)
            {
                return answer;
            }

            await Pause(head.Value, limit - waited, cancellationToken).ConfigureAwait(false);
        }
    }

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
