using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Board icon, column editing and menu-bar add-card state (<see cref="BoardHubViewModel"/>, continued; issue 6105).</summary>
internal sealed partial class BoardHubViewModel
{
    private static readonly IReadOnlyList<string> _iconChoices = ["📋", "🚀", "🐛", "⚡", "🎯", "🔧", "📦", "✨"];

    public string BoardIcon { get; private set => Set(ref field, value); } = string.Empty;
    public string BoardDisplayName => BoardIcon.Length > 0 ? $"{BoardIcon} {BoardName}" : BoardName;
    public string DraftIcon { get; set => Set(ref field, value); } = string.Empty;
    public ObservableCollection<BoardColumnEditItem> EditableColumns { get; } = [];
    public string NewColumnName { get; set => Set(ref field, value); } = string.Empty;

#pragma warning disable CA1822, MA0041 // fixed choices and red stubs
    public IReadOnlyList<string> IconChoices => _iconChoices;
    internal Task SetIconAsync(string? icon, CancellationToken cancellationToken) => throw new NotSupportedException("red stub: SetIconAsync");
    internal void AddDraftColumn() => throw new NotSupportedException("red stub: AddDraftColumn");
    internal void MoveDraftColumn(BoardColumnEditItem item, int delta) => throw new NotSupportedException("red stub: MoveDraftColumn");
    internal void RemoveDraftColumn(BoardColumnEditItem item) => throw new NotSupportedException("red stub: RemoveDraftColumn");
    internal Task SaveColumnsAsync(CancellationToken cancellationToken) => throw new NotSupportedException("red stub: SaveColumnsAsync");
    internal void BeginAddCardFromMenu() => throw new NotSupportedException("red stub: BeginAddCardFromMenu");
#pragma warning restore CA1822, MA0041
}
