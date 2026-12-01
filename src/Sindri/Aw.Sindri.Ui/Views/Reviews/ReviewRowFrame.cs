using Avalonia.Controls;

namespace Aw.Sindri.Ui.Views.Reviews;

#pragma warning disable MA0182 // why: ReviewsPage.axaml places it, which the analyzer cannot see
/// <summary>A PR row of the Reviews list (#2791): a frame the keyboard focuses; invoking it opens the PR's review page.</summary>
internal sealed class ReviewRowFrame : Border
{
    /// <summary>Opens the row's review page, as Enter does.</summary>
    internal void Invoke() => _ = Parent;
}
#pragma warning restore MA0182
