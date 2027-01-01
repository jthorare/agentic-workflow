using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// What a person types with: a box nobody sees, which brings up the phone's keyboard and keeps no text, and a bar of the keys that keyboard lacks. Each
/// key is told at once; nothing is held, joined or timed here.
/// </summary>
internal sealed class TerminalInput
{
    private readonly Action<string> _send;
    private readonly Action<string> _offer;
    private readonly ToggleButton _ctrl = new() { Content = "Ctrl", Classes = { "phone", "key" } };

    /// <summary>Makes the box and the bar.</summary>
    /// <param name="send">Takes the message of one key or a short text.</param>
    /// <param name="offer">Takes text that is too long for a key or has a line break, which a person may be asked about first.</param>
    /// <param name="paste">Pastes the clipboard.</param>
    internal TerminalInput(Action<string> send, Action<string> offer, Action paste)
    {
        (_send, _offer) = (send, offer);
        // why: it lies under the terminal and is as big, unseen and untouched: a tap on the terminal gives it the keyboard
        Box = new TextBox { Opacity = 0, IsHitTestVisible = false };
        AutomationProperties.SetName(Box, "Terminal input");

        // why: a terminal takes what was typed, not what the keyboard would rather it said
        TextInputOptions.SetIsSensitive(Box, value: true);
        TextInputOptions.SetShowSuggestions(Box, value: false);
        TextInputOptions.SetAutoCapitalization(Box, value: false);
        // why: after Done, Avalonia closes the keyboard and leaves the box its focus, so each command would end with the keyboard gone
        TextInputOptions.SetReturnKeyType(Box, TextInputReturnKeyType.Return);
        Box.AddHandler(InputElement.TextInputEvent, (_, e) => Typed(e), RoutingStrategies.Tunnel);
        Box.AddHandler(InputElement.KeyDownEvent, (_, e) => Pressed(e, paste), RoutingStrategies.Tunnel);
        var bar = new KeyRow();
        Control[] keys =
        [
            Key("Esc", "Esc", () => Bare(TerminalSocketMessages.Key("Escape"))),
            Key("Tab", "Tab", () => Bare(TerminalSocketMessages.Key("Tab"))),
            Dress(_ctrl, "Ctrl"),
            Key("←", "Left", () => Bare(TerminalSocketMessages.Key("Left"))),
            Key("↑", "Up", () => Bare(TerminalSocketMessages.Key("Up"))),
            Key("↓", "Down", () => Bare(TerminalSocketMessages.Key("Down"))),
            Key("→", "Right", () => Bare(TerminalSocketMessages.Key("Right"))),
            Key("Paste", "Paste", paste),
        ];
        bar.Keys.AddRange(keys);
        bar.Apart = keys[^1];   // why: a finger that misses the arrow must not paste

        bar.AddHandler(Button.ClickEvent, (_, _) => TakeKeyboard());
        bar.DetachedFromVisualTree += (_, _) => _ctrl.IsChecked = false;   // why: a Ctrl left on would change the first key typed after coming back
        Bar = bar;
    }

    /// <summary>Gets the box that holds the keyboard's focus.</summary>
    internal TextBox Box { get; }

    /// <summary>Gets the key bar.</summary>
    internal Control Bar { get; }

    /// <summary>Gets or sets a value indicating whether anything can be typed.</summary>
    internal bool Enabled
    {
        get => Bar.IsEnabled;
        set
        {
            (Bar.IsEnabled, Box.IsEnabled) = (value, value);
            _ctrl.IsChecked &= value;
        }
    }

    // why: with two terminals on screen, what is typed next must go where the person just tapped
    private void TakeKeyboard()
    {
        if (!Box.IsFocused && TopLevel.GetTopLevel(Box)?.FocusManager?.GetFocusedElement() is TextBox other
            && string.Equals(AutomationProperties.GetName(other), AutomationProperties.GetName(Box), StringComparison.Ordinal))
        {
            _ = Box.Focus();
        }
    }

    private static Button Key(string face, string name, Action tap)
    {
        var button = Dress(new Button { Content = face, Classes = { "phone", "key" } }, name);
        button.Click += (_, _) => tap();
        return button;
    }

    // why: a key that took the focus would put the keyboard away
    private static T Dress<T>(T button, string name)
        where T : Button
    {
        (button.Focusable, button.MinHeight, button.MinWidth, button.Padding, button.Margin) = (false, 44, 0, new Thickness(0), new Thickness(1, 1, 0, 1));   // why: a point between keys, so that eight of them are 44 wide on the closed phone
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(button, name);
        return button;
    }

    // why: Ctrl with a key that has no chord would type that key alone, which is not what was asked for
    private void Bare(string message)
    {
        if (_ctrl.IsChecked == true)
        {
            _ctrl.IsChecked = false;
            return;
        }

        _send(message);
    }

    private void Typed(TextInputEventArgs e)
    {
        e.Handled = true;   // the box stays empty
        if (e.Text is not { Length: > 0 } text)
        {
            return;
        }

        if (string.Equals(text.ReplaceLineEndings("\n"), "\n", StringComparison.Ordinal))
        {
            Bare(TerminalSocketMessages.Key("Enter"));
        }
        else if (_ctrl.IsChecked == true)
        {
            _ctrl.IsChecked = false;
            if (TerminalSocketMessages.FromKey("Ctrl+" + text, text: null) is { } chord)
            {
                _send(chord);
            }
        }
        else if (text.Length > 1000 || text.AsSpan().ContainsAny('\r', '\n'))
        {
            // why: a line break typed as text runs the line at once, and dictation can hand over more than one key message holds
            _offer(text);
        }
        else
        {
            _send(TerminalSocketMessages.Text(text));
        }
    }

    // The key's name as TerminalSocketMessages reads it: "Ctrl+Alt+Shift+Tab".
    private static string Name(KeyEventArgs e, bool ctrl) =>
        (ctrl ? "Ctrl+" : string.Empty)
        + (e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? "Alt+" : string.Empty)
        + (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "Shift+" : string.Empty)
        + e.Key;

    private void Pressed(KeyEventArgs e, Action paste)
    {
        if (e.Key == Avalonia.Input.Key.V && e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            e.Handled = true;
            paste();
            return;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || _ctrl.IsChecked == true;

        // why: with Ctrl on, a soft keyboard's letter arrives as text only, and is turned into the chord there
        var letter = e.Key is >= Avalonia.Input.Key.A and <= Avalonia.Input.Key.Z;
        if ((letter && e.KeyModifiers == KeyModifiers.None) || TerminalSocketMessages.FromKey(Name(e, ctrl), text: null) is not { } message)
        {
            return;
        }

        e.Handled = true;
        _ctrl.IsChecked = false;
        if (letter || !ctrl)   // why: only a letter has a Ctrl chord; Ctrl+Return would go out as a plain Return, which nobody pressed
        {
            _send(message);
        }
    }
}
