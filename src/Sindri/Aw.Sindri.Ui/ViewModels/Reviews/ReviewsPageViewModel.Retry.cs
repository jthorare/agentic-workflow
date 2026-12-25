using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The Reviews list's Retry (<see cref="ReviewsPageViewModel"/>, continued; #3065, #4851): a failed read has a button that reads again, busy while it does.</summary>
internal sealed partial class ReviewsPageViewModel
{
    /// <summary>True while a Retry read is in flight; the three Retry buttons show it.</summary>
    public bool IsRetrying { get; private set => Set(ref field, value); }

    /// <summary>The line under Retry after an unreachable retry fails again; empty before a retry or once the prompt clears.</summary>
    public string LoginRetryNote { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The Retry button on a failed read, a stale list or an unreachable login prompt: reads the list again once at a time.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is shown.</returns>
    internal async Task Retry(CancellationToken cancellationToken)
    {
        if (_url is not { } url || IsRetrying)
        {
            return;
        }

        var unreachableBefore = ShowRetry;
        IsRetrying = true;
        LoginRetryNote = string.Empty;   // so the same minute's words are a change again, and are read out
        try
        {
            var applied = await Read(url, cancellationToken).ConfigureAwait(true);
            if (unreachableBefore && applied && ShowRetry)   // a failed or overtaken read says nothing about GitHub
            {
                LoginRetryNote = Labels.ReviewsLoginRetryFailed(_clock.GetLocalNow().ToString("HH:mm", CultureInfo.InvariantCulture));
            }
        }
        finally
        {
            IsRetrying = false;
        }
    }
}
