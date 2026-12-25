namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>One stable state button in the inline row state picker (#2962): updated in place so Move and Type never destroy focused buttons.</summary>
internal sealed class ProjectPickerOption(ProjectStateChoice choice) : ObservableObject
{
    public ProjectStateChoice Choice { get; } = choice;
    public string Word => Choice.Word;
    public bool IsPicked { get; internal set => Set(ref field, value); }
    public bool IsShown { get; internal set => Set(ref field, value); } = true;
}
