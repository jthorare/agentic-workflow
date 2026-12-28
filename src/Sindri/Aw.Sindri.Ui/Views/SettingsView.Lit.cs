using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views;

/// <summary>Settings' found setting: the words a search named light up for a moment once its section is open.</summary>
internal sealed partial class SettingsView
{
    private const string LitClass = "lit";
    private static readonly TimeSpan _litFor = TimeSpan.FromSeconds(2);
    private TextBlock? _lit;
    private int _litTurn;

    // The words a search has typed, read before opening the section clears them.
    private string[] TypedWords() => _settings?.Filter.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];

    // The first shown text with every typed word, else with any. A search that matched only by a synonym lights nothing.
    private void Light(string[] words)
    {
        Unlight();
        if (words.Length == 0)
        {
            return;
        }

        var shown = SettingsBody.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && t.Text is { Length: > 0 }).ToArray();
        _lit = shown.FirstOrDefault(t => words.All(w => Says(t, w))) ?? shown.FirstOrDefault(t => words.Any(w => Says(t, w)));
        if (_lit is null)
        {
            return;
        }

        _lit.Classes.Add(LitClass);
        _lit.BringIntoView();
        var turn = ++_litTurn;
        _ = DispatcherTimer.RunOnce(
            () =>
            {
                if (turn == _litTurn)
                {
                    Unlight();
                }
            },
            _litFor);
    }

    private void Unlight()
    {
        _ = _lit?.Classes.Remove(LitClass);
        _lit = null;
    }

    private static bool Says(TextBlock block, string word) => block.Text!.Contains(word, StringComparison.OrdinalIgnoreCase); // why: only blocks with text are asked
}
