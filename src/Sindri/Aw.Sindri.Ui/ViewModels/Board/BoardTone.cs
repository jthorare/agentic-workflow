namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The colour family of a chip on a board card; the chip's words carry the meaning.</summary>
internal enum BoardTone
{
    /// <summary>Ink greys.</summary>
    Neutral,

    /// <summary>Green: nothing is in the way.</summary>
    Ok,

    /// <summary>Amber outline: it waits on somebody.</summary>
    Waiting,

    /// <summary>Red: it is broken.</summary>
    Error,

    /// <summary>Blue: it is running.</summary>
    Running,
}
