namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The shown page's own reads while CI is running or unread (<see cref="ReviewsPageViewModel"/>, continued; #5996).</summary>
internal sealed partial class ReviewsPageViewModel
{
    /// <summary>How long the page waits before it reads again.</summary>
    internal static readonly TimeSpan CiEvery = TimeSpan.FromSeconds(60);

    /// <summary>The wait for the next read of its own, with that read; ended when there is none.</summary>
    internal Task ReadAgain { get; private set; } = Task.CompletedTask;
}
