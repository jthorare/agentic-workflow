using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>
/// An agent step whose turn ended on a background command of its own gets one line on Needs you after 'workflow.waitingNoticeMinutes' (issue 6245), and loses it when the
/// agent uses a tool again or ends a turn with nothing running. A step whose one tool call has run that long, such as a command that hangs in the foreground, gets the line
/// too, and loses it when the call returns. The wait's start is a file's time, so a restart does not reset it. Nothing is ended, stopped or answered.
/// </summary>
/// <param name="liveness">The launches this process tracks.</param>
/// <param name="files">The hook markers and the note of a written line.</param>
/// <param name="profiles">The live profile, for the limit.</param>
/// <param name="clock">The time.</param>
/// <param name="lines">Writes the line and takes it back.</param>
internal sealed class WaitingSteps(LaunchLiveness liveness, ILaunchFiles files, IApprovedProfile profiles, TimeProvider clock, WaitingLines lines) : IWaitingSteps
{
    private const int DefaultMinutes = 60;

    public async ValueTask<int> Sweep(CancellationToken cancellationToken)
    {
        var written = 0;
        foreach (var launch in liveness.Active())
        {
            if (files.WaitingNoted(launch) is { } noted)
            {
                await Clear(launch, noted, cancellationToken).ConfigureAwait(false);
            }
            else if (await Due(launch, cancellationToken).ConfigureAwait(false) is { } wait)
            {
                written += await Post(launch, wait, cancellationToken).ConfigureAwait(false);
            }
        }

        return written;
    }

    // 1 when the launch's line was written now.
    private async ValueTask<int> Post(LaunchId launch, (DateTimeOffset Since, bool Foreground) wait, CancellationToken cancellationToken)
    {
        if (await lines.Post(launch, TimeZoneInfo.ConvertTime(wait.Since, clock.LocalTimeZone), wait.Foreground, cancellationToken).ConfigureAwait(false) is not { } sequence)
        {
            return 0;
        }

        files.MarkWaitingNoted(launch, sequence);
        return 1;
    }

    // why: only a tool call or a turn end with nothing running takes '.background-since' away. A prompt ends the turn-ended mark too, and the 10 minute reminder is a prompt.
    // A tool call and a new turn end can both fall between two sweeps: then the file is there again with a later time, and the noted line is the old wait's.
    private async ValueTask Clear(LaunchId launch, long noted, CancellationToken cancellationToken)
    {
        if ((files.BackgroundSince(launch) ?? files.ToolRunningSince(launch)) is { } since && await lines.Belongs(launch, since, noted, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (await lines.Clear(launch, noted, cancellationToken).ConfigureAwait(false))
        {
            files.MarkWaitingNoted(launch, sequence: null);
        }
    }

    // Since when the launch has waited, once that is at least the limit; null otherwise.
    private async ValueTask<(DateTimeOffset Since, bool Foreground)?> Due(LaunchId launch, CancellationToken cancellationToken)
    {
        if (Wait(launch) is not { } wait)
        {
            return null;
        }

        return await Limit(cancellationToken).ConfigureAwait(false) is { } limit && clock.GetUtcNow() - wait.Since >= limit ? wait : null;
    }

    // The wait the launch is in: for one tool call that has not returned (a command that hangs in the foreground never ends the turn), or after a turn end for background work.
    private (DateTimeOffset Since, bool Foreground)? Wait(LaunchId launch)
    {
        if (files.ToolRunning(launch))
        {
            return files.ToolRunningSince(launch) is { } began ? (began, true) : null;
        }

        return files.BackgroundSince(launch) is { } since && files.TurnEndedAt(launch) is not null && files.BackgroundRunning(launch) ? (since, false) : null;
    }

    // The profile's limit; null when it is 0 (off) or the profile can't be read. why: the line is written once, so a profile that says 0 but can't be read now must not be overruled by the default
    private async ValueTask<TimeSpan?> Limit(CancellationToken cancellationToken)
    {
        var live = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        if (live.IsError)
        {
            return null;
        }

        var minutes = live.Value?.Profile.Workflow?.WaitingNoticeMinutes ?? DefaultMinutes;
        return minutes > 0 ? TimeSpan.FromMinutes(minutes) : null;
    }
}
