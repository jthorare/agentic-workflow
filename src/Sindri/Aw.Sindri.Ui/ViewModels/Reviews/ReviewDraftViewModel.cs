namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>A review not sent yet (stub).</summary>
internal sealed class ReviewDraftViewModel : ObservableObject
{
    public string Body { get; set; } = string.Empty;

    public string Outcome { get; set; } = string.Empty;
}
