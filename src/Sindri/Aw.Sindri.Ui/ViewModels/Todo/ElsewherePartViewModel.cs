namespace Aw.Sindri.Ui.ViewModels.Todo;

/// <summary>One drawn part of the From elsewhere line: its words, where it goes, and (when its read failed) a Retry button.</summary>
/// <param name="Part">Which part.</param>
/// <param name="Text">The words: "2 PRs waiting on your review".</param>
/// <param name="Name">The name for a screen reader: "Opens Reviews: 2 PRs waiting on your review".</param>
/// <param name="CanRetry">True while the part says its read failed; the line draws Retry beside it.</param>
/// <param name="RetryName">The Retry button's name: "Retry Reviews"; empty when there is no button.</param>
/// <param name="IsAction">True when the part is an action (Connect Linear), drawn as a link in the primary colour; set by the part's maker, never read back from its words.</param>
/// <param name="Detail">Why the part's read failed, from the failed answer's own error ("The views are behind. · SND-API-011"): the part's tooltip; empty when there is nothing to add.</param>
internal sealed record ElsewherePartViewModel(ElsewherePart Part, string Text, string Name, bool CanRetry, string RetryName, bool IsAction = false, string Detail = "")
{
    /// <summary>The Retry button's word.</summary>
    public string RetryText { get; } = Labels.ElsewhereRetry;
}
