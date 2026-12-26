namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>A project sheet's PR count or PR row asked to open that PR's review page (#2971).</summary>
internal sealed class ProjectPrRequestedEventArgs(string repo, int number) : EventArgs
{
    /// <summary>owner/name.</summary>
    public string Repo { get; } = repo;

    /// <summary>The pull request number.</summary>
    public int Number { get; } = number;
}
