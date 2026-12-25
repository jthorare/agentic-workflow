namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One editable column row in the Board Settings column editor (issue 6105).</summary>
internal sealed class BoardColumnEditItem(string? originalName, string name) : ObservableObject
{
    internal string? OriginalName { get; } = originalName;
    public string Name { get; set => Set(ref field, value); } = name;
    public bool CanMoveUp { get; set => Set(ref field, value); }
    public bool CanMoveDown { get; set => Set(ref field, value); }
    public bool CanRemove { get; set => Set(ref field, value); }
}
