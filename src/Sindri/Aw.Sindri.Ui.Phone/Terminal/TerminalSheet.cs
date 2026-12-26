using Avalonia.Controls;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>One session's terminal over the tabs. It streams only while it is seen, and starts again when the link or the app comes back.</summary>
/// <param name="open">Opens the terminal.</param>
internal sealed class TerminalSheet(Func<IWallTerminal> open) : ObservableObject, IPhoneTab, IDisposable
{
    private IWallTerminal? _terminal;

    /// <inheritdoc />
    /// <remarks>The terminal follows its session by itself.</remarks>
    public PhoneCommand Reload { get; } = new(static () => { });

    /// <summary>Gets what draws the terminal, or null while nobody sees it.</summary>
    public Control? View => _terminal?.View;

    /// <inheritdoc />
    public Control? Tools { get; private set; }

    /// <inheritdoc />
    public void Shown(bool on)
    {
        if (on == (_terminal is not null))
        {
            return;
        }

        var closed = _terminal;
        _terminal = on ? open() : null;
        Tools = _terminal?.TakeTools();
        OnChanged(nameof(View));
        OnChanged(nameof(Tools));
        closed?.Dispose();
    }

    public void Dispose() => Shown(on: false);
}
