using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A board's finished cards, newest first: closed until opened, two of them until more are asked for, then 50 more each time up to 200.</summary>
/// <param name="reopen">Reopens one card and reads the board again.</param>
/// <param name="reread">Reads the board again, with as many finished cards as <see cref="Take"/>.</param>
internal sealed class BoardFinishedViewModel(Func<BoardFinishedCard, CancellationToken, Task> reopen, Func<CancellationToken, Task> reread) : ObservableObject
{
    /// <summary>How many finished cards a board read sends when it isn't asked for more.</summary>
    internal const int Shown = 2;

    private const int Step = 50;
    private const int Most = 200;

    private readonly HashSet<string> _reopening = new(StringComparer.Ordinal);
    private List<BoardFinishedCard> _read = [];
    private string _query = string.Empty;
    private int _count;
    private IReadOnlyList<BoardCardRowView> _served = [];
    private DateTimeOffset _now;
    private Func<string, BoardProofBadge?> _badge = static _ => null;

    /// <summary>The rows drawn while the fold is open.</summary>
    public ObservableCollection<BoardFinishedCard> Rows { get; } = [];

    /// <summary>True while the fold is open.</summary>
    public bool IsOpen { get; private set => Set(ref field, value); }

    /// <summary>How many finished cards the board has, as text.</summary>
    public string CountText => _count.ToString(CultureInfo.InvariantCulture);

    /// <summary>The fold's accessible name: "Finished (38)".</summary>
    public string Name => Labels.BoardFinishedCount(_count);

    /// <summary>The fold's chevron.</summary>
    public string Chevron => IsOpen ? "⌄" : "›";

    /// <summary>True when a click can draw more finished cards.</summary>
    public bool HasMore => Take < Math.Min(_count, Most) && string.IsNullOrWhiteSpace(_query);

    /// <summary>What the next click draws: "Show all 38", or "Show 50 more".</summary>
    public string MoreText => _count <= NextTake ? Labels.BoardShowAllFinished(_count) : Labels.BoardShowMoreFinished(NextTake - Take);

    /// <summary>Why a reopen was refused, when its card is no longer listed; empty otherwise.</summary>
    public string FailedText
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(HasFailed));
        }
    } = string.Empty;

    /// <summary>True when <see cref="FailedText"/> says something.</summary>
    public bool HasFailed => FailedText.Length > 0;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The fold's heading.</summary>
    public string Title => Labels.BoardFinished;
#pragma warning restore CA1822, MA0041

    /// <summary>How many finished cards a read asks for.</summary>
    internal int Take { get; private set; } = Shown;

    private int NextTake => Math.Min(Take + Step, Most);

    /// <summary>Opens or closes the fold.</summary>
    /// <param name="cancellationToken">Cancels the read a filter may need.</param>
    /// <returns>A task that ends when the cards are drawn.</returns>
    internal Task ToggleAsync(CancellationToken cancellationToken)
    {
        IsOpen = !IsOpen;
        OnChanged(nameof(Chevron));
        if (!IsOpen)
        {
            // why: a closed fold draws nothing, so the board's later reads ask for no more than the usual rows
            (Take, _read, _served) = (Shown, [.. _read.Take(Shown)], [.. _served.Take(Shown)]);
            Draw();
        }

        return ReadForFilterAsync(cancellationToken);
    }

    /// <summary>Draws only the cards that match the board's filter.</summary>
    /// <param name="query">The filter's words.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the cards are drawn.</returns>
    internal Task FilterAsync(string query, CancellationToken cancellationToken)
    {
        _query = query;
        Draw();
        return ReadForFilterAsync(cancellationToken);
    }

    /// <summary>Reads more of the finished cards.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the cards are drawn.</returns>
    internal Task MoreAsync(CancellationToken cancellationToken)
    {
        Take = NextTake;
        return reread(cancellationToken);
    }

    /// <summary>Reopens a card of the fold; a second ask while the first runs does nothing.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>A task that ends once the board is read again.</returns>
    internal async Task ReopenAsync(BoardFinishedCard card, CancellationToken cancellationToken)
    {
        if (!_reopening.Add(card.Id))
        {
            return;
        }

        (FailedText, card.FailedText) = (string.Empty, string.Empty);
        try
        {
            await reopen(card, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _ = _reopening.Remove(card.Id);
        }
    }

    /// <summary>Says why a reopen was refused: on the card's row, or under the fold's header when the row is gone.</summary>
    /// <param name="card">The card's id.</param>
    /// <param name="why">The words.</param>
    internal void Refused(string card, string why)
    {
        if (_read.Find(row => string.Equals(row.Id, card, StringComparison.Ordinal)) is { } row)
        {
            row.FailedText = why;
            return;
        }

        FailedText = why;
    }

    /// <summary>Draws the finished cards of the board as read.</summary>
    /// <param name="cards">The newest ones.</param>
    /// <param name="count">How many the board has.</param>
    /// <param name="now">The time their age is measured against.</param>
    internal void Show(IReadOnlyList<BoardCardRowView> cards, int count, DateTimeOffset now)
    {
        (_count, _served, _now) = (count, cards, now);
        Rebuild();
    }

    /// <summary>Draws what the cards proved; a row whose badge stays the same stays the same row.</summary>
    /// <param name="badge">The badge of a card's id, or null for none.</param>
    internal void ShowProofs(Func<string, BoardProofBadge?> badge)
    {
        _badge = badge;
        Rebuild();
    }

    private void Rebuild()
    {
        _read = [.. _served.Select(c => Kept(BoardFinishedCard.Of(c, _now, _badge(c.Id))))];
        Draw();
    }

    /// <summary>Closes and empties the fold.</summary>
    internal void Clear()
    {
        (IsOpen, Take, FailedText) = (false, Shown, string.Empty);
        OnChanged(nameof(Chevron));
        _badge = static _ => null;
        Show([], 0, default);
    }

    private BoardFinishedCard Kept(BoardFinishedCard row) => _read.Find(row.ReadsAs) ?? row;

    // why: a filter looks through every card the server sends, not the two the closed fold read
    private Task ReadForFilterAsync(CancellationToken cancellationToken)
    {
        if (!IsOpen || string.IsNullOrWhiteSpace(_query) || Take >= Math.Min(_count, Most))
        {
            return Task.CompletedTask;
        }

        Take = Most;
        return reread(cancellationToken);
    }

    private void Draw()
    {
        Patch.To(Rows, [.. _read.Where(row => row.Matches(_query))]);
        foreach (var name in (string[])[nameof(CountText), nameof(Name), nameof(HasMore), nameof(MoreText)])
        {
            OnChanged(name);
        }
    }
}
