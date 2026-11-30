namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The sheet of a Linear project the owner leads (#4509, <see cref="ProjectSheetViewModel"/> continued): it takes typed branches, work items and notes here and everything else in Linear.</summary>
internal sealed partial class ProjectSheetViewModel
{
#pragma warning disable CA1822, MA0041 // stubs of the red commit: instance properties because the view binds them
    /// <summary>True when Edit opens the form: an attached, hand-made or led card that is not hidden.</summary>
    public bool CanEditSources => throw new NotSupportedException();

    /// <summary>True for a led card on the page: the form holds the typed sources and the notes only, with the line that points at Linear.</summary>
    public bool EditsInLinear => throw new NotSupportedException();

    /// <summary>The led form's line: everything else is edited in Linear.</summary>
    public string EditInLinearText => throw new NotSupportedException();
#pragma warning restore CA1822, MA0041
}
