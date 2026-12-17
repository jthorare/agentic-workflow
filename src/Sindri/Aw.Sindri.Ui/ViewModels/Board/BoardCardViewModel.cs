using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// One card on the board (boards spec D14): a stored card, or an open PR no card holds (a PR-only card, which GitHub's PR state pins to its column, so it is
/// never draggable). Titles and authors are GitHub's or the owner's text, cleaned by <see cref="BoardText.Clean"/> before they are drawn; the PR's link opens
/// only when it is https. The actions are Open in Rex (the focus route, when a Rex block is known) and the Open PR popover; Start babysitter and Hands-off have
/// no route yet and are off.
/// </summary>
internal sealed class BoardCardViewModel : ObservableObject
{
    // What is computed from the served card rather than stored: raised together after an update.
    private static readonly string[] _computed =
    [
        nameof(HasIssue), nameof(HasPr), nameof(PrText), nameof(IsLeftBehind), nameof(IsFailed), nameof(IsWaiting), nameof(IsActive), nameof(WorkText), nameof(HasWork),
        nameof(CanOpenLink), nameof(LinkText), nameof(CanOpenInRex), nameof(RexTip),
    ];

    private readonly BoardCardPorts _ports;
    private BoardPrStatusView? _pr;
    private bool _focusingRex;
    private bool _openingLink;

    /// <summary>A stored card.</summary>
    /// <param name="card">The card as served.</param>
    /// <param name="ports">What its actions call.</param>
    internal BoardCardViewModel(BoardCardView card, BoardCardPorts ports)
    {
        (_ports, Id) = (ports, card.Card.Id);
        Update(card);
    }

    /// <summary>A PR-only card.</summary>
    /// <param name="card">The open PR as served.</param>
    /// <param name="ports">What its actions call.</param>
    internal BoardCardViewModel(BoardPrOnlyCardView card, BoardCardPorts ports)
    {
        (_ports, Id, IsPrOnly) = (ports, card.Pr.Pr, true);
        Update(card);
    }

    /// <summary>The card's id; a PR-only card's is its PR ('owner/name#42').</summary>
    public string Id { get; }

