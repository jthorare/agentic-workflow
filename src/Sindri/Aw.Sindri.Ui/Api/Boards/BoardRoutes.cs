using Aw.Sindri.Contracts.Routes;

namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The paths of the board calls (boards spec D14, D6). The board's id is escaped, so a slash in it never becomes a segment.</summary>
internal static class BoardRoutes
{
    /// <summary>GET / POST /sindri/boards: list or create a board.</summary>
    internal const string Root = SindriRoutes.BoardRoot;

    /// <summary>POST /sindri/board-cards: add or update a card on a board.</summary>
    internal const string Cards = SindriRoutes.BoardCards;

    /// <summary>POST /sindri/board-cards/move: move a card to another column.</summary>
    internal const string CardMove = SindriRoutes.BoardCardMove;

    /// <summary>POST /sindri/board-cards/link: link an issue or a PR to a card.</summary>
    internal const string CardLink = SindriRoutes.BoardCardLink;

    /// <summary>POST /sindri/board-cards/hands-off: toggle a card's hands-off flag.</summary>
    internal const string CardHandsOff = SindriRoutes.BoardCardHandsOff;

    internal const string CardDetails = SindriRoutes.BoardCardDetails;

    /// <summary>POST /sindri/board-cards/archive: remove a card from its board, or restore it.</summary>
    internal const string CardArchive = SindriRoutes.BoardCardArchive;

    /// <summary>POST /sindri/rex/focus: Open in Rex.</summary>
    internal const string RexFocus = SindriRoutes.BoardRexFocus;

    /// <summary>GET /sindri/mate: where the Centralized Mate stands.</summary>
    internal const string Mate = SindriRoutes.BoardMate;

    /// <summary>POST /sindri/mate/restart: starts the Centralized Mate or replaces the one that runs.</summary>
    internal const string MateRestart = SindriRoutes.BoardMateRestart;

    /// <summary>POST /sindri/mate/switch: another agent or model goes on as the Mate (issue 5696).</summary>
    internal const string MateSwitch = SindriRoutes.BoardMateSwitch;

    /// <summary>GET and POST /sindri/mate/messages: the owner's chat with the Mate.</summary>
    internal const string MateMessages = SindriRoutes.BoardMateMessages;

    /// <summary>GET /sindri/mate/asks: open card-agent questions waiting on the Mate.</summary>
    internal const string MateAsks = SindriRoutes.BoardMateAsks;

    /// <summary>GET /sindri/mate/asks/{id}: one card-agent question to the Mate.</summary>
    internal static string MateAsk(string id) => $"{MateAsks}/{Uri.EscapeDataString(id)}";

    /// <summary>POST /sindri/mate/asks/{id}/answer: answers one card-agent question.</summary>
    internal static string MateAskAnswer(string id) => $"{MateAsk(id)}/answer";

    /// <summary>GET and POST /sindri/instructions: the owner's standing instructions.</summary>
    internal const string Instructions = SindriRoutes.BoardInstructions;

    /// <summary>GET /sindri/instructions[?board=]: standing instructions for all agents and optionally one board.</summary>
    internal static string InstructionsOf(string? board) =>
        string.IsNullOrEmpty(board) ? Instructions : $"{Instructions}?board={Uri.EscapeDataString(board)}";

    internal static string CardDetail(string card) => $"{Cards}/{Uri.EscapeDataString(card)}";

    internal const string CardMerge = SindriRoutes.BoardCardMerge;

    internal static string CardMergeLook(string card) => $"{CardDetail(card)}/merge";

    /// <summary>POST /sindri/attachments: keeps a file for an agent.</summary>
    internal const string Attachments = SindriRoutes.BoardAttachments;

    internal const string Wake = SindriRoutes.BoardWake;

    internal const string WakeCancel = SindriRoutes.BoardWakeCancel;

    internal static string CardReply(string card) => $"{Root}/cards/{Uri.EscapeDataString(card)}/reply";

    /// <summary>GET /sindri/board-cards/{card}/proof: the card's check and its newest proof.</summary>
    internal static string Proof(string card) => $"{Cards}/{Uri.EscapeDataString(card)}/proof";

    internal static string One(string board) => $"{Root}/{Uri.EscapeDataString(board)}";

    /// <summary>GET /sindri/boards/{board}/outcomes: what every card of the board proved.</summary>
    internal static string Outcomes(string board) => $"{One(board)}/outcomes";

    internal static string Wall(string board) => $"{One(board)}/wall";

    internal static string WallRestore(string board) => $"{One(board)}/wall/restore";

    internal static string SyncLinear(string board) => $"{One(board)}/sync-linear";

    internal static string Assignee(string board) => $"{One(board)}/assignee";

    internal static string Bindings(string board) => $"{One(board)}/bindings";

    internal static string Skills(string board) => $"{One(board)}/skills";
    internal static string Agents(string board) => $"{One(board)}/agents";

    internal static string BindingState(string board, string binding) => $"{Bindings(board)}/{Uri.EscapeDataString(binding)}/state";

    internal static string Settings(string board) => $"{One(board)}/settings";

    internal static string Archive(string board) => $"{One(board)}/archive";
}
