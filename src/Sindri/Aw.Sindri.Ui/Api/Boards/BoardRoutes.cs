namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The paths of the board calls (boards spec D14, D6). The board's id is escaped, so a slash in it never becomes a segment.</summary>
internal static class BoardRoutes
{
    /// <summary>GET /sindri/boards: every board.</summary>
    internal const string Root = "/sindri/boards";

    /// <summary>POST /sindri/rex/focus: Open in Rex.</summary>
    internal const string RexFocus = "/sindri/rex/focus";

    internal static string One(string board) => $"{Root}/{Uri.EscapeDataString(board)}";

    internal static string Wall(string board) => $"{One(board)}/wall";
}
