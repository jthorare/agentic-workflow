using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Boards;

/// <summary>The table of seam A: the one place that says a card's word, colour and line.</summary>
public static class CardStatusRules
{
    /// <summary>The longest line.</summary>
    public const int LineMax = 90;

    /// <summary>
    /// The status of a card: the first row of the table that fits. The rows for a restart (recovery) and for the card's Mate join when a card carries those.
    /// </summary>
    /// <param name="facts">The card.</param>
    /// <returns>Its status.</returns>
    public static CardStatus Of(CardFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var live = Live(facts.Run);
        if (facts.HandsOff)
        {
            return New(CardStatusWord.HandsOff, CardStatusTone.Quiet, "Hands-off · you do this one", since: null);
        }

        if (facts.Asking || Asks(live))
        {
            return NeedsYou(facts, live);
        }

        if (facts.AtWork || Works(live))
        {
            // why: the line is the agent's, so it names the run's step only when that agent is one of the run's own
            return Running(facts, live?.SeatWait is { } wait && !CardWaits.IsOtherStep(wait.Reason) ? null : live);
        }

        return live is null ? Resting(facts) : Waiting(live);
    }

    private static BoardCardRunSummary? Live(BoardCardRunSummary? run) => run is not null && RunWords.IsActive(run.Status) ? run : null;

    // running, at a step that does something; a queued run has not started
    private static bool Works([NotNullWhen(true)] BoardCardRunSummary? live) => live is { Parked: false, SeatWait: null } && Is(live, WorkflowRunStatus.Running);

    private static DateTimeOffset? Began(BoardCardRunSummary live) =>
        live.CurrentStepStartedAt ?? (live.StartedAt == default ? null : live.StartedAt);

    private static bool Asks([NotNullWhen(true)] BoardCardRunSummary? live) => live is not null && (live.AsksOwner || live.WaitingQuestion is not null);

    private static CardStatus Running(CardFacts facts, BoardCardRunSummary? live)
    {
        var at = At(CardStatusWord.Running, CardStatusTone.Active, "Running", live, Works(live) ? Began(live) : facts.WorkingSince);
        return at.Stage is { } stage ? at with { Line = Line(StepOf(at) is { } of ? $"{stage} · {of}" : stage) } : at;
    }

    private static CardStatus Waiting(BoardCardRunSummary live)
    {
        if (Is(live, WorkflowRunStatus.Queued))
        {
            return At(CardStatusWord.Waiting, CardStatusTone.Quiet, "Waiting for its turn: the workflow is working on another card", live, since: null);
        }

        var at = At(CardStatusWord.Waiting, CardStatusTone.Quiet, "Waiting", live, Began(live));
        if (live.SeatWait is { } wait)
        {
            return at with { Line = Line(wait.Reason), Since = wait.Since };
        }

        return at.Stage is { } stage ? at with { Line = Line($"Waiting · {stage}") } : at;
    }

    // rows 8 to 11: nothing runs, and at most the start of an agent waits for a free slot
    // why: work left in the background is said only where the card would else say Idle, so a failed or finished card keeps its word.
    // Its colour is quiet; a dev server never ends, and the card must not look busy for ever
    private static CardStatus Resting(CardFacts facts) => facts switch
    {
        { QueuedLine: { } queued } => New(CardStatusWord.Waiting, CardStatusTone.Quiet, queued, facts.QueuedSince),
        { Finished: true } => Finished(facts),
        { StartFailedAt: { } failed } when facts.Run is null || facts.Run.StartedAt < failed =>
            New(CardStatusWord.Stopped, CardStatusTone.Failed, "Stopped · the agent didn't start", failed),
        { BackgroundSince: { } since } when EndedInIdle(facts.Run) => New(CardStatusWord.Running, CardStatusTone.Quiet, "Running · work runs in the background", since),
        _ => AfterLastRun(facts.Run),
    };

    // no run, or one that did its work
    private static bool EndedInIdle(BoardCardRunSummary? run) => run is null || (!Is(run, WorkflowRunStatus.Failed) && !Is(run, WorkflowRunStatus.Cancelled) && NotDoneOutcome(run) is null);

    // what a run that succeeded said, when that was not that the work is done
    private static RunOutcome? NotDoneOutcome(BoardCardRunSummary run) =>
        Is(run, WorkflowRunStatus.Succeeded) && run.Outcome is { } said && !said.SaysDone() ? said : null;

