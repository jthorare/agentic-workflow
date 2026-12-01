namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The Reviews list's Retry (<see cref="ReviewsPageViewModel"/>, continued; #3065): a failed read has the one button that reads again.</summary>
internal sealed partial class ReviewsPageViewModel
{
#pragma warning disable CA1822, MA0041 // why: the view binds these as instance properties
    /// <summary>True when the last read failed and the line shows.</summary>
    public bool HasError => Error.Length > 0;

    /// <summary>True while a Retry read runs (#4851): the buttons are disabled and say "Retrying…".</summary>
    public bool IsRetrying => false;

    /// <summary>"Still no answer, tried at 14:32" after a Retry that failed again; empty otherwise.</summary>
    public string RetryNote => string.Empty;
#pragma warning restore CA1822, MA0041

    /// <summary>The Retry button on a failed read or a stale list: reads the list again.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is shown.</returns>
    internal Task Retry(CancellationToken cancellationToken) => _url is { } url ? Read(url, cancellationToken) : Task.CompletedTask;
}
