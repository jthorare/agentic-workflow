using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>
/// The idle sweep over the card agents that are to report their column's skill with board_card_finish. One whose turn ended or failed is reminded once per skill. One that stays idle
/// <see cref="LaunchRules.StalledAfter"/> longer makes its card wait for the person. It ends no session: <see cref="IdleSessions"/> does that for a woken one, after the card was told.
/// </summary>
/// <param name="liveness">The launches this process tracks.</param>
/// <param name="clock">The time.</param>
/// <param name="nudges">Types the reminder into a session.</param>
/// <param name="reads">What is known about a session.</param>
/// <param name="takeovers">Whether a person is at the session.</param>
/// <param name="skills">The skills without an outcome.</param>
internal sealed class IdleCardAgents(
    LaunchLiveness liveness, TimeProvider clock, ISessionNudges nudges, IdleReads reads,
    StepTakeovers takeovers, IUnreportedColumnSkills skills) : IIdleCardAgents
{
    public async ValueTask<int> Sweep(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var over = liveness.Active().Where(l => IdleRules.TurnOver(reads.Read(l, now))).ToList();
        var waiting = await skills.Of(over, cancellationToken).ConfigureAwait(false);
        if (waiting.IsError)
        {
            return 0;   // the next sweep reads them again
        }

        var told = 0;
        foreach (var skill in waiting.Value)
        {
            var inputs = Inputs(skill, now);
            var action = IdleRules.Decide(inputs, LaunchRules.StalledAfter);
            if (action == IdleAction.None || await Busy(skill.Launch, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            if (action == IdleAction.Nudge)
            {
                await Nudge(skill, inputs, now, cancellationToken).ConfigureAwait(false);
            }
            else if (await skills.Silent(skill, cancellationToken).ConfigureAwait(false) is { IsError: false, Value: true })
            {
                told++;
            }
        }

        return told;
    }

    // why: one session may run several of a column's skills, and a reminder about an earlier one does not count for this one
    private IdleInputs Inputs(UnreportedColumnSkill skill, DateTimeOffset now)
    {
        var inputs = reads.Read(skill.Launch, now) with { Unreported = true };
        return skill.Sent is { } sent && inputs.Nudged < sent ? inputs with { Nudged = null } : inputs;
    }

    private async ValueTask<bool> Busy(LaunchId launch, CancellationToken cancellationToken) =>
        nudges.Busy(launch)
        || await takeovers.Attended(launch, cancellationToken).ConfigureAwait(false)
        || await reads.TimerArmed(launch, cancellationToken).ConfigureAwait(false)
        || await reads.MessageWaits(launch, cancellationToken).ConfigureAwait(false);

    private async ValueTask Nudge(UnreportedColumnSkill skill, IdleInputs inputs, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // why: only a finished or failed turn shows that the agent reads what is typed, a usage limit refuses every prompt, and nothing is typed into a terminal that a person has open.
        // Each still counts as reminded, so the card asks the person in the end
        if ((inputs.TurnEnded ?? inputs.TurnFailed) is not null && !reads.Limited(skill.Launch)
            && !await takeovers.Open(skill.Launch, cancellationToken).ConfigureAwait(false))
        {
            _ = await nudges.Send(skill.Launch, Text(skill, inputs), cancellationToken).ConfigureAwait(false);
        }

        reads.Nudged(skill.Launch, now, inputs.BackgroundRunning);
    }

    private static string Text(UnreportedColumnSkill skill, IdleInputs inputs) =>
        (inputs.BackgroundRunning ? "Your turn ended while background work still runs. If you are waiting for it, do nothing."
            : inputs.TurnFailed is not null ? $"Your last response failed with an error. Go on with the skill {skill.Skill}."
            : $"Your turn ended and the skill {skill.Skill} has no outcome yet.") + " " + skill.Ask;
}
