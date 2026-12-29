using System.Collections.ObjectModel;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One provider's card on the screen. It stays the same object, and so the same controls, while what it says changes.</summary>
internal sealed class UsageProvider(string name) : ObservableObject
{
    /// <summary>Gets the provider's name.</summary>
    public string Name { get; } = name;

    /// <summary>Gets the line when there is no figure, or null.</summary>
    public string? Unknown { get; private set => Set(ref field, value); }

    /// <summary>Gets when the figure is from, or null with no figure.</summary>
    public string? AsOf { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the figure is more than half an hour old.</summary>
    public bool IsOld { get; private set => Set(ref field, value); }

    /// <summary>Gets the windows, one item each for as long as the window is read.</summary>
    public ObservableCollection<UsageGauge> Gauges { get; } = [];

    /// <summary>Gets what the windows say now.</summary>
    internal IReadOnlyList<UsageBar> Bars => [.. Gauges.Select(static g => g.Bar)];

    internal void Say(UsageCard card)
    {
        (Unknown, AsOf, IsOld) = (card.Unknown, card.AsOf, card.IsOld);
        Gauges.Follow([.. card.Bars.Select(static b => new UsageGauge(b))], static g => g.Bar.Label);
        foreach (var (gauge, bar) in Gauges.Zip(card.Bars))
        {
            gauge.Bar = bar;
        }
    }
}
