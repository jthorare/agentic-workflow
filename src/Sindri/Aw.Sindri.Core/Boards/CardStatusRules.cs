using System.Globalization;
using System.Text;
using Aw.Sindri.Core.Graph.Runs;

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
            return New(CardStatusWord.HandsOff, CardStatusTone.Quiet, "Hands-off · you do this one", facts.ChangedAt);
        }

        if (facts.Asking || Asks(live))
        {
            return NeedsYou(facts, live);
        }

        if (facts.AtWork || IsStarted(live))
        {
            return Running(facts, live);
        }

        return live is null ? Resting(facts) : Waiting(facts, live);
    }

    private static BoardCardRunSummary? Live(BoardCardRunSummary? run) => run is not null && (IsStarted(run) || Is(run, WorkflowRunStatus.Waiting)) ? run : null;

    private static bool Asks(BoardCardRunSummary? live) => live is not null && (live.AsksOwner || live.WaitingQuestion is not null);

    private static CardStatus Running(CardFacts facts, BoardCardRunSummary? live)
    {
        var at = At(CardStatusWord.Running, CardStatusTone.Active, "Running", live, facts.ChangedAt);
        return at.Stage is { } stage ? at with { Line = Line(StepOf(at) is { } of ? $"{stage} · {of}" : stage) } : at;
    }

    private static CardStatus Waiting(CardFacts facts, BoardCardRunSummary live)
    {
        var at = At(CardStatusWord.Waiting, CardStatusTone.Quiet, "Waiting", live, facts.ChangedAt);
        return at.Stage is { } stage ? at with { Line = Line($"Waiting · {stage}") } : at;
    }

    // rows 8 to 11: nothing runs and nothing waits
    private static CardStatus Resting(CardFacts facts)
    {
        var at = facts.Run?.EndedAt ?? facts.ChangedAt;
        if (facts.Finished)
        {
            return facts switch
            {
                { Shipped: true } => New(CardStatusWord.Shipped, CardStatusTone.Ok, "Shipped", facts.ChangedAt),
                { Merged: true } => New(CardStatusWord.Merged, CardStatusTone.Quiet, "Merged · not shipped yet", facts.ChangedAt),
                _ => New(CardStatusWord.Done, CardStatusTone.Quiet, "Done", facts.ChangedAt),
            };
        }

        if (facts.Run is { } failed && Is(failed, WorkflowRunStatus.Failed))
        {
            return New(CardStatusWord.Stopped, CardStatusTone.Failed, $"Stopped · {failed.CurrentStepTitle ?? failed.Workflow} failed", at);
        }

        return New(CardStatusWord.Idle, CardStatusTone.Quiet, facts.Run is { } last ? $"Idle · last: {LastStep(last)}, {Ended(last)}" : "Idle", at);
    }

    // why: the step says more on the card than the question, which the panel shows in full; with no step, the question is the line
    private static CardStatus NeedsYou(CardFacts facts, BoardCardRunSummary? live)
    {
        var at = At(CardStatusWord.NeedsYou, CardStatusTone.Waiting, "Needs you", live, facts.ChangedAt) with { NeedsYou = true };
        if (StepOf(at) is { } of)
        {
            return at with { Line = $"Needs you · {of}" };
        }

        return live?.WaitingQuestion is { } question ? at with { Line = Line($"Needs you · {question}") } : at;
    }

    // a live state with its start and its place in the workflow, as far as the run says them
    private static CardStatus At(CardStatusWord word, CardStatusTone tone, string line, BoardCardRunSummary? live, DateTimeOffset changed)
    {
        var since = live?.CurrentStepStartedAt ?? (live is { StartedAt: var started } && started != default ? started : changed);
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

    private static string Ended(BoardCardRunSummary run) => Is(run, WorkflowRunStatus.Cancelled) ? "cancelled" : "done";

    private static bool Is(BoardCardRunSummary run, WorkflowRunStatus status) => string.Equals(run.Status, RunWords.Of(status), StringComparison.Ordinal);

    private static bool IsStarted(BoardCardRunSummary? run) => run is not null && (Is(run, WorkflowRunStatus.Running) || Is(run, WorkflowRunStatus.Queued));

    private static CardStatus New(CardStatusWord word, CardStatusTone tone, string line, DateTimeOffset since) => new(word, tone, Line(line), since, NeedsYou: false);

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

        var line = clean.ToString().TrimEnd();
        if (line.Length <= LineMax)
        {
            return line;
        }

        var cut = char.IsHighSurrogate(line[LineMax - 2]) ? LineMax - 2 : LineMax - 1;
        return line[..cut] + "…";
    }
}
