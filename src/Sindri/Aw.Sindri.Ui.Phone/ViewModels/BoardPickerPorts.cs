using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the picker works with.</summary>
/// <param name="Boards">Every board, as last read.</param>
/// <param name="Shown">The id of the one that shows, or null.</param>
/// <param name="Picks">The recent boards and the favorites.</param>
/// <param name="Pick">Shows a board.</param>
/// <param name="New">Starts a new board, or null while nothing can be changed.</param>
/// <param name="Waiting">How many cards of a board wait for the owner; null while nobody knows.</param>
/// <param name="ReadWaiting">Reads a board whose count isn't known.</param>
internal sealed record BoardPickerPorts(
    IReadOnlyList<BoardRowView> Boards, string? Shown, KeptPicks Picks, Func<string, Task> Pick, PhoneCommand? New,
    Func<string, int?> Waiting, Func<string, Task> ReadWaiting);
