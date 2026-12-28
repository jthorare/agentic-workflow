namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>The colour of a work row's state dot; the second line says the same in words.</summary>
internal enum PaletteDot
{
    /// <summary>No state with a colour of its own.</summary>
    Quiet,

    /// <summary>At work.</summary>
    Running,

    /// <summary>Waits on somebody.</summary>
    Waiting,

    /// <summary>Failed.</summary>
    Failed,
}
