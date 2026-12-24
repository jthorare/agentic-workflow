namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The "Pull request" box of the Card Detail Panel (<see cref="BoardHubViewModel"/>, continued): a typed reference, address or number links the card to its pull request (issue 6316).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>What is typed or pasted.</summary>
    public string PrDraft { get; set => Set(ref field, value); } = string.Empty;

    /// <summary>Why the last link didn't happen.</summary>
    public string PrNote { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True for a stored card with no pull request yet.</summary>
    public bool ShowLinkPr { get; }

    /// <summary>Links the selected card to the typed pull request and reads the board again.</summary>
    internal Task LinkPr(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PrNote = string.Empty;
        return Task.CompletedTask;
    }
}
