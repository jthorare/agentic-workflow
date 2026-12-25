namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>Sending a review (stub).</summary>
internal sealed partial class ReviewPageViewModel
{
    public ReviewDraftViewModel Draft { get; } = new();

    public string PrText { get; } = string.Empty;

    internal Task SendReview(string verdict, CancellationToken cancellationToken) => Task.FromResult(Draft.Body);
}
