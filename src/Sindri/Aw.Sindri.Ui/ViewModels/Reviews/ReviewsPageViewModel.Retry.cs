namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The Reviews list's Try again (<see cref="ReviewsPageViewModel"/>, continued; #3065): a failed read has the one button that reads again.</summary>
internal sealed partial class ReviewsPageViewModel
{
#pragma warning disable CA1822, MA0041 // why: the view binds these as instance properties
    /// <summary>True when the last read failed and the line shows.</summary>
    public bool HasError => Error.Length > 0;

    /// <summary>"Try again".</summary>
    public string RetryText => Labels.ReviewsRetry;
#pragma warning restore CA1822, MA0041

    /// <summary>The Try again button: reads the list again.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is shown.</returns>
    internal Task Retry(CancellationToken cancellationToken) => _url is { } url ? Read(url, cancellationToken) : Task.CompletedTask;
}
