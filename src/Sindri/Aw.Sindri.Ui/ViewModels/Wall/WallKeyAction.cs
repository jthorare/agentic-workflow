namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>Parsed keyboard chord action for the Live Wall.</summary>
/// <param name="Kind">Which Wall action matched.</param>
/// <param name="Slot">1-based slot number (1..9) when <see cref="Kind"/> is <see cref="WallKeyKind.JumpSlot"/>; 0 otherwise.</param>
internal sealed record WallKeyAction(WallKeyKind Kind, int Slot = 0)
{
    /// <summary>No Wall chord matched.</summary>
    internal static WallKeyAction None { get; } = new(WallKeyKind.None);
}
