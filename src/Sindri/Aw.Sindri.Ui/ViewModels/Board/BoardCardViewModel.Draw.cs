using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Drawing, chips, lifecycle rail, status line and search matching (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>Draws a stored card as it is served now. The card stays the same object, so its note, its focus and an open popover stay.</summary>
    /// <param name="card">The card as served.</param>
    internal void Update(BoardCardView card)
    {
        Version = card.Card.Version;
        (IssueKey, IsHandsOff) = (BoardText.Clean(card.Card.IssueKey), card.Card.HandsOff);
        _sessions = card.Sessions ?? [];
        _worktrees = card.Worktrees ?? [];
        Draw(card.Pr, card.Card.Column, card.Card.Title, (_sessions.Count, _worktrees.Count), card.RexBlocks);
    }

    /// <summary>Draws a PR-only card as it is served now, in place like a stored one.</summary>
    /// <param name="card">The open PR as served.</param>
    internal void Update(BoardPrOnlyCardView card)
    {
        _sessions = card.Sessions ?? [];
        _worktrees = card.Worktrees ?? [];
        Draw(card.Pr, card.Column, card.Pr.Title, (_sessions.Count, _worktrees.Count), card.RexBlocks);
    }

    /// <summary>Applies an optimistic or confirmed column move in place.</summary>
    internal void ApplyColumn(string column, long? version = null)
    {
        if (version is > 0)
        {
            Version = version.Value;
        }

        Column = column;
        RebuildVisualDerived();
    }

    /// <summary>Applies an optimistic or confirmed hands-off toggle in place.</summary>
    internal void ApplyHandsOff(bool on, long? version = null)
    {
        if (version is > 0)
        {
            Version = version.Value;
        }

        IsHandsOff = on;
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
        (_pr, Column) = (pr, column);
        Title = BoardText.Clean(title) is { Length: > 0 } clean ? clean : Id;
        Bucket = BoardBucket.Of(pr?.Radar);
        Link = BoardText.HttpsLink(pr?.Url);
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

    private string BuildStatusLine() =>
        IsStarting ? "Starting agent…"
        : IsFailed ? FailedStatusLine()
        : IsWaiting ? "Waiting for you"
        : BuildIdleOrPrStatusLine();

    private string FailedStatusLine() =>
        _pr?.Conflict == true ? $"Conflicts · {PrNumberText}" : $"CI failing · {PrNumberText}";

    private string BuildIdleOrPrStatusLine()
    {
        if (IsDoneColumn && _pr is not null)
        {
            return $"Merged · PR {PrNumberText}";
        }

        if (SessionCount > 0)
        {
            return RexBlock is { Length: > 0 } ? $"Agent working · {RexBlock}" : $"Agent working · {Labels.BoardSessions(SessionCount)}";
        }

        return _pr is null ? string.Empty : _pr.Draft ? $"Draft PR {PrNumberText}" : $"PR {PrNumberText} open";
    }

    private List<BoardChip> BuildChips()
    {
        var chips = new List<BoardChip>();
        if (IsPrOnly)
        {
            chips.Add(new BoardChip(Labels.BoardPrOnly, BoardTone.Neutral));
        }

        if (IsHandsOff)
        {
            chips.Add(new BoardChip(Labels.BoardHandsOffTag, BoardTone.Waiting));
        }

        AddDetailChips(chips);
        AddPrChips(chips);
        return [.. chips.DistinctBy(static c => c.Text, StringComparer.Ordinal)];
    }

    private void AddPrChips(List<BoardChip> chips)
    {
        if (_pr is not { } pr)
        {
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

    private string BuildName() => string.Join(", ", new[] { Title, PrText }.Concat(Chips.Select(static c => c.Text)).Concat([WorkText]).Where(static t => t.Length > 0));
}
