namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The sheet's target date input (#3244, <see cref="ProjectSheetViewModel"/> continued): live date preview, error, and Save gating.</summary>
internal sealed partial class ProjectSheetViewModel
{
    private TargetDateReading _targetRead = TargetDateReader.Empty;

    /// <summary>The form's target date, typed as a date word or yyyy-MM-dd; empty for none.</summary>
    public string EditTarget
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            ReadTarget();
        }
    } = string.Empty;

    /// <summary>The date read from <see cref="EditTarget"/> ("Sat 5 Dec 2026"), or empty.</summary>
    public string EditTargetPreview { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Why <see cref="EditTarget"/> couldn't be read, or empty.</summary>
    public string EditTargetError
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(EditTargetInvalid));
            OnChanged(nameof(CanSave));
        }
    } = string.Empty;

    /// <summary>True when <see cref="EditTarget"/> holds text that doesn't read as a date.</summary>
    public bool EditTargetInvalid => EditTargetError.Length > 0;

    /// <summary>True when Save can be pressed: no write is in flight and the target date is empty or valid.</summary>
    public bool CanSave => !IsSaving && (!CanEdit || EditTargetError.Length == 0);

    private string TargetIso() => _targetRead.Iso ?? string.Empty;

    private void ReadTarget()
    {
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        _targetRead = TargetDateReader.Read(EditTarget, today);
        EditTargetPreview = _targetRead.Preview;
        EditTargetError = _targetRead.Error;
    }

    private void ClearTarget()
    {
        _targetRead = TargetDateReader.Empty;
        EditTarget = string.Empty;
        EditTargetPreview = string.Empty;
        EditTargetError = string.Empty;
    }
}
