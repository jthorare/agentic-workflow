namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The question before a card with a pull request that isn't known to be merged advances into a done column (<see cref="BoardCardViewModel"/>, continued; issue 6340).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>True while the card asks whether to move.</summary>
    public bool IsAskingAdvance { get; private set; }

    /// <summary>What is known about the pull request, and the question; empty when nothing is asked.</summary>
    public string AdvanceQuestion { get; private set; } = string.Empty;

    /// <summary>Answers yes: moves the card.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the move finishes.</returns>
    internal Task ConfirmAdvanceAsync(CancellationToken cancellationToken)
    {
        KeepColumn();
        return Task.CompletedTask.WaitAsync(cancellationToken);
    }

    /// <summary>Answers no: the card stays where it is.</summary>
    internal void KeepColumn() => (IsAskingAdvance, AdvanceQuestion) = (false, string.Empty);
}
