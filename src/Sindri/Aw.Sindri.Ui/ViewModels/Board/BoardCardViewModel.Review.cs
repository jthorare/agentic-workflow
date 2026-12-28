namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>"Review" on the card (<see cref="BoardCardViewModel"/>, continued; issue 7055): it opens Sindri's page of the pull request and says what the newest review found.</summary>
internal sealed partial class BoardCardViewModel
{
    private bool _askingPulls;

    /// <summary>True when the card has a pull request to review: an open one, or a linked one that nobody knows to be over.</summary>
    public bool ShowsReview => HasPr || (IsMergeNotKnown && !IsDoneColumn);

    /// <summary>The blue button: "Review", "Review · running" or "Review · 3 findings".</summary>
    public string ReviewText => Labels.BoardReviewButton(ReviewNote);

    /// <summary>The button's accessible name: "Review #42, 3 findings".</summary>
    public string ReviewName => Labels.BoardReviewName(PrNumberText, ReviewNote);

    /// <summary>The card's pull request as 'owner/name#42'; empty without one.</summary>
    internal string PullReference => _pr?.Pr ?? PrimaryPr;

    private string ReviewNote { get; set; } = string.Empty;

    /// <summary>Shows what became of the newest review of the card's pull request.</summary>
    /// <param name="note">"running", "3 findings"; empty when there is none.</param>
    internal void ShowReview(string note)
    {
        if (string.Equals(ReviewNote, note, StringComparison.Ordinal))
        {
            return;
        }

        ReviewNote = note;
        OnChanged(nameof(ReviewText));
        OnChanged(nameof(ReviewName));
    }

    /// <summary>"Review" was pressed: opens the page of the card's only pull request, or gives back the ones to pick from.</summary>
    /// <param name="cancellationToken">Cancels the read of the card's links.</param>
    /// <returns>The pull requests to pick from; empty when there is nothing to pick.</returns>
    internal async Task<IReadOnlyList<string>> Review(CancellationToken cancellationToken)
    {
        if (_askingPulls)
        {
            return [];
        }

        _askingPulls = true;
        try
        {
            var pulls = _ports.ReadPulls is { } read ? await read(this, cancellationToken).ConfigureAwait(true) : [];
            if (pulls.Count > 1)
            {
                return pulls;
            }

            ReviewPull(pulls is [var only] ? only : PullReference);
            return [];
        }
        finally
        {
            _askingPulls = false;
        }
    }

    /// <summary>Opens Sindri's page of one pull request of the card.</summary>
    /// <param name="pull">'owner/name#42'.</param>
    internal void ReviewPull(string pull)
    {
        if (BoardPull.Read(pull) is null)
        {
            NoteText = Labels.BoardReviewUnread;
            return;
        }

        _ports.OpenReview?.Invoke(this, pull);
    }

    /// <summary>A pull request in the menu: the card's main one with its title.</summary>
    /// <param name="pull">'owner/name#42'.</param>
    /// <returns>"acme/app#42 · Fix the login", or the reference alone.</returns>
    internal string ReviewChoice(string pull) =>
        PrTitle.Length > 0 && string.Equals(pull, PullReference, StringComparison.OrdinalIgnoreCase) ? $"{BoardText.Clean(pull)} · {PrTitle}" : BoardText.Clean(pull);
}
