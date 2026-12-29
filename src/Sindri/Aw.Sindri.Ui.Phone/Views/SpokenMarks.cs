using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// Speaks the texts of one view that are marked with <c>AutomationProperties.LiveSetting</c>, when what they show changes. Avalonia 12.1.6 on iOS reads no
/// such mark. Silent are: a page in its first second, a text that is hidden or off the screen (but not one of class <c>once</c> that is only off it), everything behind the cover, and words that a marked text
/// showed at the last look, as a row that is made anew does. What stands at a page's first look is recorded as seen. An assertive text that changes after that
/// look, in the page's first second, is spoken after it, if it still stands. A new text on a Needs You card is quiet when its row did not show at the last look,
/// and one of class <c>on-change</c> is quiet whenever it comes with its words.
/// One of class <c>once</c> that is hidden and shows again with the same words is not spoken again. Words that stay while <see cref="AboutProperty"/> changes
/// are new ones.
/// </summary>
/// <param name="view">The view.</param>
/// <param name="voice">What speaks.</param>
/// <param name="covered">Whether the app is covered now.</param>
internal sealed class SpokenMarks(Control view, PhoneVoice voice, Func<bool> covered)
{
    /// <summary>What a marked text is about, for a text whose words can read the same about another thing.</summary>
    public static readonly AttachedProperty<string?> AboutProperty = AvaloniaProperty.RegisterAttached<SpokenMarks, TextBlock, string?>("About");

    private static readonly TimeSpan _opening = TimeSpan.FromSeconds(1);

    // every marked text of the app, and what it showed at the last look
    private static readonly ConditionalWeakTable<TextBlock, Mark> _marked = [];
    private static bool _watching;

    private readonly ConditionalWeakTable<UserControl, Mark> _pages = [];
    private HashSet<string> _showing = new(StringComparer.Ordinal);
    private HashSet<string> _rows = new(StringComparer.Ordinal);
    private int _looks;
    private bool _again;

    public static string? GetAbout(TextBlock text) => text.GetValue(AboutProperty);

    public static void SetAbout(TextBlock text, string? value) => text.SetValue(AboutProperty, value);

    /// <summary>Notes every text that gets a mark from now on. Only texts: what a person types is never read.</summary>
    internal static void Watch()
    {
        if (_watching)
        {
            return;
        }

        _watching = true;
        _ = AutomationProperties.LiveSettingProperty.Changed.AddClassHandler<TextBlock>(static (text, _) => _marked.GetValue(text, static _ => new Mark()));
    }

    /// <summary>Looks at what the marked texts show now, and speaks what is new.</summary>
    internal void Look()
    {
        if (covered())
        {
            // why: what shows after the cover is a page that is opened again
            _pages.Clear();
            return;
        }

        _looks++;
        var now = voice.Clock.GetUtcNow();
        var rows = new HashSet<string>(StringComparer.Ordinal);
        var showing = new HashSet<string>(StringComparer.Ordinal);
        List<(string Words, bool Urgent, bool Another)> news = [];
        foreach (var (text, mark) in _marked)
        {
            if (!view.IsVisualAncestorOf(text))
            {
                (mark.Words, mark.Of) = (null, Mark.Nobody);
            }
            else if (See(text, mark, AgeOfPage(text, now), showing, rows) is { } heard)
            {
                news.Add(heard);
            }
        }

        (_showing, _rows) = (showing, rows);
        foreach (var (words, urgent, another) in news.OrderByDescending(static one => one.Urgent))
        {
            // why: words about another thing are said even when the same words were just said
            Action<string, bool> say = another ? voice.Say : voice.SayMarked;
            say(words, urgent);
        }
    }

    // What one text of the view has to say now, or null.
    private (string Words, bool Urgent, bool Another)? See(TextBlock text, Mark mark, Age page, HashSet<string> showing, HashSet<string> rows)
    {
        var words = Shows(text);
        var urgent = AutomationProperties.GetLiveSetting(text) == AutomationLiveSetting.Assertive;
        var old = IsOld(text, mark);
        var another = IsAboutAnother(text, mark);
        var row = (text.DataContext as NeedsYouCard)?.Id;
        if (row is not null)
        {
            _ = rows.Add(row);
        }

        if (IsKeptBack(mark, words, row, urgent, opening: page == Age.Opening && !old))
        {
            return null;
        }

        var say = page == Age.Open && !old && IsNew(words, mark, row, another) && IsInReach(text);
        var first = IsFirst(showing, row, words);
        mark.Words = Remembered(text, mark, words);
        return say && first ? (words!, urgent, another) : null;
    }

