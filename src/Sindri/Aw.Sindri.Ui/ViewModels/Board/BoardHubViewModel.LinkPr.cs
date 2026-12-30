using System.Text.RegularExpressions;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The "Pull request" box of the Card Detail Panel (<see cref="BoardHubViewModel"/>, continued): a typed reference, address or number links the card to its pull request (issue 6316).</summary>
internal sealed partial class BoardHubViewModel
{
    // the repo's form is the server's (BoardPr); the patterns are NonBacktracking with no clock (#5671)
    private const string PrRepo = "(?<repo>[A-Za-z0-9][A-Za-z0-9._-]{0,99}/[A-Za-z0-9._-]{1,100})";
    private const string PrNumber = "(?<number>[1-9][0-9]{0,8})";
    private const RegexOptions PrOptions = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking;

    private string _refusedPr = string.Empty;   // the pull request that the note says a send didn't link; empty for any other note

    /// <summary>What is typed or pasted. A change takes the note away.</summary>
    public string PrDraft
    {
        get;
        set
        {
            if (!string.Equals(field, value, StringComparison.Ordinal))
            {
                Set(ref field, value);
                PrNote = string.Empty;
                Changed(nameof(CanLinkPr));
            }
        }
    } = string.Empty;

    /// <summary>What came of the last link: why it didn't happen, or that it did.</summary>
    public string PrNote { get; private set { Set(ref field, value); Changed(nameof(HasPrNote)); } } = string.Empty;

    /// <summary>True when the note says why nothing was linked, which is drawn in red.</summary>
    public bool IsPrRefused { get; private set => Set(ref field, value); }

    /// <summary>True when there is a note to show.</summary>
    public bool HasPrNote => PrNote.Length > 0;

    /// <summary>True for a stored card with no pull request yet.</summary>
    public bool ShowLinkPr => IsStoredCard && SelectedCard is { ShowsPr: false };

    /// <summary>Why the cards of this board get no pull request while Sindri does not look for any from the branches of its repo; empty otherwise. The head and a card's Details show it.</summary>
    public string PullsSkipped { get; private set { Set(ref field, value); Changed(nameof(HasPullsSkipped)); } } = string.Empty;

    /// <summary>True when there is such a line.</summary>
    public bool HasPullsSkipped => PullsSkipped.Length > 0;

    /// <summary>True while the selected card's link is on its way.</summary>
    public bool IsSendingPr => SelectedCard is { } card && _linking.Contains((card.Id, "pr"));

    /// <summary>True when there is something to link.</summary>
    public bool CanLinkPr => !IsSendingPr && !string.IsNullOrWhiteSpace(PrDraft);

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The box's heading.</summary>
    public string DetailPrTitle => Labels.BoardDetailPr;

    /// <summary>The field's accessible name.</summary>
    public string DetailPrName => Labels.BoardDetailPrName;

    /// <summary>The field's placeholder.</summary>
    public string DetailPrPrompt => Labels.BoardDetailPrPrompt;

    /// <summary>The button.</summary>
    public string DetailPrLinkText => Labels.BoardDetailPrLink;
#pragma warning restore CA1822, MA0041

    private static Regex PrReference { get; } = new($@"^{PrRepo}#{PrNumber}\z", PrOptions, Regex.InfiniteMatchTimeout);

    private static Regex PrAddress { get; } = new($@"^((?i:https?)://)?(?i:(www\.)?github\.com)/{PrRepo}/pull/{PrNumber}([/?#].*)?\z", PrOptions, Regex.InfiniteMatchTimeout);

    private static Regex PrOfBoard { get; } = new($@"^#?{PrNumber}\z", PrOptions, Regex.InfiniteMatchTimeout);

    /// <summary>Links the selected card to the typed pull request as its primary one and reads the board again.</summary>
    internal async Task LinkPr(CancellationToken cancellationToken)
    {
        if (!CanLinkPr || !ShowLinkPr || SelectedCard is not { } card)
        {
            return;
        }

        var (reference, unread) = ReadPr(BoardText.Clean(PrDraft));
        if (reference is null)
        {
            SayAboutPr(unread, refused: true);
            return;
        }

        // the version makes Sindri refuse when somebody else changed the card, so their pull request is not replaced unseen
        var link = new LinkBoardCardBody(card.Id, "pr", reference, Primary: true, Version: card.Version > 0 ? card.Version : null);
        var row = new LinkRowCallbacks(() => Changed(nameof(IsSendingPr), nameof(CanLinkPr)), note => SayAboutPr(note, refused: true, sent: reference), ShowPrLinked, ShowsPullRequest, () => ShowLinkPr);
        await SendLink(link, row, cancellationToken).ConfigureAwait(true);
    }

    // the note is seen until a read draws the pull request and the row goes; it stays when that read fails
    private void ShowPrLinked()
    {
        ClearPrDraft();
        if (ShowLinkPr)
        {
            SayAboutPr(Labels.BoardDetailPrLinked, refused: false);
        }
    }

    // a read that draws a pull request empties the row, so nothing old stands there when the link is removed later;
    // a refusal in the row moves to the card first, or a newer read would take it away unread
    private void RefreshLinkPr()
    {
        if (ShowLinkPr)
        {
            Changed(nameof(ShowLinkPr));
        }
        else
        {
            if (HasPrNote && _refusedPr.Length > 0 && SelectedCard is { } card && !ShowsPullRequest(card, _refusedPr))
            {
                card.ShowProblem(PrNote);
            }

            ClearPrDraft();
        }
    }

    // Sindri stores the repository's name in lower case
    private static bool ShowsPullRequest(BoardCardViewModel card, string reference) => string.Equals(card.PrimaryPr, reference, StringComparison.OrdinalIgnoreCase);

    private void SayAboutPr(string note, bool refused, string sent = "") => (_refusedPr, IsPrRefused, PrNote) = (sent, refused, note);

    private void ClearPrDraft()
    {
        (PrDraft, PrNote) = (string.Empty, string.Empty);
        Changed(nameof(ShowLinkPr), nameof(IsSendingPr), nameof(CanLinkPr));
    }

    // 'owner/name#42', or null and the sentence that says why the text can't be read
    private (string? Reference, string Unread) ReadPr(string typed)
    {
        if (PrOfBoard.Match(typed) is { Success: true } number)
        {
            return string.IsNullOrEmpty(Repo) ? (null, Labels.BoardDetailPrNoRepo) : ($"{Repo}#{number.Groups["number"].Value}", string.Empty);
        }

        var whole = PrReference.Match(typed) is { Success: true } reference ? reference : PrAddress.Match(typed);
        return whole.Success ? ($"{whole.Groups["repo"].Value}#{whole.Groups["number"].Value}", string.Empty) : (null, Labels.BoardDetailPrUnread);
    }
}
