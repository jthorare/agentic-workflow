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

    /// <summary>SND-BOARD-007: the GitHub commenter is outside `boards.babysitter.allowedReviewers`, so PR babysitter automation ignores the comment (boards spec PR 6).</summary>
    public static readonly ErrorDefinition BabysitterReviewerNotAllowed = new("SND-BOARD-007", ErrorKind.Forbidden, "Reviewer is not in boards.babysitter.allowedReviewers");

    /// <summary>SND-BOARD-008: a board column binding would self-trigger in a loop (issue 5248).</summary>
    public static readonly ErrorDefinition BoardBindingLoop = new("SND-BOARD-008", ErrorKind.Conflict, "Board column binding would self-trigger in a loop");

    /// <summary>SND-BOARD-009: a board column binding's pinned workflow revision, spec hash or repo is stale (issue 5248).</summary>
    public static readonly ErrorDefinition BoardBindingStale = new("SND-BOARD-009", ErrorKind.Conflict, "Board column binding's pinned workflow revision or spec hash is stale");

    /// <summary>SND-BOARD-010: no board column binding has that id (issue 5248).</summary>
    public static readonly ErrorDefinition BoardBindingNotFound = new("SND-BOARD-010", ErrorKind.NotFound, "No such board binding");

    /// <summary>SND-BOARD-012: the route or the part of the boards behind it is a contract and not built yet; nothing was done.</summary>
    public static readonly ErrorDefinition BoardsNotBuilt = new("SND-BOARD-012", ErrorKind.Unavailable, "That part of the boards is not built yet");

    /// <summary>SND-BOARD-013: the earlier reply with this id was refused or released, so this text goes only under a new reply id.</summary>
    public static readonly ErrorDefinition ReplyNeedsNewId = new("SND-BOARD-013", ErrorKind.Invalid, "Send the reply again with a new id");

    private static ErrorDefinition[] EveryBoards() => [BoardsNotBuilt, .. EveryMerge(), BoardNameTaken, RexWallPartialSync, CardNotFound, CardConflict, CardLinkConflict, CardHandsOff, BabysitterReviewerNotAllowed, BoardBindingLoop, BoardBindingStale, BoardBindingNotFound, ReplyNeedsNewId, BoardDefinitionInvalid, PublicCheckImpossible];
}