    /// <summary>The column it sits in.</summary>
    public string Column { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The title, cleaned.</summary>
    public string Title { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True for an open PR no card holds.</summary>
    public bool IsPrOnly { get; }

    /// <summary>False for a PR-only card: GitHub's PR state decides its column.</summary>
    public bool IsDraggable => !IsPrOnly;

    /// <summary>True when the owner took the card out of automation.</summary>
    public bool IsHandsOff { get; private set => Set(ref field, value); }

    /// <summary>The tracker issue the card stands for, or empty.</summary>
    public string IssueKey { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the card names an issue.</summary>
    public bool HasIssue => IssueKey.Length > 0;

    /// <summary>True when the card has an open PR.</summary>
    public bool HasPr => _pr is not null;

    /// <summary>"owner/name#42 · author", cleaned; empty without a PR.</summary>
    public string PrText => _pr is null ? string.Empty : BoardText.Clean(_pr.Author) is { Length: > 0 } author ? BoardText.Clean(_pr.Pr) + " · " + author : BoardText.Clean(_pr.Pr);

    /// <summary>The PR's radar bucket, or null when it isn't left behind.</summary>
    public BoardBucket? Bucket { get; private set => Set(ref field, value); }

    /// <summary>True when the radar counts the card: it has a bucket and the owner didn't take it out of automation.</summary>
    public bool IsLeftBehind => Bucket is not null && !IsHandsOff;

    /// <summary>The card's chips: PR only, Hands-off, Draft, the radar bucket, the review state, CI and Conflicts.</summary>
    public IReadOnlyList<BoardChip> Chips { get; private set => Set(ref field, value); } = [];

    /// <summary>True when the PR is broken: a failing check or a conflict (the red border).</summary>
    public bool IsFailed => _pr is not null && (string.Equals(_pr.Ci, "fail", StringComparison.Ordinal) || _pr.Conflict == true);

    /// <summary>True when the PR waits on a reviewer or on the author after a review (the amber border).</summary>
    public bool IsWaiting => !IsFailed && _pr is not null && (string.Equals(_pr.Review, "waiting", StringComparison.Ordinal) || string.Equals(_pr.Review, "changes_requested", StringComparison.Ordinal));

    /// <summary>True when a session works on it and nothing is in its way (the blue border).</summary>
    public bool IsActive => !IsFailed && !IsWaiting && SessionCount > 0;

    /// <summary>How many sessions are linked to the card or its PR.</summary>
    public int SessionCount { get; private set => Set(ref field, value); }

    /// <summary>How many tracked worktrees the card or its PR has.</summary>
    public int WorktreeCount { get; private set => Set(ref field, value); }

    /// <summary>"2 sessions · 1 worktree"; empty when it has neither.</summary>
    public string WorkText => string.Join(" · ", new[] { SessionCount > 0 ? Labels.BoardSessions(SessionCount) : string.Empty, WorktreeCount > 0 ? Labels.BoardWorktrees(WorktreeCount) : string.Empty }.Where(static t => t.Length > 0));

    /// <summary>True when there is a sessions or worktrees line.</summary>
    public bool HasWork => SessionCount > 0 || WorktreeCount > 0;

    /// <summary>The card's accessible name: its tags, title, PR and states in one sentence.</summary>
    public string Name { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The PR's link when it is https, else null.</summary>
    public Uri? Link { get; private set => Set(ref field, value); }

    /// <summary>True when the popover's link button has a link to open.</summary>
    public bool CanOpenLink => Link is not null;

    /// <summary>The link as text for the popover; the no-link sentence when there is none.</summary>
    public string LinkText => Link?.AbsoluteUri ?? Labels.BoardNoLink;

    /// <summary>The Rex block a session of the card or its PR runs in, or null when none is known.</summary>
    public string? RexBlock { get; private set => Set(ref field, value); }

    /// <summary>True when Open in Rex has a block to focus.</summary>
    public bool CanOpenInRex => RexBlock is not null;

    /// <summary>Why Open in Rex is off; null while it is on, so no empty tip shows.</summary>
    public string? RexTip => CanOpenInRex ? null : Labels.BoardRexOff;

    /// <summary>What the last action said when it failed; empty otherwise.</summary>
    public string NoteText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasNote));
        }
    } = string.Empty;

    /// <summary>True when there is a note.</summary>
    public bool HasNote => NoteText.Length > 0;

#pragma warning disable CA1822, MA0041 // fixed words and states are properties because the view binds them
    /// <summary>The Open in Rex button.</summary>
    public string OpenInRexText => Labels.BoardOpenInRex;

    /// <summary>The Open PR button.</summary>
    public string OpenPrText => Labels.BoardOpenPr;

    /// <summary>The popover's link button.</summary>
    public string OpenLinkText => Labels.BoardOpenOnGithub;

    /// <summary>The Start babysitter button.</summary>
    public string StartBabysitterText => Labels.BoardStartBabysitter;

    /// <summary>The Hands-off button.</summary>
    public string HandsOffText => Labels.BoardHandsOff;

    /// <summary>False: Sindri has no route that starts the babysitter from a card yet.</summary>
    public bool CanStartBabysitter => false;

    /// <summary>False: Sindri has no route that sets a card's hands-off flag from the app yet.</summary>
    public bool CanHandsOff => false;

    /// <summary>Why the two actions without a route are off.</summary>
    public string NotYetTip => Labels.BoardNotYet;

    /// <summary>Why a PR-only card can't be moved.</summary>
    public string PinnedTip => Labels.BoardPinnedTip;
#pragma warning restore CA1822, MA0041

    /// <summary>Draws a stored card as it is served now. The card stays the same object, so its note, its focus and an open popover stay.</summary>
    /// <param name="card">The card as served.</param>
    internal void Update(BoardCardView card)
    {
        (IssueKey, IsHandsOff) = (BoardText.Clean(card.Card.IssueKey), card.Card.HandsOff);
        Draw(card.Pr, card.Card.Column, card.Card.Title, (card.Sessions?.Count ?? 0, card.Worktrees?.Count ?? 0), card.RexBlocks);
    }

    /// <summary>Draws a PR-only card as it is served now, in place like a stored one.</summary>
    /// <param name="card">The open PR as served.</param>
    internal void Update(BoardPrOnlyCardView card) =>
        Draw(card.Pr, card.Column, card.Pr.Title, (card.Sessions?.Count ?? 0, card.Worktrees?.Count ?? 0), card.RexBlocks);

