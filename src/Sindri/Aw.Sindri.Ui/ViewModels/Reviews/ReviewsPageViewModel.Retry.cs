using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The Reviews list's Retry (<see cref="ReviewsPageViewModel"/>, continued; #3065, #4851): a failed read has the one button that reads again, disabled while busy.</summary>
internal sealed partial class ReviewsPageViewModel
{
    /// <summary>True while a Retry read is in flight.</summary>
    public bool IsRetrying
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(CanRetry));
            OnChanged(nameof(RetryText));
        }
    }

    /// <summary>True when Retry can be pressed: no retry read is already in flight.</summary>
    public bool CanRetry => !IsRetrying;

    /// <summary>The Retry button's words: "Retry", or "Retrying…" while a retry read is in flight.</summary>
    public string RetryText => IsRetrying ? Labels.ReviewsRetrying : Labels.ReviewsRetry;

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
        try
        {
            var applied = await Read(url, cancellationToken).ConfigureAwait(true);
            if (unreachableBefore && ShowRetry && (applied || Error.Length > 0))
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
