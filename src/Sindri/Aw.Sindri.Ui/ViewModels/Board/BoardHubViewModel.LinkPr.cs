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

    private bool _linkingPr;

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

    /// <summary>Why the last link didn't happen.</summary>
    public string PrNote { get; private set { Set(ref field, value); Changed(nameof(HasPrNote)); } } = string.Empty;

    /// <summary>True when there is a note to show.</summary>
    public bool HasPrNote => PrNote.Length > 0;

    /// <summary>True for a stored card with no pull request yet.</summary>
    public bool ShowLinkPr => IsStoredCard && SelectedCard is { ShowsPr: false };

    /// <summary>True when there is something to link.</summary>
    public bool CanLinkPr => !string.IsNullOrWhiteSpace(PrDraft);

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
        if (_linkingPr || !CanLinkPr || !ShowLinkPr || _url is not { } url || SelectedCard is not { } card)
        {
            return;
        }

        var (reference, unread) = ReadPr(BoardText.Clean(PrDraft));
        if (reference is null)
        {
            PrNote = unread;
            return;
        }

        _linkingPr = true;
        try
        {
            await SendPr(url, card, reference, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _linkingPr = false;
        }
    }

    private async Task SendPr(Uri url, BoardCardViewModel card, string reference, CancellationToken cancellationToken)
    {
        var linked = await _api.LinkBoardCard(url, new LinkBoardCardBody(card.Id, "pr", reference, Primary: true), cancellationToken).ConfigureAwait(true);
        var stillOpen = ReferenceEquals(SelectedCard, card);   // another card's text and note are not this answer's
        if (linked.IsSuccess)
        {
            if (stillOpen)
            {
                ClearPrDraft();
            }

            await Refresh(url, cancellationToken).ConfigureAwait(true);
        }
        else if (stillOpen)
        {
            PrNote = BoardText.Clean(linked.Error.Message);
        }
    }

    private void ClearPrDraft()
    {
        (PrDraft, PrNote) = (string.Empty, string.Empty);
        Changed(nameof(ShowLinkPr));
    }

    // 'owner/name#42', or null and the sentence that says why the text can't be read
    private (string? Reference, string Unread) ReadPr(string typed)
    {
        if (PrOfBoard.Match(typed) is { Success: true } number)
        {
            return string.IsNullOrEmpty(_boardRepo) ? (null, Labels.BoardDetailPrNoRepo) : ($"{_boardRepo}#{number.Groups["number"].Value}", string.Empty);
        }

        var whole = PrReference.Match(typed) is { Success: true } reference ? reference : PrAddress.Match(typed);
        return whole.Success ? ($"{whole.Groups["repo"].Value}#{whole.Groups["number"].Value}", string.Empty) : (null, Labels.BoardDetailPrUnread);
    }
}
