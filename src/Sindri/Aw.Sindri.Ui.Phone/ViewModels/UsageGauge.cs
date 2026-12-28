using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One window's place on a card. An equal <see cref="UsageBar"/> changes nothing.</summary>
internal sealed class UsageGauge(UsageBar bar) : ObservableObject
{
    /// <summary>Gets what the window says.</summary>
    public UsageBar Bar { get; internal set => Set(ref field, value); } = bar;
}
