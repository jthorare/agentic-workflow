namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One step in a Clawban card's 4-stage lifecycle rail: Todo · Agent · PR · Merged.</summary>
/// <param name="Label">The stage name (e.g. Todo, Agent, PR, Merged).</param>
/// <param name="Glyph">The compact visual indicator (●, ◌, ○, ✕, ?) paired with words so no state relies on color alone.</param>
/// <param name="State">The visual state driving color and weight.</param>
/// <param name="ShowSeparator">True for stages after the first, drawing the middle dot separator.</param>
internal sealed record BoardLifecycleStage(string Label, string Glyph, BoardStageState State, bool ShowSeparator)
{
    /// <summary>True when this stage is finished (green filled dot).</summary>
    public bool IsDone => State == BoardStageState.Done;

    /// <summary>True when this stage is open/ready (green ring).</summary>
    public bool IsOpen => State == BoardStageState.Open;

    /// <summary>True when an agent is actively running this stage (blue).</summary>
    public bool IsActive => State == BoardStageState.Active;

    /// <summary>True when this stage needs the owner (amber).</summary>
    public bool IsWaiting => State == BoardStageState.Waiting;

    /// <summary>True when this stage failed (red).</summary>
    public bool IsFailed => State == BoardStageState.Failed;

    /// <summary>True when this stage is done and merged (purple accent for merged PR).</summary>
    public bool IsMerged => State == BoardStageState.Merged;

    /// <summary>Why the step has no answer; null when it has one.</summary>
    public string? Tip => State == BoardStageState.Unknown ? Labels.BoardMergeNotKnown : null;

    /// <summary>The step's accessible name: its label, then its state in words, or why it has none.</summary>
    public string Name => $"{Label}: {Word(State)}";

    /// <summary>Computes the 4-stage lifecycle rail for a card from what is known about it. The column alone says only that the card left Todo (issue 6340).</summary>
    internal static IReadOnlyList<BoardLifecycleStage> Build(BoardCardViewModel card, bool isDraft)
    {
        var started = card.IsDoneColumn || card.HadAgent || card.IsStarting || card.ShowsPr;
        return
        [
            Stage("Todo", started ? BoardStageState.Done : BoardStageState.Open, sep: false),
            Stage("Agent", AgentState(card), sep: true),
            Stage("PR", PrState(card, isDraft), sep: true),
            Stage("Merged", MergedState(card), sep: true),
        ];
    }

    private static BoardStageState AgentState(BoardCardViewModel card)
    {
        if (!card.HadAgent && !card.IsStarting)
        {
            return BoardStageState.Pending;
        }

        if (card.HadAgent && (card.IsDoneColumn || card.ShowsPr))
        {
            return BoardStageState.Done;
        }

        return card.IsFailed ? BoardStageState.Failed
            : card.IsWaiting ? BoardStageState.Waiting
            : card.IsActive ? BoardStageState.Active
            : IsAgentDone(card) ? BoardStageState.Done
            : BoardStageState.Open;
    }

    // why: a run that did not do the work leaves the step open (issue 6358)
    private static bool IsAgentDone(BoardCardViewModel card) => card.IsAgentGone && !card.EndedUndone;

    private static BoardStageState PrState(BoardCardViewModel card, bool isDraft)
    {
        if (card.IsPrMerged)
        {
            return BoardStageState.Merged;
        }

        if (!card.HasPr)
        {
            return card.ShowsPr ? BoardStageState.Done : BoardStageState.Pending;
        }

        if (card.IsFailed)
        {
            return BoardStageState.Failed;
        }

        if (card.IsWaiting)
        {
            return BoardStageState.Waiting;
        }

        return isDraft ? BoardStageState.Pending : BoardStageState.Open;
    }

    private static BoardStageState MergedState(BoardCardViewModel card) =>
        card.IsPrMerged ? BoardStageState.Done
        : card.IsMergeNotKnown ? BoardStageState.Unknown
        : BoardStageState.Pending;

    private static string Word(BoardStageState state) => state switch
    {
        BoardStageState.Done or BoardStageState.Merged => "done",
        BoardStageState.Open => "open",
        BoardStageState.Active => "running",
        BoardStageState.Waiting => "waiting for you",
        BoardStageState.Failed => "failed",
        BoardStageState.Unknown => Labels.BoardMergeNotKnown,
        BoardStageState.Pending => "not reached",
        _ => "not reached",
    };

    private static BoardLifecycleStage Stage(string label, BoardStageState state, bool sep) =>
        new(
            label,
            state switch
            {
                BoardStageState.Done or BoardStageState.Merged or BoardStageState.Waiting => "●",
                BoardStageState.Active => "◌",
                BoardStageState.Failed => "✕",
                BoardStageState.Unknown => "?",
                BoardStageState.Pending or BoardStageState.Open => "○",
                _ => "○",
            },
            state,
            sep);
}
