namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Where the read of a board's outcomes stands.</summary>
internal enum OutcomesState
{
    /// <summary>No board is drawn.</summary>
    None,

    /// <summary>The first read is on its way.</summary>
    Loading,

    /// <summary>They were read.</summary>
    Loaded,

    /// <summary>The last read failed.</summary>
    Error,
}
