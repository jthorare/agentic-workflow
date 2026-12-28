namespace Aw.Sindri.Ui.ViewModels.Instructions;

/// <summary>One board in the standing instructions' picker.</summary>
/// <param name="Id">The board id.</param>
/// <param name="Name">What the row says.</param>
internal sealed record BoardChoice(string Id, string Name)
{
    /// <summary>The row's words, which the picker shows and a screen reader says.</summary>
    public override string ToString() => Name;
}
