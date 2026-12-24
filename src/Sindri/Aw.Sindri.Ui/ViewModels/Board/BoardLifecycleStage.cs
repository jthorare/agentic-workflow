namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One step in a Clawban card's 4-stage lifecycle rail: Todo · Agent · PR · Merged.</summary>
/// <param name="Label">The stage name (e.g. Todo, Agent, PR, Merged).</param>
/// <param name="Glyph">The compact visual indicator (●, ◌, ○, ✕) paired with words so no state relies on color alone.</param>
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

    /// <summary>Computes the 4-stage lifecycle rail for a card.</summary>
    internal static IReadOnlyList<BoardLifecycleStage> Build(BoardCardViewModel card, bool isDraft)
    {
        var hasSession = card.SessionCount > 0 || card.IsStarting;
        var todo = card.IsDoneColumn || hasSession || card.ShowsPr ? BoardStageState.Done : BoardStageState.Open;
        var agent = AgentState(card, hasSession);
        var pr = PrState(card, isDraft);
        var merged = card.IsDoneColumn ? BoardStageState.Done : BoardStageState.Pending;

        return
        [
            Stage("Todo", todo, sep: false),
            Stage("Agent", agent, sep: true),
            Stage("PR", pr, sep: true),
            Stage("Merged", merged, sep: true),
        ];
    }

    private static BoardStageState AgentState(BoardCardViewModel card, bool hasSession)
    {
        if (!hasSession)
        {
            return card.ShowsPr || card.IsDoneColumn ? BoardStageState.Done : BoardStageState.Pending;
        }

        if (card.IsDoneColumn || card.ShowsPr)
        {
            return BoardStageState.Done;
        }

        return card.IsFailed ? BoardStageState.Failed : card.IsWaiting ? BoardStageState.Waiting : card.IsActive ? BoardStageState.Active : BoardStageState.Open;
    }

    private static BoardStageState PrState(BoardCardViewModel card, bool isDraft)
    {
        if (!card.ShowsPr)
        {
            return card.IsDoneColumn ? BoardStageState.Merged : BoardStageState.Pending;
        }

        if (card.IsFailed)
        {
            return BoardStageState.Failed;
        }

        if (card.IsWaiting)
        {
            return BoardStageState.Waiting;
        }

        return card.IsDoneColumn ? BoardStageState.Merged : isDraft ? BoardStageState.Pending : BoardStageState.Open;
    }

    private static BoardLifecycleStage Stage(string label, BoardStageState state, bool sep) =>
        new(
            label,
            state switch
            {
                BoardStageState.Done or BoardStageState.Merged or BoardStageState.Waiting => "●",
                BoardStageState.Active => "◌",
                BoardStageState.Failed => "✕",
                BoardStageState.Pending or BoardStageState.Open => "○",
                _ => "○",
            },
            state,
            sep);
}
