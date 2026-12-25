using System.Text.RegularExpressions;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The "GitHub issue" box of the Card Detail Panel (<see cref="BoardHubViewModel"/>, continued): a pasted issue link or '#number' links the card to it (issue 5809).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>The repository of the board last read ('owner/name'); null before one.</summary>
    internal string? Repo { get; private set; }

    /// <summary>What is typed or pasted.</summary>
    public string IssueDraft { get; set { Set(ref field, value); Changed(nameof(CanLinkIssue)); } } = string.Empty;

    /// <summary>Why the last link didn't happen.</summary>
    public string IssueNote { get; private set { Set(ref field, value); Changed(nameof(HasIssueNote)); } } = string.Empty;

    /// <summary>True when there is a note to show.</summary>
    public bool HasIssueNote => IssueNote.Length > 0;

    /// <summary>True for a stored card with no issue yet.</summary>
    public bool ShowLinkIssue => SelectedCard is { HasIssue: false } card && card.Id.StartsWith("crd_", StringComparison.Ordinal);

    /// <summary>True when there is something to link.</summary>
    public bool CanLinkIssue => !string.IsNullOrWhiteSpace(IssueDraft);

    private void ClearIssueDraft()
    {
        (IssueDraft, IssueNote) = (string.Empty, string.Empty);
        Changed(nameof(ShowLinkIssue));
    }

    /// <summary>Links the selected card to the typed issue and reads the board again.</summary>
    internal async Task LinkIssue(CancellationToken cancellationToken)
    {
        if (!CanLinkIssue || !ShowLinkIssue || _url is not { } url || SelectedCard?.Id is not { } card)
        {
            return;
        }

        var typed = IssueDraft.Trim();
        var number = TypedIssueNumber.Match(typed);
        if (number.Success && Repo is null)
        {
            IssueNote = "This board names no repository: paste the issue's link.";
            return;
        }

        var reference = number.Success ? $"https://github.com/{Repo}/issues/{number.Groups["number"].Value}" : typed;
        var linked = await _api.LinkBoardCard(url, new LinkBoardCardBody(card, "evidence", reference), cancellationToken).ConfigureAwait(true);
        if (linked.IsError)
        {
            IssueNote = BoardText.Clean(linked.Error.Message);
            return;
        }

        ClearIssueDraft();
        await Refresh(url, cancellationToken).ConfigureAwait(true);
        Changed(nameof(ShowLinkIssue));
    }

    // NonBacktracking with no clock (#5671)
    private static Regex TypedIssueNumber { get; } = new(@"^#?(?<number>\d{1,9})$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking, Regex.InfiniteMatchTimeout);
}
