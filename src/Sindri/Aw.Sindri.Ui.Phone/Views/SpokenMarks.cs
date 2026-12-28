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
/// showed at the last look, as a row that is made anew does.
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

    /// <summary>Notes every text that gets a mark from now on. Only texts: what a person types is never read.</summary>
    internal static void Watch()
    {
        if (_watching)
        {
            return;
        }

        _watching = true;
        _ = AutomationProperties.LiveSettingProperty.Changed.AddClassHandler<TextBlock>(static (text, _) => _ = _marked.GetValue(text, static _ => new Mark()));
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
                mark.Words = null;
                continue;
            }

            var settled = IsSettled(text, now);
            var words = text.IsEffectivelyVisible && text.Text is { Length: > 0 } shown ? shown : null;
            if (words is not null && showing.Add(words) && settled && IsNew(words, mark) && IsOnScreen(text))
            {
                news.Add((words, AutomationProperties.GetLiveSetting(text) == AutomationLiveSetting.Assertive));
            }

            mark.Words = words;
        }

        _showing = showing;
        foreach (var (words, urgent) in news.OrderByDescending(static one => one.Urgent))
        {
            voice.Say(words, urgent);
        }
    }

    private bool IsNew(string words, Mark mark) => !string.Equals(words, mark.Words, StringComparison.Ordinal) && !_showing.Contains(words);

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
        internal string? Words { get; set; }

        internal DateTimeOffset At { get; init; }
    }
}
