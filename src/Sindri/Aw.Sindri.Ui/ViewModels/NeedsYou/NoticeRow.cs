namespace Aw.Sindri.Ui.ViewModels.NeedsYou;

/// <summary>One notice in the Notices panel.</summary>
/// <param name="Id">The row's id.</param>
/// <param name="Title">The note's title.</param>
/// <param name="Reason">The note's body; may be empty.</param>
/// <param name="Age">How old it is.</param>
/// <param name="Since">When it was posted: what a clear names, so a later post of the same row stays.</param>
/// <param name="Route">Where a click goes; empty for nowhere.</param>
/// <param name="Workflow">The workflow that posted it; empty when the row has no subject.</param>
internal sealed record NoticeRow(string Id, string Title, string Reason, string Age, DateTimeOffset Since, string Route, string Workflow)
{
    /// <summary>True when there is a body to show.</summary>
    public bool HasReason => Reason.Length > 0;

    /// <summary>True when the workflow's name shows.</summary>
    public bool HasWorkflow => Workflow.Length > 0;

    /// <summary>The Dismiss button's accessible name.</summary>
    public string DismissName => $"{Labels.DismissNote} {Title}";
}
