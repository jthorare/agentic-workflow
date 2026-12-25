namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The sheet's target date input (#3244, <see cref="ProjectSheetViewModel"/> continued): live date preview, error, and Save gating.</summary>
internal sealed partial class ProjectSheetViewModel
{
    /// <summary>The date read from <see cref="EditTarget"/> ("Sat 5 Dec 2026"), or empty.</summary>
    public string EditTargetPreview { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Why <see cref="EditTarget"/> couldn't be read, or empty.</summary>
    public string EditTargetError { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when Save can be pressed: no write is in flight and the target date is empty or valid.</summary>
    public bool CanSave => !IsSaving && (!CanEdit || EditTargetError.Length == 0);

    private void ClearTarget() => (EditTargetPreview, EditTargetError) = (string.Empty, string.Empty);
}
