using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.WaitForPullRequest;

/// <summary>
/// Reads a pull request every few seconds until <see cref="PrWaitCondition"/> says the wait is over or the call's own timeout passes (#5511 PR 1). It is the interactive twin of the 'pr_wait' block:
/// the same decision, but the sleeping happens here, in one tool call, so an agent session never ends a turn on a bash 'sleep'. Read-only. A read the forge refuses ends the call with that error.
/// </summary>
/// <param name="pulls">Reads the pull request.</param>
/// <param name="clock">The clock the waits and the elapsed time use.</param>
internal sealed class WaitForPullRequestService(IPullRequests pulls, TimeProvider clock) : IService<WaitForPullRequestRequest, WaitForPullRequestResponse>
{
    internal const int DefaultTimeoutSeconds = 300;
    internal const int MaxTimeoutSeconds = 600;
    internal const int DefaultIntervalSeconds = 20;

    public async ValueTask<Result<WaitForPullRequestResponse>> Handle(WaitForPullRequestRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var until = string.IsNullOrWhiteSpace(request.Until) ? PrWaitCondition.ChecksDone : request.Until.Trim();
        if (!PrWaitCondition.All.Contains(until, StringComparer.Ordinal))
        {
            return SindriErrors.GraphBlockFailed.With($"pr_wait 'until' is '{until}'; use one of {string.Join(", ", PrWaitCondition.All)}");
        }

        if (string.IsNullOrWhiteSpace(request.Pr))
        {
            return SindriErrors.GraphBlockFailed.With("pr_wait needs a 'pr': owner/name#42 or the pull request's link");
        }

        var timeout = TimeSpan.FromSeconds(Math.Clamp(request.TimeoutSeconds ?? DefaultTimeoutSeconds, 1, MaxTimeoutSeconds));
        var interval = TimeSpan.FromSeconds(Math.Clamp(request.IntervalSeconds ?? DefaultIntervalSeconds, 5, 120));
        var link = PrWaitBlock.LinkOf(request.Pr);
        var started = clock.GetTimestamp();
        while (true)
        {
            var read = await pulls.Get(link, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            var elapsed = clock.GetElapsedTime(started);
            var report = PrWaitReport.Of(read.Value, until);
            if (report.Met || elapsed + interval > timeout)
            {
                return Answer(report, timedOut: !report.Met, elapsed);
            }

            await Task.Delay(interval, clock, cancellationToken).ConfigureAwait(false);
        }
    }

    private static WaitForPullRequestResponse Answer(PrWaitReport r, bool timedOut, TimeSpan elapsed) =>
        new(r.Met, timedOut, r.Reason, r.State, r.Checks, r.Failing, r.ReviewDecision, r.UnresolvedThreads, r.HeadSha, (int)elapsed.TotalSeconds);
}
