namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Which question of which run a card's buttons answer.</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The step that asks.</param>
/// <param name="Item">The item of a loop, 0 outside one.</param>
/// <param name="Ask">The version of the question.</param>
internal sealed record CardOpenQuestion(string Run, string Node, int Item, long? Ask);
