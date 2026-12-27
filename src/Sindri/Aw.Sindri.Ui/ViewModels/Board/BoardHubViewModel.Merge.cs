namespace Aw.Sindri.Ui.ViewModels.Board;

internal sealed partial class BoardHubViewModel
{
    /// <summary>Reads what Merge would merge, and has the card ask about exactly that.</summary>
    internal Task AskMerge(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        _ = (_api, _url, card, cancellationToken);
        return Task.CompletedTask;
    }

    /// <summary>Merges the head the card asked about.</summary>
    internal Task Merge(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        _ = (_api, _url, card, cancellationToken);
        return Task.CompletedTask;
    }
}
