using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// Speaks the texts of one view that are marked with <c>AutomationProperties.LiveSetting</c>, when what they show changes. Avalonia 12.1.6 on iOS reads no
/// such mark. Silent are: a page in its first second, a text that is hidden or off the screen, everything behind the cover, and words that a marked text
/// showed at the last look, as a row that is made anew does. An assertive text that changes while its page opens is spoken after, if it still stands. A text of
/// class <c>on-change</c> is quiet when it comes with its words.
/// </summary>
/// <param name="view">The view.</param>
/// <param name="voice">What speaks.</param>
/// <param name="covered">Whether the app is covered now.</param>
internal sealed class SpokenMarks(Control view, PhoneVoice voice, Func<bool> covered)
{
    private static readonly TimeSpan _opening = TimeSpan.FromSeconds(1);

    // every marked text of the app, and what it showed at the last look
    private static readonly ConditionalWeakTable<TextBlock, Mark> _marked = [];
    private static bool _watching;

    private readonly ConditionalWeakTable<UserControl, Mark> _pages = [];
    private HashSet<string> _showing = new(StringComparer.Ordinal);
    private bool _again;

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

        var now = voice.Clock.GetUtcNow();
        var showing = new HashSet<string>(StringComparer.Ordinal);
        List<(string Words, bool Urgent)> news = [];
        foreach (var (text, mark) in _marked)
        {
            if (!view.IsVisualAncestorOf(text))
            {
                (mark.Words, mark.Of) = (null, Mark.Nobody);
            }
            else if (See(text, mark, IsSettled(text, now), showing) is { } heard)
            {
                news.Add(heard);
            }
        }

        _showing = showing;
        foreach (var (words, urgent) in news.OrderByDescending(static one => one.Urgent))
        {
            voice.SayMarked(words, urgent);
        }
    }

    // What one text of the view has to say now, or null.
    private (string Words, bool Urgent)? See(TextBlock text, Mark mark, bool settled, HashSet<string> showing)
    {
        var words = Shows(text);
        var urgent = AutomationProperties.GetLiveSetting(text) == AutomationLiveSetting.Assertive;
        var old = IsOld(text, mark);
        if (IsKeptBack(mark, words, urgent, opening: !settled && !old))
        {
            return null;
        }

        var say = settled && !old && IsNew(words, mark) && IsOnScreen(text);
        var first = words is not null && showing.Add(words);
        mark.Words = words;
        return say && first ? (words!, urgent) : null;
    }

    private static string? Shows(TextBlock text) => text.IsEffectivelyVisible && text.Text is { Length: > 0 } shown ? shown : null;

    // why: an error that comes while its page opens must not be lost; no layout may follow, so it is looked at again
    private bool IsKeptBack(Mark mark, string? words, bool urgent, bool opening)
    {
        if (!opening || !urgent || !IsNew(words, mark))
        {
            return false;
        }

        mark.Words = null;
        _ = LookAgain();
        return true;
    }

    // why: picking a card shows the refusal it already had, and the person only opened it
    private static bool IsOld(TextBlock text, Mark mark)
    {
        var old = !ReferenceEquals(mark.Of, text.DataContext) && text.Classes.Contains("on-change");
        mark.Of = text.DataContext;
        return old;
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

    private bool IsNew(string? words, Mark mark) => words is not null && !string.Equals(words, mark.Words, StringComparison.Ordinal) && !_showing.Contains(words);

    private bool IsOnScreen(TextBlock text) => text.TranslatePoint(default, view) is { } at && new Rect(at, text.Bounds.Size).Intersects(new Rect(view.Bounds.Size));

    // False while the page around the text is only being opened.
    private bool IsSettled(TextBlock text, DateTimeOffset now)
    {
        if (text.FindAncestorOfType<UserControl>() is not { } page)
        {
            return true;
        }

        if (!page.IsEffectivelyVisible)
        {
            _ = _pages.Remove(page);
            return false;
        }

        if (!_pages.TryGetValue(page, out var opened))
        {
            _pages.Add(page, opened = new Mark { At = now });
        }

        return now - opened.At >= _opening;
    }

    private sealed class Mark
    {
        // what a text stands for before it has been looked at in the view
        internal static readonly object Nobody = new();

        internal object? Of { get; set; } = Nobody;

        internal string? Words { get; set; }

        internal DateTimeOffset At { get; init; }
    }
}
