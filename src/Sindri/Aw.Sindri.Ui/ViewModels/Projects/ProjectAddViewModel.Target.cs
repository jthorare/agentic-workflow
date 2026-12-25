namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The sheet's target date input (#3240, <see cref="ProjectAddViewModel"/> continued): the project sheet's reading (#3244), its preview and error, and Save gating.</summary>
internal sealed partial class ProjectAddViewModel
{
    private TargetDateReading _targetRead = TargetDateReader.Empty;

    /// <summary>The target date, typed as a date word or yyyy-MM-dd; empty for none.</summary>
    public string Target
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            ReadTarget();
        }
    } = string.Empty;

    /// <summary>The date read from <see cref="Target"/> ("Sat 5 Dec 2026"), or empty.</summary>
    public string TargetPreview { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Why <see cref="Target"/> couldn't be read, or empty.</summary>
    public string TargetError
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(CanSave));
        }
    } = string.Empty;

    private void ReadTarget()
    {
        _targetRead = TargetDateReader.Read(Target, DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));
        TargetPreview = _targetRead.Preview;
        TargetError = _targetRead.Error;
    }
}
