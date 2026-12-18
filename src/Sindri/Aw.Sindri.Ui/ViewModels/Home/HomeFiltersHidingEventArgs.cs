namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>Arguments for <see cref="HomeRowsViewModel.FiltersHiding"/>, naming the filters that will remain offered after the change.</summary>
/// <param name="staying">The filters that will stay visible.</param>
internal sealed class HomeFiltersHidingEventArgs(IReadOnlyList<HomeRowFilter> staying) : EventArgs
{
    /// <summary>The filters that will stay visible.</summary>
    internal IReadOnlyList<HomeRowFilter> Staying { get; } = staying;
}
