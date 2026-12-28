namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The main button of a card whose pull request is merged (<see cref="BoardCardViewModel"/>, continued; issue 7012).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>True when the rail's Start or Resume is not the filled button: the card is finished, or its main button finishes it.</summary>
    public bool IsRailSecond => OffersFinish || BoardCardQuickActionResolver.IsFinished(this, _quickActionContext.Columns);

    // the main button moves merged work to the finished column
    private bool OffersFinish => IsPrMerged && PrimaryQuickAction?.Kind == BoardCardQuickActionKind.MoveToColumn;

    /// <summary>True while Hands-off pauses the main button; it never pauses the move of merged work, which only a person's press makes.</summary>
    public bool IsQuickActionPaused => IsHandsOff && !OffersFinish;

    /// <summary>False while a Start is under way, and once Sindri took one.</summary>
    internal bool CanWake => CanStart && !HasStartResult;

    // why: not RunQuickActionAsync, whose button says "Running…": a busy Resume keeps its word
    private Task WakeAsync(CancellationToken cancellationToken) =>
        CanWake ? Start(cancellationToken, resumes: AgentEnded && !ConversationLost) : Task.CompletedTask;
}
