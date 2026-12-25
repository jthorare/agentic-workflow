namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The Reviews list's Retry (<see cref="ReviewsPageViewModel"/>, continued; #3065, #4851): a failed read has the one button that reads again.</summary>
internal sealed partial class ReviewsPageViewModel
{
#pragma warning disable CA1822, MA0041 // red-commit stubs: instance backing arrives with the fix
    /// <summary>True while a Retry read is in flight.</summary>
    public bool IsRetrying => false;

    /// <summary>True when Retry can be pressed.</summary>
    public bool CanRetry => true;

    /// <summary>The line under Retry after an unreachable retry fails again; empty before a retry or once the prompt clears.</summary>
    public string LoginRetryNote => string.Empty;
#pragma warning restore CA1822, MA0041

    /// <summary>The Retry button on a failed read or a stale list: reads the list again.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is shown.</returns>
    internal Task Retry(CancellationToken cancellationToken) => _url is { } url ? Read(url, cancellationToken) : Task.CompletedTask;
}
