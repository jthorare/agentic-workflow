namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Raised when a board card's "Open run" action asks to navigate to a workflow run detail page.</summary>
/// <param name="runId">The workflow run id ('&lt;slug&gt;@&lt;revision&gt;:&lt;occurrence&gt;').</param>
internal sealed class BoardWorkflowRunEventArgs(string runId) : EventArgs
{
    /// <summary>The workflow run id to open ('workflow-run/&lt;RunId&gt;').</summary>
    public string RunId { get; } = runId;
}
