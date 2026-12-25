namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The Projects page's read-failure Retry (<see cref="ProjectsPageViewModel"/>, continued; #3063): a failed read keeps its code for a tooltip and has a button that reads again.</summary>
internal sealed partial class ProjectsPageViewModel
{
    /// <summary>The failed read's code and served detail, for the error line's tooltip; null when the last read worked.</summary>
    public string? ErrorDetail { get; private set => Set(ref field, value); }

#pragma warning disable CA1822, MA0041 // why: a fixed word is a property because the view binds it
    /// <summary>"Retry".</summary>
    public string RetryText => Labels.ProjectsRetry;
#pragma warning restore CA1822, MA0041

    /// <summary>Reads the list again after a failed read.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is shown.</returns>
    internal Task Retry(CancellationToken cancellationToken) => _url is { } url ? Read(url, cancellationToken) : Task.CompletedTask;
}
