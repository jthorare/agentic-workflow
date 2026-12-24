using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Layout;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// The phone's keyboard for one terminal: the button that opens it and puts it away, which says which of the two it will do. A focused box is not
/// enough to say the keyboard is up: the phone can put it away by itself, and the box keeps its focus, so a hardware keyboard goes on typing.
/// </summary>
internal sealed class TerminalKeyboard
{
    private readonly TextBox _box;
    private readonly TextBlock _open = new() { Text = "Type", HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _hide = new() { Text = "Hide keyboard", HorizontalAlignment = HorizontalAlignment.Center };
    private IInputPane? _watched;
    private InputPaneState? _pane;   // what the phone has said since the box got its focus

    /// <param name="box">The box that brings up the keyboard.</param>
    internal TerminalKeyboard(TextBox box)
    {
        _box = box;

        // why: both words lie in it and one is seen, so it is as wide either way and nothing beside it moves.
        // It takes no focus: that would put the keyboard away before the tap asked which way to go
        Button = new Button { Content = new Panel { Children = { _open, _hide } }, Margin = new(0, 0, 8, 8), MinHeight = 44, IsEnabled = false, Focusable = false };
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
        (_open.Opacity, _hide.Opacity) = Up ? (0, 1) : (1, 0);
        AutomationProperties.SetName(Button, (Up ? _hide : _open).Text);
    }

    private void Watch(IInputPane? pane)
    {
        _watched?.StateChanged -= OnPane;
        _watched = pane;
        pane?.StateChanged += OnPane;
    }

    private void OnPane(object? sender, InputPaneStateEventArgs e) => PaneChanged(e.NewState);
}
