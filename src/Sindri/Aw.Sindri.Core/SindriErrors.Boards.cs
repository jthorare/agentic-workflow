using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-BOARD-404: no board has that id (boards spec).</summary>
    public static readonly ErrorDefinition BoardNotFound = new("SND-BOARD-404", ErrorKind.NotFound, "No such board");

    /// <summary>SND-BOARD-005: Rex can't focus the session (no rex on the PATH, no server answering `rex version`, the block unknown, or no session id in its answer); the card falls back to the `>_ Peek` terminal (boards spec D6).</summary>
    public static readonly ErrorDefinition RexUnavailable = new("SND-BOARD-005", ErrorKind.Unavailable, "Rex can't focus that session");

    /// <summary>SND-BOARD-006: Rex wall synced tmux panes, but some external non-tmux Rex blocks could not be tiled into the horizontal wall (boards spec PR 12).</summary>
    public static readonly ErrorDefinition RexWallPartialSync = new("SND-BOARD-006", ErrorKind.Conflict, "Rex wall synced tmux panes; some external Rex blocks remain separate");

    /// <summary>SND-BOARD-409: a board with that name already reads that repo (issue 5044).</summary>
    public static readonly ErrorDefinition BoardNameTaken = new("SND-BOARD-409", ErrorKind.Conflict, "A board with that name already exists for that repo");

    /// <summary>SND-CARD-404: no card has that id (issue 5247).</summary>
    public static readonly ErrorDefinition CardNotFound = new("SND-CARD-404", ErrorKind.NotFound, "No such card");

    /// <summary>SND-CARD-409: the card changed since the caller read it (issue 5247).</summary>
    public static readonly ErrorDefinition CardConflict = new("SND-CARD-409", ErrorKind.Conflict, "The card changed since you looked");

    /// <summary>SND-CARD-001: the PR, run, session, branch or evidence is linked to another card (issue 5247); two cards are never merged silently.</summary>
    public static readonly ErrorDefinition CardLinkConflict = new("SND-CARD-001", ErrorKind.Conflict, "That is already linked to another card");

    /// <summary>SND-BOARD-003: the card is hands-off, so automation may not start on it, move it or change it (boards spec REQ-9).</summary>
    public static readonly ErrorDefinition CardHandsOff = new("SND-BOARD-003", ErrorKind.Forbidden, "The card is hands-off");

    private static ErrorDefinition[] EveryBoards() => [BoardNameTaken, RexWallPartialSync, CardNotFound, CardConflict, CardLinkConflict, CardHandsOff];
}
