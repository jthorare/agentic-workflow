using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views;

/// <summary>Settings' found setting: the words a search named light up for a moment once its section is open, and its control takes the focus.</summary>
internal sealed partial class SettingsView
{
    private const string LitClass = "lit";

    // How far above a setting's label its control can sit: the text size's slider is the farthest.
    private const int RowDepth = 3;
    private readonly DispatcherTimer _litTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private TextBlock? _lit;

    /// <summary>How long the found setting stays lit.</summary>
    internal TimeSpan LitFor
    {
        get => _litTimer.Interval;
        set => _litTimer.Interval = value;
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Unlight();
        base.OnDetachedFromVisualTree(e);
    }

    // The words a search has typed, read before opening the section clears them.
    private string[] TypedWords() => _settings?.Filter.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];

    // The shown text that holds every typed word: a setting's own label before other words, a heading last. A search that
    // matched only by a synonym lights nothing.
    private void Light(string[] words)
    {
        Unlight();
        if (words.Length == 0)
        {
            return;
        }

        _lit = SettingsBody.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && words.All(w => Says(t, w)))
            .OrderBy(Rank)
            .FirstOrDefault();
        if (_lit is null)
        {
            return;
        }

        _lit.Classes.Add(LitClass);
        _lit.BringIntoView();
        _litTimer.Start();
    }

    private void Unlight()
    {
        _litTimer.Stop();
        _ = _lit?.Classes.Remove(LitClass);
        _lit = null;
    }

    private static bool Says(TextBlock block, string word) => block.Text?.Contains(word, StringComparison.OrdinalIgnoreCase) == true;

    private static int Rank(TextBlock block) => block.Classes.Contains("body-strong") ? 0 : block.Classes.Contains("detail-title") ? 2 : 1;

    // The control of the row the lit text stands in; null when the text has none. The climb ends at a card's border and at
    // anything that holds another setting's label.
    private static InputElement? RowControl(TextBlock? label)
    {
        Visual? node = label;
        for (var level = 0; level <= RowDepth && node is not null and not Border { TemplatedParent: null }; level++)
        {
            var inside = node.GetVisualDescendants().ToArray();
            if (inside.OfType<TextBlock>().Any(t => t != label && t.Classes.Contains("body-strong")))
            {
                return null;
            }

            if (inside.Prepend(node).OfType<InputElement>().FirstOrDefault(Leads) is { } control)
            {
                return control;
            }

            node = node.GetVisualParent();
        }

        return null;
    }

    // A lit text whose row has no control of its own (a step's title, a heading, a note): the control it is part of, else the first one after it.
    private InputElement? NearControl(TextBlock? lit) =>
        lit is null
            ? null
            : lit.GetVisualAncestors().TakeWhile(a => a != SettingsBody).OfType<InputElement>().FirstOrDefault(Leads)
                ?? SettingsBody.GetVisualDescendants().SkipWhile(v => v != lit).OfType<InputElement>().FirstOrDefault(Leads);

    // A "Reset" is never where a search lands: a second Enter would undo the setting.
    private static bool Leads(InputElement control) => Takes(control) && !(control is Button && control.Classes.Contains("reset"));

    private static bool Takes(InputElement control) => control.Focusable && control.IsEffectivelyVisible && control.IsEffectivelyEnabled;
}
