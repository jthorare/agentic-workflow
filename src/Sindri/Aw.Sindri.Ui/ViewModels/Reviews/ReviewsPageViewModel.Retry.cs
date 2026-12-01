namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The Reviews list's Try again (<see cref="ReviewsPageViewModel"/>, continued; #3065): a failed read has the one button that reads again.</summary>
internal sealed partial class ReviewsPageViewModel
{
#pragma warning disable CA1822, MA0041 // red stub, replaced by the fix
    /// <summary>True when the last read failed and the line shows.</summary>
    public bool HasError => false;

    /// <summary>"Try again".</summary>
    public string RetryText => string.Empty;
#pragma warning restore CA1822, MA0041

    /// <summary>The Try again button: reads the list again.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is shown.</returns>
    internal Task Retry(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _url is null ? Task.CompletedTask : throw new NotSupportedException();
    }
}
