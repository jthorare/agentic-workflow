using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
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
        keyboard.Button.PropertyChanged += OnResized;
        fit.PropertyChanged += OnResized;
    }

    // why: seen on the Duo at the largest text: the Wall's "Type" kept the width of 14 points under letters of 20. So a new text size measures the whole
    // button again, and all that holds it, once the pass under way has ended.
    private static void OnResized(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TemplatedControl.FontSizeProperty && sender is Button button)
        {
            Dispatcher.UIThread.Post(() => MeasureAgain(button), DispatcherPriority.Background);
        }
    }

    private static void MeasureAgain(Button button)
    {
        foreach (var part in button.GetVisualDescendants().OfType<Layoutable>())
        {
            part.InvalidateMeasure();
        }

        for (Visual? up = button; up is Layoutable held; up = up.GetVisualParent())
        {
            held.InvalidateMeasure();
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        // why: the width of the row decides, not what is left of it, so a longer name moves no button
        var compact = availableSize.Width < WordsFromEms * _fit.FontSize;
        _fit.Content = compact ? "Fit" : Long;
        _keyboard.Short = compact;
        return base.MeasureOverride(availableSize);
    }
}
