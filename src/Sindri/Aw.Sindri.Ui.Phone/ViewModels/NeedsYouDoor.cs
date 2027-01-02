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
            field?.Refused.PropertyChanged -= OnRefused;
            field = value;
            field?.PropertyChanged += OnTab;
            field?.Refused.PropertyChanged += OnRefused;
        }
    }

    /// <summary>Gets or sets who is told that other cards wait.</summary>
    internal Action? Changed { get; set; }

    /// <summary>Gets or sets who is told why an answer didn't count, or null when that is over.</summary>
    internal Action<string?>? Refused { get; set; }

    private void OnRefused(object? sender, PropertyChangedEventArgs e) => Refused?.Invoke((sender as TapNote)?.Text);

    private void OnTab(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(NeedsYouViewModel.Cards), StringComparison.Ordinal))
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Gets or sets what brings that tab up.</summary>
    internal Action? Show { get; set; }

    /// <summary>Finds what waits for a card.</summary>
    /// <param name="run">The card's run, or null.</param>
    /// <param name="decisions">The decisions of the card.</param>
    /// <returns>Its card in Needs You, or null when nothing waits there.</returns>
    internal NeedsYouCard? Find(string? run, IReadOnlyList<string> decisions) => Tab?.Cards.FirstOrDefault(c =>
        (run is not null && c.Id.StartsWith($"question:{run}:", StringComparison.Ordinal))
        || decisions.Any(d => string.Equals(c.Id, "decision:" + d, StringComparison.Ordinal)));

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
