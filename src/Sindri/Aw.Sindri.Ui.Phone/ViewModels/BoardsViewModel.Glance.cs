using System.Globalization;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>The board at a glance: its numbers, what waits for its owner, the reasons of the PRs left behind, and the search.</content>
internal sealed partial class BoardsViewModel
{
    private string? _bucket;

    /// <summary>Gets how many cards, agents and open pull requests the board has, or null.</summary>
    public string? Stats { get; private set => Set(ref field, value); }

    /// <summary>Gets how many cards wait for the owner, in words, or null when none does.</summary>
    public string? Urgent { get; private set => Set(ref field, value); }

    /// <summary>Gets the line under the board's name: what waits, where no button of its own says so, else the numbers.</summary>
    public string? UnderName => IsAsking ? Urgent : Stats;

    /// <summary>Gets a value indicating whether the line under the board's name says what waits.</summary>
    public bool IsAsking => Urgent is not null && !CanKanban;

    /// <summary>Gets a value indicating whether what waits has its own button.</summary>
    public bool HasUrgentButton => Urgent is not null && CanKanban;

    /// <summary>Gets what shows them.</summary>
    public PhoneCommand OpenUrgent => field ??= new PhoneCommand(() => _doors.NeedsYou.Open(row: null));

    /// <summary>Gets the reasons to narrow the PRs left behind to, while their list shows.</summary>
    public IReadOnlyList<PhoneChoice> Buckets { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets a value indicating whether the search box shows.</summary>
    public bool IsSearching { get; private set => Set(ref field, value); }

    /// <summary>Gets or sets what the cards must say: a title, an issue, a pull request or a label.</summary>
    public string Query
    {
        get;
        set
        {
            var typed = value ?? string.Empty;
            if (string.Equals(field, typed, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, typed);
            Panes.Forget();
            Show();
        }
    } = string.Empty;

    /// <summary>Gets a value indicating whether a search found nothing, so that it can be cleared.</summary>
    public bool IsNoMatch { get; private set => Set(ref field, value); }

    public PhoneCommand ToggleSearch => field ??= new PhoneCommand(() =>
    {
        if (IsSearching)
        {
            EndSearch();
        }
        else
        {
            IsSearching = true;
        }
    });

    public PhoneCommand ClearSearch => field ??= new PhoneCommand(() => Query = string.Empty);

    private bool IsFiltered => IsSearching && !string.IsNullOrWhiteSpace(Query);

    private void EndSearch()
    {
        IsSearching = false;
        Query = string.Empty;
    }

    // Each word has to be somewhere on the card.
    private bool Matches(CardFacts card) => !IsFiltered || Query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word =>
        Words(card).Any(text => text.Contains(word, StringComparison.OrdinalIgnoreCase)));

    private static IEnumerable<string> Words(CardFacts card) =>
        [card.Title, card.Issue ?? string.Empty, card.Look.Pull?.Reference ?? string.Empty, card.Look.Pull?.Title ?? string.Empty,
            .. card.Chips.Select(static c => c.Text), .. card.Look.Badges.Select(static c => c.Text)];

    // A search looks through every column, so each card says which one it is in.
    private List<CardFacts> Found() => [.. (_board?.Board.Columns ?? []).SelectMany(column => In(column).Where(Matches).Select(card => At(column, card)))];

    private void ShowGlance(ComposedBoardView? board)
    {
        if (board is null)
        {
            (Stats, Urgent, Buckets) = (null, null, []);
            TellUnderName();
            return;
        }

        var looks = (board.Cards ?? []).Where(static c => !BoardColumnViewModel.IsDoneName(c.Card.Column)).Select(c => LookOf(c, CardLook.Of)).ToList();
        Stats = StatsOf(board.Cards ?? [], board.PrOnly ?? [], board.SessionOnly?.Count ?? 0, looks.Count(static l => l.IsRunning));
        var waiting = looks.Count(static l => l.NeedsYou);
        Urgent = CardLabels.Waiting(waiting);
        TellUnderName();
        ShowBuckets();
    }

    private void TellUnderName()
    {
        OnChanged(nameof(IsAsking));
        OnChanged(nameof(UnderName));
        OnChanged(nameof(HasUrgentButton));
    }

    private static string StatsOf(IReadOnlyList<BoardCardView> cards, IReadOnlyList<BoardPrOnlyCardView> pulls, int sessions, int running)
    {
        var open = cards.Count(static c => c.Pr is not null) + pulls.Count;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Many(cards.Count + pulls.Count + sessions, "card")} · {running + sessions} running · {Many(open, "open PR")}");
    }

    private static string Many(int count, string word) => string.Create(CultureInfo.InvariantCulture, $"{count} {word}{(count == 1 ? string.Empty : "s")}");

    private void ShowBuckets()
    {
        var reasons = _radar ? Behind().Select(static c => c.Reason).ToList() : [];
        _bucket = reasons.Contains(_bucket, StringComparer.Ordinal) ? _bucket : null;
        Buckets = reasons.Count == 0 ? [] :
        [
            .. reasons.Distinct(StringComparer.Ordinal).Select(static r => BoardBucket.Of(r)).OfType<BoardBucket>()
                .OrderBy(static b => Order(b))
                .Select(b => new PhoneChoice(
                string.Create(CultureInfo.InvariantCulture, $"{b.Label} {reasons.Count(r => string.Equals(r, b.Key, StringComparison.Ordinal))}"),
                string.Equals(b.Key, _bucket, StringComparison.Ordinal),
                new PhoneCommand(() => TurnBucket(b.Key)))),
        ];
    }

    private static int Order(BoardBucket bucket)
    {
        var at = BoardBucket.All.ToList().FindIndex(b => string.Equals(b.Key, bucket.Key, StringComparison.Ordinal));
        return at < 0 ? int.MaxValue : at;
    }

    // A second tap on the same reason shows all of them again.
    private void TurnBucket(string key)
    {
        _bucket = string.Equals(_bucket, key, StringComparison.Ordinal) ? null : key;
        Panes.Forget();
        Show();
    }
}
