namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The Projects page's read-failure Retry (<see cref="ProjectsPageViewModel"/>, continued; #3063): a failed read keeps its code for a tooltip and has a button that reads again.</summary>
internal sealed partial class ProjectsPageViewModel
{
    /// <summary>The failed read's code and served detail, for the error line's tooltip; null when the last read worked.</summary>
    public string? ErrorDetail { get; private set => Set(ref field, value); }

#pragma warning disable CA1822, MA0041 // why: red stub, replaced by the fix
    /// <summary>The failing sources joined with " · "; empty when none fail.</summary>
    public string FreshnessProblems => string.Empty;

    /// <summary>The healthy sources and viewer joined with " · "; shown in subtle text beside failing sources.</summary>
    public string FreshnessOk => string.Empty;

    /// <summary>The failing sources' error codes for a tooltip; null when none.</summary>
    public string? FreshnessDetail => null;

    /// <summary>The Connect button's words when a failing source needs reconnect; null otherwise.</summary>
    public string? FreshnessReconnectText => null;

    /// <summary>True when a failing source asks for Connect / Reconnect.</summary>
    public bool FreshnessNeedsReconnect => false;

    /// <summary>True when a failing source has no reconnect fix and shows Retry.</summary>
    public bool FreshnessCanRetry => false;

    /// <summary>"Retry".</summary>
    public string RetryText => Labels.ProjectsRetry;
#pragma warning restore CA1822, MA0041

    /// <summary>Reads the list again after a failed read.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is shown.</returns>
    internal Task Retry(CancellationToken cancellationToken) => _url is { } url ? Read(url, cancellationToken) : Task.CompletedTask;
}
