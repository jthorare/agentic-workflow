namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The Reviews list's error lines (continued): the code each keeps for a tooltip, apart from its words.</summary>
internal sealed partial class ReviewsPageViewModel
{
    /// <summary>The stale line's error code, for its tooltip; null for none.</summary>
    public string? StaleDetail { get; private set => Set(ref field, value); }
}
