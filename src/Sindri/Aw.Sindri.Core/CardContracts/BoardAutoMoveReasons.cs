namespace Aw.Sindri.Core.CardContracts;

/// <summary>The decisions of Auto-move (issue 5567) and what the card says about the ones a person wants to know.</summary>
public static class BoardAutoMoveReasons
{
    /// <summary>The card was moved.</summary>
    public const string Moved = "moved";

    /// <summary>The run failed, was cancelled or timed out.</summary>
    public const string RunNotSucceeded = "run-not-succeeded";

    /// <summary>The board's Auto-move is off.</summary>
    public const string AutoMoveOff = "auto-move-off";

    /// <summary>The binding was edited, paused, disabled or deleted after it started the run.</summary>
    public const string BindingChanged = "binding-changed";

    /// <summary>A person moved or reopened the card after the run started, also when they put it back.</summary>
    public const string MovedByPerson = "moved-by-person";

    /// <summary>Something other than a person moved or reopened the card after the run started.</summary>
    public const string MovedMeanwhile = "moved-meanwhile";

    /// <summary>Another workflow run moved the card first, for example the other workflow of the same column.</summary>
    public const string MovedByWorkflow = "moved-by-workflow";

    /// <summary>The card is hands-off, or was for a while during the run.</summary>
    public const string HandsOff = "hands-off";

    /// <summary>The card already entered the column on its own as often as it may (once, or the rule's maxAutoEntries) since a person last moved it.</summary>
    public const string ChainStopped = "chain-stopped";

    /// <summary>The card is already in the outcome column.</summary>
    public const string AlreadyThere = "already-there";

    /// <summary>The card is gone or archived.</summary>
    public const string CardGone = "card-gone";

    /// <summary>A step of the run reported done without code, so the card waits for a person to move it.</summary>
    public const string DoneWithoutCode = "done-without-code";

    /// <summary>The run says it stopped or had nothing to do, so the card waits.</summary>
    public const string NotDone = "not-done";

    /// <summary>The card got its pull request and the board's Auto-move is off (issue 6750): unlike <see cref="AutoMoveOff"/> the card says so.</summary>
    public const string PullRequestOpen = "pull-request-open";

    /// <summary>The card got a pull request that was already old when it was found (issue 6750): Sindri moves no card for it.</summary>
    public const string PullRequestOld = "pull-request-old";

    /// <summary>The card's pull request merged and the board's Auto-move is off (issue 6811).</summary>
    public const string PullRequestMerged = "pull-request-merged";

    /// <summary>The column's workflow runs for another card and its spec lets no run wait (issue 6927).</summary>
    public const string WorkflowBusy = "workflow-busy";

    /// <summary>The rule of a waiting card was paused, changed or removed before its turn (issue 6927).</summary>
    public const string RuleStopped = "rule-stopped";

    /// <summary>The card's pull request is red and its base branch fails the same checks, so its agent was not woken (issue 6950).</summary>
    public const string MainRed = "main-red";

    /// <summary>The base branch no longer fails the same checks, so the card's agent was told (issue 6950).</summary>
    public const string MainRedOver = "main-red-over";

    /// <summary>The base branch still failed the same checks when the run stopped asking, so nobody was told for the commit (issue 6950).</summary>
    public const string MainRedGaveUp = "main-red-gave-up";

    /// <summary>The line about the base branch is about an older commit, so the card drops it (issue 6986). It shows nothing.</summary>
    public const string MainRedCleared = "main-red-cleared";

    /// <summary>A column's skill was refused; the decision's detail says why.</summary>
    public const string SkillNotSent = "skill-not-sent";

    /// <summary>Not a decision: where the card stands in its column's skills.</summary>
    public const string ColumnSkill = "column-skill";

    /// <summary>The agent's word on its column's skill leads to no other column, so the card waits; the decision's detail says why.</summary>
    public const string OutcomeStays = "column-outcome";

    /// <summary>The column's workflow asked for its skills, so the first one went out. It shows nothing: the skill's own line says it.</summary>
    public const string NeedsSkill = "needs-skill";

    /// <summary>What the card shows for a decision, or null when there is nothing a person waits for (it moved, Auto-move is off, the card is gone or already there).</summary>
    /// <param name="reason">The decision.</param>
    /// <param name="column">The column the card would have moved to, or entered.</param>
    /// <param name="detail">Why a column's skill was not sent, the commit of the base branch that fails the same checks, or how often the card went through a column that lets it in more than once.</param>
    /// <returns>One sentence, or null.</returns>
    public static string? Text(string reason, string? column, string? detail = null) => reason switch
    {
        MovedByPerson => $"Auto-move left this card here: it was moved by hand while its workflow ran{Instead(column)}.",
        MovedMeanwhile => $"Auto-move left this card here: something else moved it while its workflow ran{Instead(column)}.",
        MovedByWorkflow => $"Auto-move left this card here: another workflow moved it while its own ran{Instead(column)}.",
        HandsOff => $"Auto-move left this card here: it was hands-off while its workflow ran{Instead(column)}.",
        DoneWithoutCode => "Done without code: the run finished without a pull request, so this card stayed here. Open the run for the summary, then move it by hand.",
        NotDone => "Auto-move left this card here: its workflow ended without doing the work. Open the run for why.",
        BindingChanged => "Auto-move left this card here: the column's workflow binding changed while its workflow ran.",
        PullRequestOpen => $"Its pull request is open. Auto-move is off for this board, so this card didn't go to {column}.",
        PullRequestMerged => $"Its pull request is merged. Auto-move is off for this board, so this card didn't go to {column}.",
        PullRequestOld => $"Auto-move left this card here: its pull request was opened more than a day ago{Instead(column)}.",
        MainRed => detail is null ? "The base branch fails the same checks, so this waits for it." : $"The base branch fails the same checks (commit {detail}), so this waits for it.",
        MainRedGaveUp => "The checks are red and the base branch fails the same ones; nobody was told for this commit.",
        MainRedOver => "The base branch no longer fails the same checks, so the card's agent was told.",
        ChainStopped => $"Auto-move stopped: this card already went through {column} {(detail is null ? string.Empty : detail + " times ")}on its own since a person last moved it. Move it by hand to start again.",
        RuleStopped => $"Not started: this column's rule was paused or changed while the card waited. When the rule is on, move this card out of {column} and back.",
        WorkflowBusy => $"Not started: this column's workflow is busy with another card. When it is done, move this card out of {column} and back.",
        SkillNotSent => detail is null ? null : $"The column's skill was not sent. {detail}",
        OutcomeStays => detail,
        _ => null,
    };

    private static string Instead(string? column) => column is null ? string.Empty : $", so it didn't go to {column}";
}
