namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The web page of the card's GitHub issue (<see cref="BoardCardViewModel"/>, continued; issue 7160).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>The issue's page on GitHub, or null.</summary>
    public Uri? IssueLink { get; private set; }

    /// <summary>What the arrow in the card's corner opens.</summary>
    public Uri? CornerLink => Link;

    /// <summary>Opens what the arrow in the card's corner stands for.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the system took the link.</returns>
    internal Task<bool> OpenCornerLink(CancellationToken cancellationToken) => OpenLink(cancellationToken);

    /// <summary>Opens the card's issue in the browser.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the system took the link.</returns>
    internal Task<bool> OpenIssue(CancellationToken cancellationToken) => OpenLink(cancellationToken);
}