    private static CardStatus Finished(CardFacts facts) => facts switch
    {
        { Shipped: true } => New(CardStatusWord.Shipped, CardStatusTone.Ok, "Shipped", since: null),
        { Merged: true } => New(CardStatusWord.Merged, CardStatusTone.Quiet, "Merged · not shipped yet", since: null),
        _ => New(CardStatusWord.Done, CardStatusTone.Quiet, "Done", since: null),
    };

    private static CardStatus AfterLastRun(BoardCardRunSummary? run)
    {
        if (run is null)
        {
            return New(CardStatusWord.Idle, CardStatusTone.Quiet, "Idle", since: null);
        }

        if (Is(run, WorkflowRunStatus.Failed))
        {
            return New(CardStatusWord.Stopped, CardStatusTone.Failed, $"Stopped · {run.CurrentStepTitle ?? run.Workflow} failed", run.EndedAt);
        }

        if (Is(run, WorkflowRunStatus.Cancelled))
        {
            return New(CardStatusWord.Stopped, CardStatusTone.Quiet, $"Stopped · {run.CurrentStepTitle ?? run.Workflow} cancelled", run.EndedAt);
        }

        return NotDoneOutcome(run) is { } said
            ? NotDone(said, run.EndedAt)
            : New(CardStatusWord.Idle, CardStatusTone.Quiet, $"Idle · last: {LastStep(run)}, done", run.EndedAt);
    }

    // why: the run succeeded as a run, so the card is neither red nor done; it says what the run said
    private static CardStatus NotDone(RunOutcome said, DateTimeOffset? ended)
    {
        if (string.Equals(said.Kind, "stopped", StringComparison.Ordinal))
        {
            return New(CardStatusWord.Stopped, CardStatusTone.Quiet, $"Stopped · {said.Text}", ended);
        }

        var lead = string.Equals(said.Kind, "nothing", StringComparison.Ordinal) ? "Nothing to do" : "Ended";
        return New(CardStatusWord.Idle, CardStatusTone.Quiet, $"{lead} · {said.Text}", ended);
    }

    // why: the step says more on the card than the question, which the panel shows in full; with no step, the question is the line
    private static CardStatus NeedsYou(CardFacts facts, BoardCardRunSummary? live)
    {
        var since = facts.AskingSince ?? (Asks(live) ? Began(live) : null);
        var at = At(CardStatusWord.NeedsYou, CardStatusTone.Waiting, "Needs you", live, since) with { NeedsYou = true };
        if (StepOf(at) is { } of)
        {
            return at with { Line = $"Needs you · {of}" };
        }

        return live?.WaitingQuestion is { } question ? at with { Line = Line($"Needs you · {question}") } : at;
    }

    // a live state with its start and its place in the workflow, as far as the run says them
    private static CardStatus At(CardStatusWord word, CardStatusTone tone, string line, BoardCardRunSummary? live, DateTimeOffset? since)
    {
        var (stage, step, steps) = Place(live);
        return new CardStatus(word, tone, line, since, NeedsYou: false, stage, step, steps);
    }

    private static string? StepOf(CardStatus at) => at.Step is { } step ? string.Create(CultureInfo.InvariantCulture, $"step {step} of {at.Steps}") : null;

    private static (string? Stage, int? Step, int? Steps) Place(BoardCardRunSummary? live)
    {
        if (live?.CurrentStepTitle is not { } title)
        {
            return (null, null, null);
        }

        var stage = Line(title);
        if (live.Steps is not { } steps)
        {
            return (stage, null, null);
        }

        var index = steps.Select(static s => s.Id).ToList().FindIndex(id => id == live.CurrentStepId);
        return index < 0 ? (stage, null, null) : (stage, index + 1, steps.Count);
    }

    private static string LastStep(BoardCardRunSummary run) =>
        run.Steps?.LastOrDefault(static s => string.Equals(s.Status, RunWords.Of(WorkflowRunStatus.Succeeded), StringComparison.Ordinal))?.Title ?? run.Workflow;

    private static bool Is(BoardCardRunSummary run, WorkflowRunStatus status) => string.Equals(run.Status, RunWords.Of(status), StringComparison.Ordinal);

    private static CardStatus New(CardStatusWord word, CardStatusTone tone, string line, DateTimeOffset? since) => new(word, tone, Line(line), since, NeedsYou: false);

    // one line of text from outside: no control or direction characters, single spaces, at most LineMax
    private static string Line(string text)
    {
        var clean = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            var next = char.IsControl(c) || char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ? ' ' : c;
            if (next != ' ' || (clean.Length > 0 && clean[^1] != ' '))
            {
                _ = clean.Append(next);
            }
        }

        return SafeText.Line(clean.ToString(), LineMax);
    }
}