    /// <summary>Open in Rex: asks Sindri to focus the card's Rex block. A refusal shows as the card's note; a second call before the answer does nothing.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when Sindri answered.</returns>
    internal async Task OpenInRex(CancellationToken cancellationToken)
    {
        if (_focusingRex || RexBlock is not { } block)
        {
            return;
        }

        _focusingRex = true;
        try
        {
            NoteText = string.Empty;
            if (await _ports.FocusRex(block, cancellationToken).ConfigureAwait(true) is { } failed)
            {
                NoteText = Labels.BoardRexFailed(failed);
            }
        }
        finally
        {
            _focusingRex = false;
        }
    }

    /// <summary>The popover's link button: opens the PR in the browser, only when its link is https; a second call before the answer does nothing.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the system took the link.</returns>
    internal async Task<bool> OpenLink(CancellationToken cancellationToken)
    {
        if (_openingLink || Link is not { } link)
        {
            return false;
        }

        _openingLink = true;
        try
        {
            var opened = await _ports.OpenLink(link, cancellationToken).ConfigureAwait(true);
            NoteText = opened ? string.Empty : Labels.BoardLinkRefused;
            return opened;
        }
        finally
        {
            _openingLink = false;
        }
    }

    private void Draw(BoardPrStatusView? pr, string column, string title, (int Sessions, int Worktrees) work, IReadOnlyList<string>? rexBlocks)
    {
        (_pr, Column) = (pr, column);
        Title = BoardText.Clean(title) is { Length: > 0 } clean ? clean : Id;
        Bucket = BoardBucket.Of(pr?.Radar);
        Link = BoardText.HttpsLink(pr?.Url);
        (SessionCount, WorktreeCount) = work;
        RexBlock = FirstBlock(rexBlocks);
        var chips = BuildChips();
        if (!chips.SequenceEqual(Chips))
        {
            Chips = chips;   // the same chips keep their controls
        }

        Name = BuildName();
        foreach (var name in _computed)
        {
            OnChanged(name);
        }
    }

    private static string? FirstBlock(IReadOnlyList<string>? blocks) => blocks?.FirstOrDefault(static b => !string.IsNullOrWhiteSpace(b));

    private List<BoardChip> BuildChips()
    {
        var chips = new List<BoardChip>();
        if (IsPrOnly)
        {
            chips.Add(new BoardChip(Labels.BoardPrOnly, BoardTone.Neutral));
        }

        if (IsHandsOff)
        {
            chips.Add(new BoardChip(Labels.BoardHandsOffTag, BoardTone.Neutral));
        }

        if (_pr is not { } pr)
        {
            return chips;
        }

        if (pr.Draft)
        {
            chips.Add(new BoardChip(Labels.BoardDraft, BoardTone.Neutral));
        }

        if (Bucket is { } bucket)
        {
            chips.Add(new BoardChip(bucket.Label, bucket.Tone, bucket.Glyph));
        }

        if (Labels.BoardReview(pr.Review) is { Length: > 0 } review)
        {
            chips.Add(new BoardChip(review, pr.Review switch { "approved" => BoardTone.Ok, "waiting" or "changes_requested" => BoardTone.Waiting, _ => BoardTone.Neutral }));
        }

        chips.Add(new BoardChip(Labels.BoardCi(pr.Ci), pr.Ci switch { "pass" => BoardTone.Ok, "fail" => BoardTone.Error, "running" => BoardTone.Running, _ => BoardTone.Neutral }));
        if (pr.Conflict == true && !string.Equals(Bucket?.Key, "conflicts_idle", StringComparison.Ordinal))
        {
            chips.Add(new BoardChip(Labels.BoardBucketConflicts, BoardTone.Error, StateGlyph.Warning));
        }

        // a bucket's own words are not said twice ("CI failing" the bucket and "CI failing" the check)
        return [.. chips.DistinctBy(static c => c.Text, StringComparer.Ordinal)];
    }

    private string BuildName() => string.Join(", ", new[] { Title, PrText }.Concat(Chips.Select(static c => c.Text)).Concat([WorkText]).Where(static t => t.Length > 0));
}
