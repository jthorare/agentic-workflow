namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What the card was last drawn from (<see cref="BoardCardViewModel"/>, continued; issue 5997), so a re-read that changed nothing on it draws nothing.</summary>
internal sealed partial class BoardCardViewModel
{
    private BoardCardQuickActionContext _quickActionContext = BoardCardQuickActionContext.Empty;

    /// <summary>The signature of the answer the card was last drawn from; null after a change made only in the app, so the next answer draws the card again.</summary>
    internal string? DrawnAs { get; set; }

    /// <summary>Updates the board context (columns, bindings, active workflows) and refreshes resolved quick actions.</summary>
    /// <param name="context">The board's latest quick-action context.</param>
    internal void SetQuickActionContext(BoardCardQuickActionContext context)
    {
        if (!ReferenceEquals(context, _quickActionContext))
        {
            _quickActionContext = context;
            RefreshQuickAction();
        }
    }
}
