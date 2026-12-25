namespace Aw.Sindri.Ui.ViewModels.Queue;

/// <summary>A workflow run under way, on Home's Running panel (#6180).</summary>
/// <param name="Run">The run's id.</param>
/// <param name="Name">The workflow's name.</param>
internal sealed record HomeRunViewModel(string Run, string Name)
{
    /// <summary>The line under the name.</summary>
    public string Meta => Labels.HomeRunMeta(Run);

    /// <summary>What the row is, for a screen reader.</summary>
    public string AccessibleName => Name + ", " + Meta;
}
