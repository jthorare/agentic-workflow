using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The Projects page's read-failure Retry and failing-freshness actions (<see cref="ProjectsPageViewModel"/>, continued; #3063, #2805).</summary>
internal sealed partial class ProjectsPageViewModel
{
    /// <summary>The failed read's code and served detail, for the error line's tooltip; null when the last read worked.</summary>
    public string? ErrorDetail { get; private set => Set(ref field, value); }

    /// <summary>The failing sources joined with " · "; empty when none fail.</summary>
    public string FreshnessProblems { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The healthy sources and viewer joined with " · "; shown in subtle text beside failing sources.</summary>
    public string FreshnessOk { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The failing sources' error codes for a tooltip; null when none.</summary>
    public string? FreshnessDetail { get; private set => Set(ref field, value); }

    /// <summary>The Connect button's words when a failing source needs reconnect; null otherwise.</summary>
    public string? FreshnessReconnectText { get; private set => Set(ref field, value); }

    /// <summary>True when a failing source asks for Connect / Reconnect.</summary>
    public bool FreshnessNeedsReconnect => FreshnessReconnectText is not null;

    /// <summary>True when a failing source has no reconnect fix and shows Retry.</summary>
    public bool FreshnessCanRetry => FreshnessFailing && !FreshnessNeedsReconnect;

#pragma warning disable CA1822, MA0041 // why: a fixed word is a property because the view binds it
    /// <summary>"Retry".</summary>
    public string RetryText => Labels.ProjectsRetry;
#pragma warning restore CA1822, MA0041

    /// <summary>Reads the list again after a failed read or failing freshness.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is shown.</returns>
    internal Task Retry(CancellationToken cancellationToken) => _url is { } url ? Read(url, cancellationToken) : Task.CompletedTask;

    private void ShowFreshness(ProjectList sources)
    {
        FreshnessProblems = ProjectsLinear.FreshnessProblems(sources);
        FreshnessOk = ProjectsLinear.FreshnessOk(sources);
        FreshnessDetail = ProjectsLinear.FreshnessDetail(sources);
        FreshnessReconnectText = ProjectsLinear.FreshnessReconnectText(sources);
        OnChanged(nameof(FreshnessNeedsReconnect));
        OnChanged(nameof(FreshnessCanRetry));
    }
}
