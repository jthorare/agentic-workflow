using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Core.Logs;
using Aw.Meta.Core.Ports;
using Aw.Meta.Core.Usage;

namespace Aw.Meta.Features.LaneModel;

/// <summary>
/// Moves a live Claude lane to another model in its own pane. It closes the usage-limit menu with Escape when one is open, types /model with the
/// helper lane-recycle types /clear with, reads the pane for Claude Code's confirmation, writes the model to routing.lanes in the team config
/// (so a relaunch keeps it), logs a note and types the resume line. Nothing after the typed /model is sent when no confirmation shows.
/// </summary>
/// <param name="submitter">Types into the lane's tmux session and checks the line was submitted.</param>
/// <param name="pane">Reads the pane and presses Escape.</param>
/// <param name="config">The team config.</param>
/// <param name="log">The running log.</param>
/// <param name="delay">Waits between the steps.</param>
/// <param name="clock">The current time.</param>
internal sealed class LaneModelRunner(PaneSubmitter submitter, ILanePane pane, IMetaConfig config, IRunningLog log, IDelay delay, TimeProvider clock)
{
    /// <summary>How many times Escape is pressed while the usage-limit menu stays open.</summary>
    internal const int EscapeTries = 3;

    /// <summary>How many times Enter answers the model-switch confirm.</summary>
    internal const int ConfirmEnters = 3;

    internal static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan Poll = TimeSpan.FromSeconds(1);
    private const string WaitSeconds = "30";

    internal static IReadOnlyList<string> Steps(ModelPlan plan) =>
    [
        $"check tmux session {plan.Session} is at least {PaneSubmitter.MinPaneWidth} columns wide",
        $"read the pane of {plan.Session}; while it shows the usage-limit menu (\"What do you want to do?\"), press Escape (up to {EscapeTries.ToString(System.Globalization.CultureInfo.InvariantCulture)} times) and read it back",
        $"type {plan.ModelLine} + Enter into tmux session {plan.Session} (the input box must hold exactly that line before Enter)",
        $"wait up to {WaitSeconds} s for Claude Code to print its \"Set model to ...\" confirmation; when it first asks \"Yes, switch to ...\" (a session with history: the full history gets re-read), press Enter on that choice, up to {ConfirmEnters.ToString(System.Globalization.CultureInfo.InvariantCulture)} times, and refuse when the cursor is on \"No\"; a pane already on that confirm is answered without typing /model again",
        $"write routing.lanes.{plan.Lane}.model = {plan.Model} to the team config",
        $"log a note \"switched lane {plan.Lane} model to {plan.Model}\" to the running log",
        .. plan.Resume is { } resume ? (string[])[$"type \"{resume}\" + Enter (and check it was submitted)"] : [],
    ];

    internal async ValueTask<Result<LaneModelResponse>> Run(ModelPlan plan, CancellationToken cancellationToken)
    {
        var narrow = await submitter.CheckWidth(plan.Session, cancellationToken).ConfigureAwait(false);
        if (narrow.IsError)
        {
            return narrow.Error;
        }

        var menu = await CloseMenu(plan, cancellationToken).ConfigureAwait(false);
        if (menu.IsError)
        {
            return menu.Error;
        }

        var before = await pane.Capture(plan.Session, cancellationToken).ConfigureAwait(false);
        if (before.IsError)
        {
            return before.Error;
        }

        // A pane already on the confirm (an earlier run typed /model and stopped there) is answered, not typed into again.
        if (!ModelSwitchConfirm.IsShown(before.Value))
        {
            var typed = await submitter.Submit(plan.Session, plan.ModelLine, cancellationToken, exact: true).ConfigureAwait(false);
            if (typed.IsError && !typed.Error.Message.Contains("still in the input box", StringComparison.Ordinal))
            {
                return typed.Error;
            }
        }

        // Claude Code's answer, not the pane check of the typed line, decides the switch went through.
        var confirmation = await Confirmed(plan, before.Value, cancellationToken).ConfigureAwait(false);
        if (confirmation.IsError)
        {
            return confirmation.Error;
        }

        return await Finish(plan, menu.Value, confirmation.Value, cancellationToken).ConfigureAwait(false);
    }

    // The switch is done and confirmed: a route, a log note or a resume line that fails is a warning, not a failure (a retry would type /model twice).
    private async ValueTask<Result<LaneModelResponse>> Finish(ModelPlan plan, bool menuDismissed, string confirmation, CancellationToken cancellationToken)
    {
        var warnings = new List<string>();
        var saved = await WriteRouting(plan, cancellationToken).ConfigureAwait(false);
        if (saved.IsError)
        {
            warnings.Add($"the model is switched but routing.lanes.{plan.Lane}.model was not written ({saved.Error.Code}: {saved.Error.Message}); a relaunch starts the lane on its old model");
        }

        var logged = await log.Append(LogLine.Event(LogKind.Note, clock.GetUtcNow(), $"switched lane {plan.Lane} model to {plan.Model}"), cancellationToken).ConfigureAwait(false);
        if (logged.IsError)
        {
            warnings.Add($"the model is switched but the running log note failed ({logged.Error.Code}: {logged.Error.Message})");
        }

        var resumed = false;
        if (plan.Resume is { } resume)
        {
            var sent = await submitter.Submit(plan.Session, resume, cancellationToken).ConfigureAwait(false);
            resumed = sent.IsSuccess;
            if (sent.IsError)
            {
                warnings.Add($"the resume line was typed but not confirmed ({sent.Error.Message}): look at the pane before resending");
            }
        }

        return new LaneModelResponse(plan.Lane, plan.Model, DryRun: false, Steps(plan), menuDismissed, confirmation, resumed, warnings.Count == 0 ? null : string.Join("; ", warnings));
    }

