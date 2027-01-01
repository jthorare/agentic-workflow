namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The web page of the card's GitHub issue (<see cref="BoardCardViewModel"/>, continued; issue 7160). The card holds only a key such as 'GH-34', which means an issue of the board's repository.</summary>
internal sealed partial class BoardCardViewModel
{
    private string? _repo;

    /// <summary>The issue's page on GitHub; null for a card with no issue, another tracker's key, and a board with no repository.</summary>
    public Uri? IssueLink => HasIssue && DisplayIssueTag.StartsWith('#') ? BoardText.GitHubLink(_repo + DisplayIssueTag, "issues") : null;

    /// <summary>True when the issue can be opened.</summary>
    public bool CanOpenIssue => IssueLink is not null;

    /// <summary>True when the issue is only text, with no page to open.</summary>
    public bool ShowsIssueText => HasIssue && !CanOpenIssue;

    /// <summary>What the arrow in the card's corner opens: the pull request, or the issue of a card that has none.</summary>
    public Uri? CornerLink => Link ?? IssueLink;

    /// <summary>True when the card draws the arrow.</summary>
    public bool HasCornerLink => CornerLink is not null;

    /// <summary>What the arrow opens, in words.</summary>
    public string CornerLinkText => Link is null ? OpenIssueName : OpenLinkText;

    /// <summary>True when the card draws its number as a link of its own: the arrow in the corner is taken by the pull request.</summary>
    public bool ShowsCardIssueLink => Link is not null && CanOpenIssue;

    /// <summary>True when the line under the title has something to show.</summary>
    public bool ShowsPrLine => ShowsPr || ShowsCardIssueLink;

    /// <summary>The number behind the card's title; empty when the number is a link of its own.</summary>
    public string CardIssueTag => ShowsCardIssueLink ? string.Empty : DisplayIssueTag;

    /// <summary>The issue number as a link.</summary>
    public string IssueLinkText => DisplayIssueTag + " ↗";

    /// <summary>What that link opens, in words.</summary>
    public string OpenIssueName => Labels.BoardOpenIssueName(DisplayIssueTag, IssueLink);

    /// <summary>Tells the card which repository its board is for. The board's repository can change while the card doesn't.</summary>
    /// <param name="repo">The repository ('owner/name'), or null.</param>
    internal void SetRepo(string? repo)
    {
        if (string.Equals(_repo, repo, StringComparison.Ordinal))
        {
            return;
        }

        _repo = repo;
        RaiseComputed();
        RefreshQuickAction();
    }

    /// <summary>Opens what the arrow in the card's corner stands for.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the system took the link.</returns>
    internal Task<bool> OpenCornerLink(CancellationToken cancellationToken) => Open(CornerLink, cancellationToken);

    /// <summary>Opens the card's issue in the browser.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the system took the link.</returns>
    internal Task<bool> OpenIssue(CancellationToken cancellationToken) => Open(IssueLink, cancellationToken);
}
