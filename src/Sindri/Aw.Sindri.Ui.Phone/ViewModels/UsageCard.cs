namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>How much of one provider is left.</summary>
/// <param name="Name">The provider's name.</param>
/// <param name="Unknown">The line when there is no figure, or null.</param>
/// <param name="AsOf">When the figure is from, or null with no figure.</param>
/// <param name="IsOld">Whether the figure is more than half an hour old.</param>
/// <param name="Bars">The windows.</param>
/// <param name="Sessions">With no figure, what the provider's live sessions do; null when there is a figure or they weren't read.</param>
internal sealed record UsageCard(string Name, string? Unknown, string? AsOf, bool IsOld, IReadOnlyList<UsageBar> Bars, string? Sessions = null);
