using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A board's finished cards, newest first: closed until opened, two of them until "Show all", 50 more on each further ask.</summary>
/// <param name="reopen">Reopens one card and reads the board again.</param>
/// <param name="reread">Reads the board again, with as many finished cards as <see cref="Take"/>.</param>
internal sealed class BoardFinishedViewModel(Func<BoardFinishedCard, CancellationToken, Task> reopen, Func<CancellationToken, Task> reread) : ObservableObject
{
    /// <summary>How many finished cards a read sends.</summary>
    internal const int Page = 50;

    private const int Preview = 2;

    private List<BoardFinishedCard> _read = [];
    private int _count;
    private bool _all;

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

    /// <summary>True when the board has more finished cards than are drawn.</summary>
    public bool HasMore => _count > Rows.Count && (!_all || _read.Count >= Take);

    /// <summary>"Show all 38", or "Show 50 more" once all that were read are drawn.</summary>
    public string MoreText => _all ? Labels.BoardShowMoreFinished(Page) : Labels.BoardShowAllFinished(_count);

    /// <summary>Why the last reopen was refused; empty when it wasn't.</summary>
    public string FailedText { get; set => Set(ref field, value); } = string.Empty;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The fold's heading.</summary>
    public string Title => Labels.BoardFinished;
#pragma warning restore CA1822, MA0041

    /// <summary>How many finished cards a read asks for.</summary>
    internal int Take { get; private set; } = Page;

    /// <summary>Opens or closes the fold.</summary>
    internal void Toggle()
    {
        IsOpen = !IsOpen;
        OnChanged(nameof(Chevron));
    }

    /// <summary>Draws the rest of the cards read, or reads the next page of them.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the cards are drawn.</returns>
    internal async Task MoreAsync(CancellationToken cancellationToken)
    {
        if (!_all)
        {
            _all = true;
            Draw();
            return;
        }

        Take += Page;
        await reread(cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Reopens a card of the fold.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>A task that ends once the board is read again.</returns>
    internal Task ReopenAsync(BoardFinishedCard card, CancellationToken cancellationToken) => reopen(card, cancellationToken);

    /// <summary>Draws the finished cards of the board as read.</summary>
    /// <param name="cards">The newest ones.</param>
    /// <param name="count">How many the board has.</param>
    /// <param name="now">The time their age is measured against.</param>
    internal void Show(IReadOnlyList<BoardCardRowView> cards, int count, DateTimeOffset now)
    {
        _count = count;
        _read = [.. cards.Select(c => BoardFinishedCard.Of(c, now))];
        Draw();
    }

    /// <summary>Closes and empties the fold.</summary>
    internal void Clear()
    {
        (IsOpen, _all, Take, FailedText) = (false, false, Page, string.Empty);
        OnChanged(nameof(Chevron));
        Show([], 0, default);
    }

    private void Draw()
    {
        Patch.To(Rows, [.. _all ? _read : _read.Take(Preview)]);
        foreach (var name in (string[])[nameof(CountText), nameof(Name), nameof(HasMore), nameof(MoreText)])
        {
            OnChanged(name);
        }
    }
}
