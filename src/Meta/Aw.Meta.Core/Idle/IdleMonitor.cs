using System.Globalization;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Logs;
using Aw.Meta.Core.Obligations;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Core.Idle;

/// <summary>
/// One watch poll's idle work (#4913): read the lanes, apply the rules, keep the clocks, open and settle the nudges the meta owes,
/// and put a lane that stays idle despite nudges in the owner queue.
/// </summary>
/// <param name="reader">Looks at the lanes.</param>
/// <param name="values">Keeps the clocks and the nudges.</param>
/// <param name="owner">The owner queue.</param>
/// <param name="log">The running log.</param>
/// <param name="clock">The current time.</param>
public sealed class IdleMonitor(IdleReader reader, IKeyValueStore values, IOwnerStore owner, IRunningLog log, TimeProvider clock)
{
    /// <summary>Takes one look and applies the rules. Advisory throughout: a store that can't be read or written never fails the poll.</summary>
    /// <param name="team">The team.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The lines to print.</returns>
    public async ValueTask<IReadOnlyList<string>> Check(TeamConfig team, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(team);
        var readings = await reader.Read(team, cancellationToken).ConfigureAwait(false);
        var stored = await values.Get(KvKeys.IdleWatch, cancellationToken).ConfigureAwait(false);
        var before = IdleMemory.Parse(stored.IsSuccess ? stored.Value : null);
        var step = IdleWatch.Step(before, readings, clock.GetUtcNow(), team.Idle);
        var text = step.Memory.Format();
        if (!string.Equals(text, before.Format(), StringComparison.Ordinal))
        {
            // If this can't be kept, a re-armed watch starts the clocks again and may report a lane once more.
            _ = await values.Set(KvKeys.IdleWatch, text, cancellationToken).ConfigureAwait(false);
        }

        await KeepNudges(step, cancellationToken).ConfigureAwait(false);
        var lines = new List<string>(step.Lines);
        foreach (var nudge in step.Opened)
        {
            await Note(string.Create(CultureInfo.InvariantCulture, $"idle: lane {nudge.Lane} sat idle {nudge.Minutes}m; the meta owes it a nudge"), cancellationToken).ConfigureAwait(false);
        }

        foreach (var escalation in step.Escalations)
        {
            lines.Add(await Escalate(team, escalation, cancellationToken).ConfigureAwait(false));
        }

        return lines;
    }

    // Opened nudges replace the lane's older one; settled lanes drop theirs.
    private async ValueTask KeepNudges(IdleStep step, CancellationToken cancellationToken)
    {
        if (step.Opened.Count == 0 && step.Settled.Count == 0)
        {
            return;
        }

        var stored = await values.Get(KvKeys.IdleNudges, cancellationToken).ConfigureAwait(false);
        if (stored.IsError)
        {
            return;
        }

        var changed = step.Opened.Select(static n => n.Lane).Concat(step.Settled).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var kept = IdleNudge.Parse(stored.Value).Where(n => !changed.Contains(n.Lane)).Concat(step.Opened);
        _ = await values.Set(KvKeys.IdleNudges, IdleNudge.Format(kept), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<string> Escalate(TeamConfig team, IdleEscalation escalation, CancellationToken cancellationToken)
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"lane {escalation.Lane} idle {escalation.Count} times despite nudges (idle {escalation.Minutes}m now)");
        var asked = await owner.Ask(team.MetaLane, text, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (asked.IsError)
        {
            return $"LANE IDLE ESCALATE FAILED {escalation.Lane}: {asked.Error.Message.ReplaceLineEndings(" ")}";
        }

        await Note(string.Create(CultureInfo.InvariantCulture, $"idle: {text}; owner queue q{asked.Value}"), cancellationToken).ConfigureAwait(false);
        return string.Create(CultureInfo.InvariantCulture, $"LANE IDLE ESCALATED {escalation.Lane}: idle {escalation.Count} times despite nudges; owner queue q{asked.Value}");
    }

    // Advisory: a log that can't be written does not stop the watch.
    private async ValueTask Note(string text, CancellationToken cancellationToken) =>
        _ = await log.Append(LogLine.Event(LogKind.Note, clock.GetUtcNow(), text), cancellationToken).ConfigureAwait(false);
}
