namespace Aw.Sindri.Ui.ViewModels.Context.Concepts;

/// <summary>The width of a concept row's bar (#2976): its share of the biggest concept's files on a square-root scale, so a few huge concepts don't flatten the rest.</summary>
internal static class ConceptBar
{
    /// <summary>The bar of the biggest concept, in pixels.</summary>
    internal const double MaxWidth = 120;

    /// <summary>The bar of any concept with a file, in pixels.</summary>
    internal const double MinWidth = 2;

    /// <summary>The bar's width.</summary>
    /// <param name="files">The concept's file count.</param>
    /// <param name="biggest">The file count of the biggest shown concept.</param>
    /// <returns>0 when the concept has no files; at least <see cref="MinWidth"/> otherwise; <see cref="MaxWidth"/> for the biggest.</returns>
    internal static double Width(int files, int biggest) =>
        files <= 0 || biggest <= 0 ? 0 : Math.Max(MinWidth, Math.Min(MaxWidth, MaxWidth * Math.Sqrt((double)files / biggest)));
}
