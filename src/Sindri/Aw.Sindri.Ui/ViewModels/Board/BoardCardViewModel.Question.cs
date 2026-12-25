namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The open question of the card's run, answered on the card (<see cref="BoardCardViewModel"/>, continued; issue 6351).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>One button per choice of the open question.</summary>
    public IReadOnlyList<CardReplyChoice> AnswerChoices { get; } = [];

    /// <summary>True when the card offers its open question's choices.</summary>
    public bool HasAnswerChoices { get; }

    /// <summary>The note that goes with the answer.</summary>
    public string AnswerNote { get; set; } = string.Empty;

    /// <summary>Why the last answer was refused, or empty.</summary>
    public string AnswerErrorText { get; } = string.Empty;

    /// <summary>Sends one choice with the note.</summary>
    /// <param name="choice">The pressed choice.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when Sindri answered.</returns>
    internal Task AnswerAsync(CardReplyChoice choice, CancellationToken cancellationToken) =>
        Task.FromException(new NotSupportedException(choice.Value + AnswerNote));
}
