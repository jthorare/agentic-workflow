using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Views.Agents;

/// <summary>
/// The one place that reads what a key typed, for every view that types into an agent's terminal (issue 7054). A key press carries its character in KeySymbol, but on X11
/// Avalonia leaves that empty for a character its Key enum has no name for: Shift with a digit, an umlaut, the euro sign, a composed accent. The character then comes
/// only as a text input, and only when nobody took the key. So such a key is left untaken for Avalonia, hidden from the page around the terminal, and sent with its text.
/// </summary>
internal sealed class TerminalTyping
{
    private readonly Action<string, string?> _send;
    private TopLevel? _top;
    private (KeyEventArgs Press, string Name)? _waiting;

    /// <summary>Starts reading the text typed in <paramref name="terminal"/>.</summary>
    /// <param name="terminal">The control whose keys go to the agent.</param>
    /// <param name="send">Sends one key: its route name and the text it typed, or null for a key with no text.</param>
    internal TerminalTyping(Control terminal, Action<string, string?> send)
    {
        _send = send;
        terminal.AddHandler(InputElement.TextInputEvent, OnText, RoutingStrategies.Tunnel);
        terminal.AttachedToVisualTree += (_, _) => Follow(TopLevel.GetTopLevel(terminal));
        terminal.DetachedFromVisualTree += (_, _) => Follow(top: null);
    }

    /// <summary>Takes a key that belongs to the agent: sends it now, or once its text arrives.</summary>
    /// <param name="press">The key press.</param>
    /// <param name="name">Its route name, from <see cref="TerminalKeyNames.From"/>.</param>
    internal void Take(KeyEventArgs press, string name)
    {
        press.Handled = true;
        var symbol = Symbol(press);
        if (_top is not null && string.IsNullOrEmpty(symbol) && MayType(press, name))
        {
            _waiting = (press, name);
            return;
        }

        _waiting = null;
        _send(name, symbol);
    }

#pragma warning disable RS0030 // why: the one reader of KeySymbol; OnText covers the keys it is empty for
    private static string? Symbol(KeyEventArgs press) => press.KeySymbol;
#pragma warning restore RS0030

    // A key with no command modifier that is neither a paste nor a key tmux has a name for (Enter, the arrows, F1).
    private static bool MayType(KeyEventArgs press, string name) =>
        (press.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.None && !TerminalKeyNames.IsPaste(name) && TerminalSocketMessages.FromKey(name, text: null) is null;

    private void Follow(TopLevel? top)
    {
        _top?.RemoveHandler(InputElement.KeyDownEvent, OnPressLeaves);
        _waiting = null;
        _top = top;
        _top?.AddHandler(InputElement.KeyDownEvent, OnPressLeaves, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    // The window is the last stop of a key press: every shortcut on the way saw a taken key, and Avalonia sees an untaken one, so it raises the text.
    private void OnPressLeaves(object? sender, KeyEventArgs e)
    {
        if (_waiting is { } waiting && ReferenceEquals(waiting.Press, e))
        {
            e.Handled = false;
        }
    }

    private void OnText(object? sender, TextInputEventArgs e)
    {
        if (_waiting is not { } waiting)
        {
            return;
        }

        _waiting = null;
        e.Handled = true;
        _send(waiting.Name, e.Text);
    }
}
