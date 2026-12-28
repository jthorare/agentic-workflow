namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>How much of one provider is left.</summary>
/// <param name="Name">The provider's name.</param>
/// <param name="Unknown">The line when there is no figure, or null.</param>
/// <param name="AsOf">When the figure is from, or null with no figure.</param>
/// <param name="IsOld">Whether the figure is more than half an hour old.</param>
/// <param name="Bars">The windows.</param>
internal sealed record UsageCard(string Name, string? Unknown, string? AsOf, bool IsOld, IReadOnlyList<UsageBar> Bars);
