namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The offer to read a repo's pull requests: GitHub is connected, and no repo is in <c language="text">context.sources.github.repos</c>.</summary>
internal sealed partial class ReviewsPageViewModel
{
    /// <summary>One button per repo that can be read; empty when there is nothing to offer.</summary>
    public IReadOnlyList<ReadPullsOffer> Offers { get; private set => Set(ref field, value); } = [];

    /// <summary>A repo's button was pressed.</summary>
    /// <param name="offer">The repo.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>When the answer is shown.</returns>
    internal Task PressRead(ReadPullsOffer offer, CancellationToken cancellationToken) => throw new NotSupportedException(offer.Text);
}
