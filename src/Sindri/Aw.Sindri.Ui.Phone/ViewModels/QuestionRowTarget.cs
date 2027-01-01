namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Parsed workflow question target extracted from a Needs You row id.</summary>
/// <param name="Run">The run identifier ('slug@revision:occurrence').</param>
/// <param name="Node">The workflow node name.</param>
/// <param name="Item">Optional per-item index.</param>
internal readonly record struct QuestionRowTarget(string Run, string Node, int? Item);