    // True when the menu was open and Escape closed it; false when none was open.
    private async ValueTask<Result<bool>> CloseMenu(ModelPlan plan, CancellationToken cancellationToken)
    {
        var shown = await pane.Capture(plan.Session, cancellationToken).ConfigureAwait(false);
        if (shown.IsError)
        {
            return shown.Error;
        }

        var capture = shown.Value;
        for (var attempt = 0; attempt < EscapeTries && UsageLimitMenu.IsShown(capture); attempt++)
        {
            var pressed = await pane.PressEscape(plan.Session, cancellationToken).ConfigureAwait(false);
            if (pressed.IsError)
            {
                return pressed.Error;
            }

            await delay.Wait(PaneSubmitter.Pause, cancellationToken).ConfigureAwait(false);
            var after = await pane.Capture(plan.Session, cancellationToken).ConfigureAwait(false);
            if (after.IsError)
            {
                return after.Error;
            }

            capture = after.Value;
        }

        if (UsageLimitMenu.IsShown(capture))
        {
            return MetaErrors.CommandFailed.With($"the usage-limit menu of {plan.Session} is still open after {EscapeTries.ToString(System.Globalization.CultureInfo.InvariantCulture)} Escape presses; nothing else was typed. The pane's last lines: {PaneSubmitter.LastLines(capture)}");
        }

        return UsageLimitMenu.IsShown(shown.Value);
    }

    // The confirmation line, or an error with the pane's last lines when none shows within the wait.
    private async ValueTask<Result<string>> Confirmed(ModelPlan plan, string before, CancellationToken cancellationToken)
    {
        var deadline = clock.GetUtcNow() + Wait;
        var entered = 0;
        while (true)
        {
            var shown = await pane.Capture(plan.Session, cancellationToken).ConfigureAwait(false);
            if (shown.IsError)
            {
                return shown.Error;
            }

            if (ModelSwitchConfirm.IsShown(shown.Value))
            {
                var answered = await AnswerConfirm(plan, shown.Value, entered++, cancellationToken).ConfigureAwait(false);
                if (answered.IsError)
                {
                    return answered.Error;
                }
            }

            if (ModelConfirmation.Find(before, shown.Value, plan.ModelLine) is { } found)
            {
                return found;
            }

            if (clock.GetUtcNow() >= deadline)
            {
                return MetaErrors.CommandFailed.With($"{plan.ModelLine} was typed into {plan.Session} but Claude Code printed no \"Set model to ...\" within {WaitSeconds} s; the team config and the resume line were left alone. The pane's last lines: {PaneSubmitter.LastLines(shown.Value)}");
            }

            await delay.Wait(Poll, cancellationToken).ConfigureAwait(false);
        }
    }

    // Enter on "1. Yes, switch to ..." only; with the cursor elsewhere, or after the bounded presses, the pane is left as it is.
    private async ValueTask<Result<Unit>> AnswerConfirm(ModelPlan plan, string capture, int pressed, CancellationToken cancellationToken)
    {
        if (!ModelSwitchConfirm.YesSelected(capture) || pressed >= ConfirmEnters)
        {
            return MetaErrors.CommandFailed.With($"{plan.Session} asks whether to switch to the new model and Enter would not answer \"Yes, switch\" (the cursor is not on it, or {ConfirmEnters.ToString(System.Globalization.CultureInfo.InvariantCulture)} Enter presses did not close it); nothing more was sent. The pane's last lines: {PaneSubmitter.LastLines(capture)}");
        }

        return await pane.PressEnter(plan.Session, cancellationToken).ConfigureAwait(false);
    }

    // Reads the config again: it is the one route --apply writes, and a minute-old copy would undo a move made meanwhile.
    private async ValueTask<Result<Unit>> WriteRouting(ModelPlan plan, CancellationToken cancellationToken)
    {
        var loaded = await config.Load(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return loaded.Error;
        }

        var team = loaded.Value;
        var lanes = new Dictionary<string, LaneRoute>(team.Routing.Lanes, StringComparer.Ordinal) { [plan.Lane] = new LaneRoute(LaneAgent.ClaudeCode, plan.Model) };
        return await config.Save(team with { Routing = team.Routing with { Lanes = lanes } }, cancellationToken).ConfigureAwait(false);
    }
}
