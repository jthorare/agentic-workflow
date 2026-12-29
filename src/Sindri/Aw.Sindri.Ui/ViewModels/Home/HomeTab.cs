using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>One tab in Home's header: its split, its label and how many rows of its kinds need the owner. Home keeps one object per split, so a read never builds the tab's button again.</summary>
/// <param name="split">The split the tab selects.</param>
internal sealed class HomeTab(HomeSplit split) : ObservableObject
{
    /// <summary>The split the tab selects.</summary>
    public HomeSplit Split { get; } = split;

    /// <summary>The tab's word.</summary>
    public string Label { get; } = HomeSplits.Label(split);

    /// <summary>Rows of the split's kinds that need the owner; on the Minion tab, all its rows.</summary>
    public int Count
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>True on the tab whose rows show.</summary>
    public bool IsSelected
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>The count as the tab draws it.</summary>
    public string CountText => Count.ToString(CultureInfo.InvariantCulture);

    /// <summary>What a screen reader says for the tab.</summary>
    public string Name => Labels.HomeTabName(Label, Count);

    /// <summary>Takes the counts of a read and the selection.</summary>
    /// <param name="count">What the tab counts.</param>
    /// <param name="isSelected">True when the tab's rows show.</param>
    internal void Show(int count, bool isSelected)
    {
        if (count != Count)
        {
            Count = count;
            OnChanged(nameof(CountText));
            OnChanged(nameof(Name));
        }

        IsSelected = isSelected;
    }
}
