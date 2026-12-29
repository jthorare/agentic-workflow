namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of the board kinds in "+ Add board" (<see cref="Labels"/>, continued).</summary>
internal static partial class Labels
{
    /// <summary>Accessible name of the list of board kinds.</summary>
    internal const string BoardKindPrompt = "Kind of board";

    /// <summary>The kind with the default columns.</summary>
    internal const string BoardKindStandard = "Standard";

    /// <summary>The kind that takes a card from a bug ticket to a pull request.</summary>
    internal const string BoardKindBugs = "Fix bugs";

    /// <summary>The kind that builds from a spec.</summary>
    internal const string BoardKindPlanned = "Do planned work";

    /// <summary>The placeholder of the column names.</summary>
    internal const string BoardColumnsPrompt = "Columns, separated by commas (optional)";

    /// <summary>What the columns of the new board run, under the form.</summary>
    internal static string BoardKindRuns(IEnumerable<string> rules) => "A card moved into a column runs its skill: " + string.Join(", ", rules) + ".";

    /// <summary>The line for a board that was made without some of its skills.</summary>
    internal static string BoardKindPartly(IEnumerable<string> columns, string why) => $"The board is made, but no skill was set for {string.Join(", ", columns)}. {why}";
}