    // why: a text stays noted after its mark is taken off, as a line that said a fault and no longer does
    private static string? Shows(TextBlock text) =>
        text.IsEffectivelyVisible && AutomationProperties.GetLiveSetting(text) != AutomationLiveSetting.Off && text.Text is { Length: > 0 } shown ? shown : null;

    // why: a failed read over a list is hidden while a card is open; the same words are no new failure when they show again
    private static string? Remembered(TextBlock text, Mark mark, string? words) =>
        words ?? (text.Classes.Contains("once") && string.Equals(text.Text, mark.Words, StringComparison.Ordinal) ? mark.Words : null);

    // why: an error that comes while its page opens must not be lost; no layout may follow, so it is looked at again
    private bool IsKeptBack(Mark mark, string? words, string? row, bool urgent, bool opening)
    {
        if (!opening || !urgent || !IsNew(words, mark, row, another: false))
        {
            return false;
        }

        mark.Words = null;
        _ = LookAgain();
        return true;
    }

    // why: picking a card shows what it already had, and the person only opened it. A changed question comes on a new card too, under a row that showed.
    private bool IsOld(TextBlock text, Mark mark)
    {
        var comes = !ReferenceEquals(mark.Of, text.DataContext);
        mark.Of = text.DataContext;
        return comes && (text.Classes.Contains("on-change") || (text.DataContext is NeedsYouCard card && !_rows.Contains(card.Id)));
    }

    private async Task LookAgain()
    {
        if (_again)
        {
            return;
        }

        _again = true;
        await Task.Delay(_opening, voice.Clock, CancellationToken.None).ConfigureAwait(true);
        _again = false;
        Look();
    }

    // True when nothing before it at this look showed these words in this row.
    private static bool IsFirst(HashSet<string> showing, string? row, string? words)
    {
        if (words is null)
        {
            return false;
        }

        if (row is not null)
        {
            // why: a reason moves from its card to a line that has no row, when the row goes
            _ = showing.Add(Under(null, words));
        }

        return showing.Add(Under(row, words));
    }

    // why: cards share their words, as the note of a changed question; what one row shows says nothing of another
    private static string Under(string? row, string words) => row + "\n" + words;

    private bool IsNew(string? words, Mark mark, string? row, bool another) =>
        words is not null && (another || (!string.Equals(words, mark.Words, StringComparison.Ordinal) && !_showing.Contains(Under(row, words))));

    // why: two repos that aren't set up have the same note
    private static bool IsAboutAnother(TextBlock text, Mark mark)
    {
        var about = GetAbout(text);
        var another = mark.About is not null && !string.Equals(about, mark.About, StringComparison.Ordinal);
        mark.About = about;
        return another;
    }

    // why: a failed read ("once") stands over its list and can be scrolled out of sight when it comes; no later look would say it
    private bool IsInReach(TextBlock text) => text.Classes.Contains("once") || IsOnScreen(text);

    private bool IsOnScreen(TextBlock text) => text.TranslatePoint(default, view) is { } at && new Rect(at, text.Bounds.Size).Intersects(new Rect(view.Bounds.Size));

    // How long the page around the text has been up.
    private Age AgeOfPage(TextBlock text, DateTimeOffset now)
    {
        if (text.FindAncestorOfType<UserControl>() is not { } page)
        {
            return Age.Open;
        }

        if (!page.IsEffectivelyVisible)
        {
            _ = _pages.Remove(page);
            return Age.New;
        }

        if (!_pages.TryGetValue(page, out var opened))
        {
            _pages.Add(page, opened = new Mark { At = now, Look = _looks });
        }

        if (opened.Look == _looks)
        {
            return Age.New;
        }

        return now - opened.At >= _opening ? Age.Open : Age.Opening;
    }

    // New at its first look, then opening for a second.
    private enum Age
    {
        New,
        Opening,
        Open,
    }

    private sealed class Mark
    {
        // what a text stands for before it has been looked at in the view
        internal static readonly object Nobody = new();

        internal object? Of { get; set; } = Nobody;

        internal string? Words { get; set; }

        internal string? About { get; set; }

        internal DateTimeOffset At { get; init; }

        internal int Look { get; init; }
    }
}
