using Aw.Sindri.Contracts.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The sheet of a Linear project the owner leads (#4509, <see cref="ProjectSheetViewModel"/> continued): it takes typed branches, work items and notes here and everything else in Linear.</summary>
internal sealed partial class ProjectSheetViewModel
{
    /// <summary>True when Edit opens the form: an attached, hand-made or led card that is not hidden.</summary>
    public bool CanEditSources { get; private set => Set(ref field, value); }

    /// <summary>True for a led card on the page: the form holds the typed sources and the notes only, with the line that points at Linear.</summary>
    public bool EditsInLinear { get; private set => Set(ref field, value); }

#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    /// <summary>The led form's line: everything else is edited in Linear.</summary>
    public string EditInLinearText => Labels.ProjectLedEditInLinear;
#pragma warning restore CA1822, MA0041

    // A change that names nothing: a led project's write refuses it (SND-PROJECT-004), so the led form closes without a call.
    private static bool IsEmpty(ProjectChange change) =>
        change is { Name: null, State: null, ClearState: false, Links: null, Target: null, ClearTarget: false, Notes: null, ClearNotes: false, Branches: null, Items: null };
}
