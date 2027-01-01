using System.ComponentModel;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The way from another tab to a question in Needs You. A computer's tabs share one.</summary>
internal sealed class NeedsYouDoor
{
    /// <summary>Gets or sets the Needs You tab.</summary>
    internal NeedsYouViewModel? Tab
    {
        get;
        set
        {
            field?.PropertyChanged -= OnTab;
            field = value;
            field?.PropertyChanged += OnTab;
        }
    }

    /// <summary>Gets or sets who is told that the tab was read.</summary>
    internal Action? Changed { get; set; }

    // The tab says its badge after every read that worked.
    private void OnTab(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(NeedsYouViewModel.Badge), StringComparison.Ordinal))
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Gets or sets what brings that tab up.</summary>
    internal Action? Show { get; set; }

    /// <summary>Finds what waits for a card.</summary>
    /// <param name="run">The card's run, or null.</param>
    /// <param name="decisions">The decisions of the card.</param>
    /// <returns>The row, or null when nothing waits there.</returns>
    internal string? Find(string? run, IReadOnlyList<string> decisions) => Tab?.Cards.FirstOrDefault(c =>
        (run is not null && c.Id.StartsWith($"question:{run}:", StringComparison.Ordinal))
        || decisions.Any(d => string.Equals(c.Id, "decision:" + d, StringComparison.Ordinal)))?.Id;

    /// <summary>Brings the tab up, at a row when one is named.</summary>
    /// <param name="row">The row, or null.</param>
    internal void Open(string? row)
    {
        Show?.Invoke();
        if (row is not null)
        {
            Tab?.Panes.Seek(row);
        }
    }
}
