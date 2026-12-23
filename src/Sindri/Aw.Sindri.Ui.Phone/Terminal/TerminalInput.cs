using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// What a person types with: a box nobody sees, which brings up the phone's keyboard and keeps no text, and a bar of the keys that keyboard lacks. Each
/// key is told at once; nothing is held, joined or timed here.
/// </summary>
internal sealed class TerminalInput
{
    private readonly Action<string> _send;
    private readonly ToggleButton _ctrl = new() { Content = "Ctrl" };

    internal TerminalInput(Action<string> send, Action paste)
    {
        _send = send;
        // why: it lies under the terminal and is as big, unseen and untouched: a tap on the terminal gives it the keyboard
        Box = new TextBox { Opacity = 0, IsHitTestVisible = false };
        AutomationProperties.SetName(Box, "Terminal input");

        // why: a terminal takes what was typed, not what the keyboard would rather it said
        TextInputOptions.SetIsSensitive(Box, value: true);
        TextInputOptions.SetShowSuggestions(Box, value: false);
        TextInputOptions.SetAutoCapitalization(Box, value: false);
        Box.AddHandler(InputElement.TextInputEvent, (_, e) => Typed(e), RoutingStrategies.Tunnel);
        Box.AddHandler(InputElement.KeyDownEvent, (_, e) => Pressed(e, paste), RoutingStrategies.Tunnel);
        // why: star columns, not a UniformGrid: that rounds each column up, and the last key then hangs off the closed phone
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*,*,*,*") };
        Control[] keys =
        [
            Key("Esc", "Esc", () => Send(TerminalSocketMessages.Key("Escape"))),
            Key("Tab", "Tab", () => Send(TerminalSocketMessages.Key("Tab"))),
            Dress(_ctrl, "Ctrl"),
            Key("←", "Left", () => Send(TerminalSocketMessages.Key("Left"))),
            Key("↑", "Up", () => Send(TerminalSocketMessages.Key("Up"))),
            Key("↓", "Down", () => Send(TerminalSocketMessages.Key("Down"))),
            Key("→", "Right", () => Send(TerminalSocketMessages.Key("Right"))),
            Key("Paste", "Paste", paste),
        ];
        for (var i = 0; i < keys.Length; i++)
        {
            Grid.SetColumn(keys[i], i);
            bar.Children.Add(keys[i]);
        }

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

    private static Button Key(string face, string name, Action tap)
    {
        var button = Dress(new Button { Content = face }, name);
        button.Click += (_, _) => tap();
        return button;
    }

    // why: a key that took the focus would put the keyboard away
    private static T Dress<T>(T button, string name)
        where T : Button
    {
        (button.Focusable, button.MinHeight, button.MinWidth, button.Padding, button.Margin) = (false, 44, 0, new Thickness(0), new Thickness(1));
        (button.HorizontalAlignment, button.HorizontalContentAlignment, button.VerticalContentAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Center, VerticalAlignment.Center);
        AutomationProperties.SetName(button, name);
        return button;
    }

    private void Send(string message)
    {
        _ctrl.IsChecked = false;
        _send(message);
    }

    private void Typed(TextInputEventArgs e)
    {
        e.Handled = true;   // the box stays empty
        if (e.Text is not { Length: > 0 } text)
        {
            return;
        }

        if (string.Equals(text, "\n", StringComparison.Ordinal) || string.Equals(text, "\r", StringComparison.Ordinal))
        {
            Send(TerminalSocketMessages.Key("Enter"));
        }
        else if (_ctrl.IsChecked == true && TerminalSocketMessages.FromKey("Ctrl+" + text, text: null) is { } chord)
        {
            Send(chord);
        }
        else
        {
            // why: dictation can hand over more than one key message holds
            Send(text.Length > 1000 ? TerminalSocketMessages.Paste(text) : TerminalSocketMessages.Text(text));
        }
    }

    private void Pressed(KeyEventArgs e, Action paste)
    {
        if (e.Key == Avalonia.Input.Key.V && e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            e.Handled = true;
            paste();
            return;
        }

        var name = (e.KeyModifiers.HasFlag(KeyModifiers.Control) || _ctrl.IsChecked == true ? "Ctrl+" : string.Empty)
            + (e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? "Alt+" : string.Empty)
            + (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "Shift+" : string.Empty)
            + e.Key;

        // why: with Ctrl on, a soft keyboard's letter arrives as text only, and is turned into the chord there
        var chordFromTheBar = e.Key is >= Avalonia.Input.Key.A and <= Avalonia.Input.Key.Z && e.KeyModifiers == KeyModifiers.None;
        if (!chordFromTheBar && TerminalSocketMessages.FromKey(name, text: null) is { } message)
        {
            e.Handled = true;
            Send(message);
        }
    }
}
