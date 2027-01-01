using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Aw.Sindri.Ui.Phone.Layout;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// The phone's keyboard for one terminal: the button that opens it and puts it away, which says which of the two it will do. A focused box is not
/// enough to say the keyboard is up: the phone can put it away by itself, and the box keeps its focus, so a hardware keyboard goes on typing.
/// </summary>
internal sealed class TerminalKeyboard
{
    private readonly TextBox _box;
    // why: the rooms hold the button's width and are no text, so a screen reader finds only the word that shows
    private readonly WordRoom _openRoom = new() { Word = "Type" };
    private readonly WordRoom _hideRoom = new() { Word = "Hide keyboard" };
    // why: the app's texts wrap, and a button's word that wraps shows its first letters only
    private readonly TextBlock _word = new() { HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.NoWrap };
    private bool _short;
    // the drawing of the app's "Hide keyboard", for a row too narrow for the words
    private readonly Avalonia.Controls.Shapes.Path _away = new()
    {
        Width = 24,
        Height = 20,
        Stretch = Stretch.Uniform,
        StrokeThickness = 1.8,
        StrokeJoin = PenLineJoin.Round,
        StrokeLineCap = PenLineCap.Round,
        Data = Geometry.Parse("M2,3 H22 V15 H2 Z M6,7 H7 M11,7 H13 M17,7 H18 M8,11 H16 M9,19 L12,22 L15,19"),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private IInputPane? _watched;
    private InputPaneState? _pane;   // what the phone has said since the box got its focus

    /// <param name="box">The box that brings up the keyboard.</param>
    internal TerminalKeyboard(TextBox box)
    {
        _box = box;

        // why: both words have their room in it, so it is as wide with either and nothing beside it moves.
        // It takes no focus: that would put the keyboard away before the tap asked which way to go
        Button = new Button
        {
            Content = new Panel { Children = { _openRoom, _hideRoom, _word, _away } },
            Classes = { "phone", "tool" },
            Margin = new(0, 0, 8, 8),
            MinHeight = 44,
            MinWidth = 44,
            IsEnabled = false,
            Focusable = false,
        };
        _ = _away.Bind(Shape.StrokeProperty, _away.GetResourceObservable("Brush.Ink"));
        Button.Click += (_, _) => Tapped();
        Button.AttachedToVisualTree += (_, _) => Watch(TopLevel.GetTopLevel(Button)?.InputPane);
        Button.DetachedFromVisualTree += (_, _) => Watch(pane: null);

        // why: a fresh focus asks for the keyboard, which is then on its way up whatever the phone said before
        box.GotFocus += (_, _) =>
        {
            _pane = null;
            Name();
        };
        box.LostFocus += (_, _) => Name();
        Name();
    }

    /// <summary>Gets the button.</summary>
    internal Button Button { get; }

    /// <summary>Sets a value indicating whether the button shows a drawing in place of "Hide keyboard", for a narrow row.</summary>
    internal bool Short
    {
        set
        {
            _short = value;
            Name();
        }
    }

    private bool Up => IsUp(_box.IsFocused, _pane);

    /// <summary>Whether the keyboard is up, or on its way, for a terminal.</summary>
    /// <param name="focused">Whether the terminal's box has the focus.</param>
    /// <param name="pane">What the phone has said about its keyboard since then, or null for nothing.</param>
    /// <returns>True when it is.</returns>
    internal static bool IsUp(bool focused, InputPaneState? pane) => focused && pane != InputPaneState.Closed;

    /// <summary>Brings the keyboard up. One that is up stays.</summary>
    internal void Open()
    {
        if (_box.IsFocused && !Up)
        {
            Away();   // why: only a focus that changes brings the keyboard back
        }

        _ = _box.Focus();
    }

    /// <summary>The phone's keyboard opened or closed.</summary>
    /// <param name="state">Which of the two.</param>
    internal void PaneChanged(InputPaneState state)
    {
        _pane = state;
        Name();
    }

    private void Tapped()
    {
        if (Up)
        {
            Away();
        }
        else
        {
            Open();
        }
    }

    private void Away() => _ = TopLevel.GetTopLevel(_box)?.FocusManager?.Focus(element: null);

    private void Name()
    {
        var word = Up ? _hideRoom.Word : _openRoom.Word;
        var drawn = Up && _short;
        _hideRoom.IsVisible = !_short;
        (_word.Text, _word.IsVisible, _away.IsVisible) = (word, !drawn, drawn);
        AutomationProperties.SetName(Button, word);
    }

    private void Watch(IInputPane? pane)
    {
        _watched?.StateChanged -= OnPane;
        _watched = pane;
        pane?.StateChanged += OnPane;
    }

    private void OnPane(object? sender, InputPaneStateEventArgs e) => PaneChanged(e.NewState);
}
