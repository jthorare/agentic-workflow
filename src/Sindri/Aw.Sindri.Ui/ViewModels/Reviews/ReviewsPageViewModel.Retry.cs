namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The Reviews list's Retry (<see cref="ReviewsPageViewModel"/>, continued; #3065): a failed read has the one button that reads again.</summary>
internal sealed partial class ReviewsPageViewModel
{
    /// <summary>The Retry button on a failed read or a stale list: reads the list again.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is shown.</returns>
    internal Task Retry(CancellationToken cancellationToken) => _url is { } url ? Read(url, cancellationToken) : Task.CompletedTask;
}
