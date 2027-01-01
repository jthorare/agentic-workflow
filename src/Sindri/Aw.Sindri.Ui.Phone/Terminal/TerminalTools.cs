using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// "Type" and "Fit to phone", which a screen puts on the row of the session's name. A row too narrow for their words beside a name gets short ones:
/// "Fit", and a drawing for "Hide keyboard".
/// </summary>
internal sealed class TerminalTools : StackPanel
{
    // why: the two buttons take about 17 of these with their words, and a name beside them needs 11 more
    private const double WordsFromEms = 28;
    private const string Long = "Fit to phone";
    private readonly TerminalKeyboard _keyboard;
    private readonly ToggleButton _fit;

    internal TerminalTools(TerminalKeyboard keyboard, ToggleButton fit)
    {
        (_keyboard, _fit) = (keyboard, fit);
        keyboard.Button.Margin = fit.Margin = default;   // the row of the name spaces them
        Orientation = Orientation.Horizontal;
        Spacing = 8;
        VerticalAlignment = VerticalAlignment.Center;
        Classes.Add("terminal-tools");
        Classes.Add("beside");
        Children.Add(keyboard.Button);
        Children.Add(fit);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        InvalidateArrange();   // why: Avalonia keeps the old arrange when a new height alone measures this again and the row's own place stays
        // why: the width of the row decides, not what is left of it, so a longer name moves no button
        var compact = availableSize.Width < WordsFromEms * _fit.FontSize;
        _fit.Content = compact ? "Fit" : Long;
        foreach (var part in _fit.GetVisualDescendants().OfType<Layoutable>())
        {
            part.InvalidateArrange();   // why: a new text size can leave the button's own place as it was, and its word would keep the old width
        }

        _keyboard.Short = compact;
        return base.MeasureOverride(availableSize);
    }
}
