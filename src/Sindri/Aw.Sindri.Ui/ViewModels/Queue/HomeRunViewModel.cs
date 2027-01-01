namespace Aw.Sindri.Ui.ViewModels.Queue;

/// <summary>A workflow run or a board agent on Home's Running panel.</summary>
/// <param name="Run">The workflow run id or the agent's session ref.</param>
/// <param name="Provider">The agent provider label on a session row.</param>
/// <param name="Name">The workflow's name.</param>
internal sealed record HomeRunViewModel(string Run, string Name, string? Provider = null)
{
    /// <summary>The destination when the user opens this row.</summary>
    internal string Route => (Provider is null ? "workflow-run/" : "session/") + Run;

    /// <summary>The line under the name.</summary>
    public string Meta => Provider ?? Labels.HomeRunMeta(Run);

    /// <summary>What the row is, for a screen reader.</summary>
    public string AccessibleName => Name + ", " + Meta;
}
