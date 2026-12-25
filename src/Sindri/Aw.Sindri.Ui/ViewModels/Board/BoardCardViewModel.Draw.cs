using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Drawing, chips, lifecycle rail, status line and search matching (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>Draws a stored card as it is served now. The card stays the same object, so its note, its focus and an open popover stay.</summary>
    /// <param name="card">The card as served.</param>
    internal void Update(BoardCardView card)
    {
        (Version, OfIssue) = (card.Card.Version, card.OfIssue);
        DrawDetails(card.Card);
        (IssueKey, IsHandsOff) = (BoardText.Clean(card.Card.IssueKey), card.Card.HandsOff);
        PrimaryPr = BoardText.Clean(card.Card.PrimaryPr ?? card.Pr?.Pr);
        DecisionIds = card.Decisions ?? [];
        _latestRun = card.LatestRun;
        (_status, Family) = (card.Status, BoardFamily.Of(card, RunClockNow));
        AutoMoveNote = BoardText.Clean(card.Card.AutoMove?.Text);
        _sessions = card.Sessions ?? [];
        _worktrees = card.Worktrees ?? [];
        (_working, _prMerged, _ranAgent) = (card.WorkingSessions, card.PrMerged, card.HadAgent);
        Draw(card.Pr, card.Card.Column, card.Card.Title, (_sessions.Count, _worktrees.Count), card.RexBlocks);
    }

    /// <summary>Draws a PR-only card as it is served now, in place like a stored one.</summary>
    /// <param name="card">The open PR as served.</param>
    internal void Update(BoardPrOnlyCardView card)
    {
        PrimaryPr = BoardText.Clean(card.Pr.Pr);
        _status = card.Status;
        _sessions = card.Sessions ?? [];
        _worktrees = card.Worktrees ?? [];
        _working = card.WorkingSessions;
        Draw(card.Pr, card.Column, card.Pr.Title, (_sessions.Count, _worktrees.Count), card.RexBlocks);
    }

    /// <summary>Draws a live-session card as it is served now, in place like a stored one.</summary>
    /// <param name="card">The live session as served.</param>
    internal void Update(BoardSessionOnlyCardView card)
    {
        PrimaryPr = string.Empty;
        var cleanTitle = BoardText.Clean(card.Title);
        var cleanIssue = BoardText.Clean(card.IssueKey);
        IssueKey = string.Equals(cleanIssue, cleanTitle, StringComparison.OrdinalIgnoreCase) ? string.Empty : cleanIssue;
        ProviderLabel = BoardText.Clean(Labels.BoardProvider(card.Provider));
        SessionState = BoardText.Clean(card.State);
        TmuxBacked = card.TmuxBacked;
        _sessions = card.Sessions ?? [];
        var worktree = BoardText.Clean(card.Worktree);
        _worktrees = worktree.Length > 0 ? [worktree] : [];
        Draw(pr: null, card.Column, card.Title, (_sessions.Count, 0), card.RexBlocks);
    }

    /// <summary>Applies an optimistic or confirmed column move in place.</summary>
    internal void ApplyColumn(string column, long? version = null)
    {
        if (version is > 0)
        {
            Version = version.Value;
        }

        (Column, DrawnAs) = (column, null);
        RebuildVisualDerived();
    }

    /// <summary>Applies an optimistic or confirmed hands-off toggle in place.</summary>
    internal void ApplyHandsOff(bool on, long? version = null)
    {
        if (version is > 0)
        {
            Version = version.Value;
        }

        (IsHandsOff, DrawnAs) = (on, null);
        RebuildVisualDerived();
    }

    /// <summary>True when the card matches the live filter query (empty query matches every card).</summary>
    internal bool MatchesFilter(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        var needle = query.Trim();
        return Title.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || IssueKey.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || PrText.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || Column.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || Notes.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || LabelsText.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || Chips.Any(c => c.Text.Contains(needle, StringComparison.OrdinalIgnoreCase));
    }

    private void Draw(BoardPrStatusView? pr, string column, string title, (int Sessions, int Worktrees) work, IReadOnlyList<string>? rexBlocks)
    {
        ForgetMoveOf(Column, column);
        (_pr, Column) = (pr, column);
        Title = BoardText.Clean(title) is { Length: > 0 } clean ? clean : Id;
        Bucket = RadarBucket;
        Link = pr is null ? BoardText.GitHubLink(PrimaryPr, "pull") : BoardText.HttpsLink(pr.Url);
        (SessionCount, WorktreeCount) = work;
        RexBlock = FirstBlock(rexBlocks);
        RebuildVisualDerived();
    }

    private void RebuildVisualDerived()
    {
        var chips = BuildChips();
        if (!chips.SequenceEqual(Chips))
        {
            Chips = chips;
        }

        var stages = BoardLifecycleStage.Build(this, _pr?.Draft == true);
        if (!stages.SequenceEqual(Stages))
        {
            Stages = stages;
        }
        Name = BuildName();
        RaiseComputed();
        RaiseQuestion();   // why: here and not on every board read, so a card that didn't change raises nothing (issue 5997)
        RefreshRunProgress();
        RefreshQuickAction();
    }

    private void RaiseComputed()
    {
        foreach (var name in _computed)
        {
            OnChanged(name);
        }
    }

    private static string? FirstBlock(IReadOnlyList<string>? blocks) => blocks?.FirstOrDefault(static b => !string.IsNullOrWhiteSpace(b));

    private static string ExtractPrNumber(string pr)
    {
        var hash = pr.LastIndexOf('#');
        return hash >= 0 ? pr[hash..] : pr;
    }

    private string BuildStatusLine()
    {
        var line = IsStarting ? Labels.BoardStartingAgent : IsFailed ? FailedStatusLine() : IsWaiting ? WaitingStatusLine() : BuildIdleOrPrStatusLine();
        return line.Length == 0 ? MergedStatusLine : line;
    }

    private string FailedStatusLine() =>
        _pr?.Conflict == true ? $"Conflicts · {PrNumberText}"
        : _pr is not null && string.Equals(_pr.Ci, "fail", StringComparison.Ordinal) ? $"CI failing · {PrNumberText}"
        : string.Empty;

    // why: a card that draws why its run waits says so there, in full (issue 5915); this line is for the waits it draws no reason for
    private string WaitingStatusLine() =>
        IsRunWaiting && !IsDoneColumn ? string.Empty
        : HasWaitingQuestion ? $"Waiting for you: {WaitingQuestion}"
        : IsRunWaiting ? "Waiting for you"
        : _pr is not null && (string.Equals(_pr.Review, "waiting", StringComparison.Ordinal) || string.Equals(_pr.Review, "changes_requested", StringComparison.Ordinal))
            ? "Waiting for you"
        : IsSessionOnly && string.Equals(SessionState, "asking", StringComparison.OrdinalIgnoreCase)
            ? "Waiting for you"
        : string.Empty;

    private string BuildIdleOrPrStatusLine()
    {
        if (IsPrMerged)
        {
            return MergedStatusLine;
        }

        if (IsSessionOnly)
        {
            return SessionStatusLine();
        }

        if (SessionCount > 0 && !(IsDoneColumn && HasPr))
        {
            return IsAtWork ? $"Agent working · {Labels.BoardSessions(SessionCount)}" : Labels.BoardSessions(SessionCount);
        }

        return _pr is null ? string.Empty : _pr.Draft ? $"Draft PR {PrNumberText}" : $"PR {PrNumberText} open";
    }

    private string SessionStatusLine()
    {
        var stateWord = IsActive ? "running" : "idle";
        return ProviderLabel.Length > 0 ? $"{ProviderLabel} {stateWord}" : (IsActive ? "Agent running" : "Agent idle");
    }

#pragma warning disable CA1822, MA0041 // fixed words and states are properties because the view binds them
    /// <summary>The Open in Rex button.</summary>
    public string OpenInRexText => Labels.BoardOpenInRex;

    /// <summary>The Open PR accessible label.</summary>
    public string OpenPrText => Labels.BoardOpenPr;

    /// <summary>The popover's link button.</summary>
    public string OpenLinkText => Labels.BoardOpenOnGithub;

    /// <summary>The Start button label.</summary>
    public string StartText => Labels.BoardStartCard;

    /// <summary>The Start button accessible name.</summary>
    public string StartName => Labels.BoardStartCardName;

    /// <summary>The Peek button label.</summary>
    public string PeekText => Labels.BoardPeek;

    /// <summary>The Peek button accessible name.</summary>
    public string PeekName => Labels.BoardPeekName;

    /// <summary>The Move menu button label.</summary>
    public string MoveToText => Labels.BoardMoveTo;

    /// <summary>The Move menu accessible name.</summary>
    public string MoveToName => Labels.BoardMoveToName;

    /// <summary>Why a live-session card can't be moved; empty for draggable cards.</summary>
    public string PinnedTip => IsSessionOnly ? Labels.BoardSessionPinnedTip : string.Empty;
#pragma warning restore CA1822, MA0041

    private List<BoardChip> BuildChips()
    {
        var chips = new List<BoardChip>();
        if (IsPrOnly)
        {
            chips.Add(new BoardChip(Labels.BoardPrOnly, BoardTone.Neutral));
        }

        if (IsSessionOnly)
        {
            AddSessionChips(chips);
        }

        if (IsHandsOff)
        {
            chips.Add(new BoardChip(Labels.BoardHandsOffTag, BoardTone.Waiting));
        }

        AddDetailChips(chips);
        var beforePr = chips.Count;
        AddPrChips(chips);
        if (IsDoneColumn)
        {
            // why: a done card has nothing left to fix or review, so no red or amber chip says otherwise
            var kept = chips[beforePr..].Where(static c => c.Tone is not (BoardTone.Error or BoardTone.Waiting)).ToList();
            chips.RemoveRange(beforePr, chips.Count - beforePr);
            chips.AddRange(kept);
        }

        return [.. chips.DistinctBy(static c => c.Text, StringComparer.Ordinal)];
    }

    private void AddSessionChips(List<BoardChip> chips)
    {
        var (label, tone) = IsWaiting ? (Labels.BoardSessionWaiting, BoardTone.Waiting)
            : IsActive ? (Labels.BoardSessionRunning, BoardTone.Running)
            : (Labels.BoardSessionIdle, BoardTone.Neutral);
        chips.Add(new BoardChip(label, tone));
        if (ProviderLabel.Length > 0)
        {
            chips.Add(new BoardChip(ProviderLabel, BoardTone.Neutral));
        }
    }

    private void AddPrChips(List<BoardChip> chips)
    {
        if (_pr is not { } pr)
        {
            AddPrStateNote(chips);
            return;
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
    }

    private string BuildName() => string.Join(", ", new[] { Title, SpokenStatus, PrText, ShowsRunChip ? LatestRunText : string.Empty }.Concat(Chips.Select(static c => c.Text)).Concat([MergeNote, WorkText, AutoMoveNote]).Where(static t => t.Length > 0));
}
