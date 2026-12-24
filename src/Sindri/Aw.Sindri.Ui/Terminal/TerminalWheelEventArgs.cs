namespace Aw.Sindri.Ui.Terminal;

/// <summary>Mouse wheel or trackpad scroll over an embedded terminal pane.</summary>
/// <param name="lines">Signed line delta: positive scrolls up / back into history, negative scrolls down / towards live.</param>
/// <param name="column">1-based terminal cell column under the pointer, or 0 when unknown.</param>
/// <param name="row">1-based terminal cell row under the pointer, or 0 when unknown.</param>
internal sealed class TerminalWheelEventArgs(int lines, int column, int row) : EventArgs
{
    /// <summary>Signed line delta: positive scrolls up / back, negative scrolls down / towards live.</summary>
    public int Lines { get; } = lines;

    /// <summary>1-based column under the pointer, or 0 when unknown.</summary>
    public int Column { get; } = column;

    /// <summary>1-based row under the pointer, or 0 when unknown.</summary>
    public int Row { get; } = row;
}
