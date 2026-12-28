using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

internal static partial class Labels
{
    internal const string LinearAddToBoard = "Add to board";
    internal const string LinearNoBoard = "No board takes a card by hand yet.";

    internal static string LinearOnBoard(string key, string column, string board) =>
        $"{key} is in {column} on {board}.";

    internal static string LinearBoardFailed(Error error) =>
        BoardActionFailed("add the ticket", error);
}
