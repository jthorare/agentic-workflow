namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>Arguments for <see cref="HomeRowsViewModel.FiltersHiding"/>, naming the filters that will remain offered after the change and whether Clear filters is hiding.</summary>
/// <param name="staying">The filters that will stay visible.</param>
/// <param name="clearing">True when active filters are being cleared so the Clear filters button is about to hide.</param>
internal sealed class HomeFiltersHidingEventArgs(IReadOnlyList<HomeRowFilter> staying, bool clearing) : EventArgs
{
    /// <summary>The filters that will stay visible.</summary>
    internal IReadOnlyList<HomeRowFilter> Staying { get; } = staying;

    /// <summary>True when active filters are being cleared so the Clear filters button is about to hide.</summary>
    internal bool Clearing { get; } = clearing;
}
