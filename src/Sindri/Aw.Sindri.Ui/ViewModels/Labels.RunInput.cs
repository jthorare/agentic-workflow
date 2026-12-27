namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Run now form (issue 6397).</summary>
internal static partial class Labels
{
    internal const string WfRunInputHead = "This workflow needs input";
    internal const string WfRunInputCardCaption = "Card";
    internal const string WfRunInputCardPlaceholder = "Pick a card";
    internal const string WfRunInputJsonCaption = "Input (JSON)";
    internal const string WfRunInputWhole = "The workflow may read more than these names.";
    internal const string WfRunInputNotAnObject = "Write one JSON object.";
    internal const string WfRunInputReadingCards = "Reading the cards…";
    internal const string WfRunInputNoCards = "No card on any board.";
    internal const string WfRunInputStart = "Start run";
    internal const string WfRunInputCancel = "Cancel";

    internal static string WfRunInputMissing(string names) => "Still empty: " + names;

    internal static string WfRunInputCard(string title, string? issue, string board) =>
        issue is { Length: > 0 } ? $"{title} · {issue} · {board}" : $"{title} · {board}";
}
