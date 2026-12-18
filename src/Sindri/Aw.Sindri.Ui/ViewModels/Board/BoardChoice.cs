namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One board in the board picker.</summary>
/// <param name="id">The board's id.</param>
internal sealed class BoardChoice(string id) : ObservableObject
{
    /// <summary>The board's id.</summary>
    public string Id { get; } = id;

    /// <summary>The board's name, cleaned; with its repo when another board has the same name.</summary>
    public string Name { get; set => Set(ref field, value); } = string.Empty;
}
