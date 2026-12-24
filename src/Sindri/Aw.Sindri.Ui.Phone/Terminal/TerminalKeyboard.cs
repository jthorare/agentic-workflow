using Avalonia.Controls.Platform;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>Whether the phone's keyboard is up for one terminal.</summary>
internal sealed class TerminalKeyboard
{
    private InputPaneState? _pane;

    /// <summary>Whether the keyboard is up, or on its way, for a terminal.</summary>
    internal static bool IsUp(bool focused, InputPaneState? pane) => throw new NotSupportedException();

    /// <summary>The phone's keyboard opened or closed.</summary>
    internal void PaneChanged(InputPaneState state)
    {
        _pane = state;
        throw new NotSupportedException(_pane.ToString());
    }
}
