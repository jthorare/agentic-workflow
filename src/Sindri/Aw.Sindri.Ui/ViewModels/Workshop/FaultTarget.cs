namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>Where a fault goes.</summary>
/// <param name="Card">The card whose agent gets it, or null for a new card.</param>
/// <param name="Text">What the list shows.</param>
internal sealed record FaultTarget(string? Card, string Text)
{
    /// <summary>The text, which a list draws and a screen reader says.</summary>
    /// <returns><see cref="Text"/>.</returns>
    public override string ToString() => Text;
}
