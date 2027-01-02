using Aw.Sindri.Contracts.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// The shown page's own reads while CI is running, unread or was cancelled (<see cref="ReviewsPageViewModel"/>, continued; #5996). The server asks GitHub about such a PR only after a list was read, and on a quiet box
/// no event makes the app read one.
/// </summary>
internal sealed partial class ReviewsPageViewModel
{
    /// <summary>How long the page waits before it reads again.</summary>
    internal static readonly TimeSpan CiEvery = TimeSpan.FromSeconds(60);

    /// <summary>The wait for the next read of its own, with that read; ended when there is none.</summary>
    internal Task ReadAgain { get; private set; } = Task.CompletedTask;

    // Each shown list replaces the wait before it: that one sees a newer read and ends.
    private void WaitForCi(ReviewList list)
    {
        var moves = list.Groups.SelectMany(static g => g.Sections).SelectMany(static s => s.Rows).Any(static r => IsMoving(r.Ci));
        if (IsActive && moves && _url is { } url)
        {
            _shown ??= new CancellationTokenSource();
            ReadAgain = ReadLater(url, _reads, _shown.Token);
        }
    }

    private static bool IsMoving(string? ci) =>
        string.Equals(ci, "running", StringComparison.Ordinal) || string.Equals(ci, "notRead", StringComparison.Ordinal) || string.Equals(ci, "cancelled", StringComparison.Ordinal);

    private async Task ReadLater(Uri url, int read, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(CiEvery, _clock, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;   // the page was left
        }

        if (read == _reads)
        {
            await CatchUpRead(_url ?? url, cancellationToken).ConfigureAwait(true);
        }
    }
}
