namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A part of the picker.</summary>
/// <param name="Name">Its heading.</param>
/// <param name="Rows">Its boards.</param>
internal sealed record BoardPickGroup(string Name, IReadOnlyList<BoardPickRow> Rows);
