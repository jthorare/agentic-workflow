using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// The board_* MCP tools (boards Ph3d): full human/agent parity for listing, reading and creating Sindri boards and managing board cards (upsert, link, move, reopen, hands-off).
/// Every tool calls the same service its HTTP route calls; reads fence untrusted board/card/PR text with <see cref="FencePlan.Boards"/> and <see cref="FencePlan.BoardCard"/>.
/// </summary>
internal static partial class BoardTools
{
    /// <summary>board_list's name.</summary>
    internal const string List = "board_list";

    /// <summary>board_get's name.</summary>
    internal const string Get = "board_get";

    /// <summary>board_create's name.</summary>
    internal const string Create = "board_create";

    /// <summary>board_sync_linear's name.</summary>
    internal const string SyncLinear = "board_sync_linear";

    /// <summary>board_card_get's name.</summary>
    internal const string CardGet = "board_card_get";

    /// <summary>board_card_upsert's name.</summary>
    internal const string CardUpsert = "board_card_upsert";

    /// <summary>board_card_link's name.</summary>
    internal const string CardLink = "board_card_link";

    /// <summary>board_card_move's name.</summary>
    internal const string CardMove = "board_card_move";

    /// <summary>board_card_reopen's name.</summary>
    internal const string CardReopen = "board_card_reopen";

    /// <summary>board_card_hands_off's name.</summary>
    internal const string CardHandsOff = "board_card_hands_off";

    private static JsonObject BoardIdProp => ContextTools.Property("string", "The board's id, e.g. brd_0123456789abcdef");

    private static JsonObject CardIdProp => ContextTools.Property("string", "The board card's id, e.g. crd_0123456789abcdef");

    private static JsonObject VersionProp => ContextTools.Property("integer", "Expected card version for optimistic concurrency; omit to skip check", minimum: 1);

    private static Tool ListTool { get; } = new()
    {
        Name = List,
        Description = "List Sindri boards with their ids, names, columns, repos and active session links. Names and PR text are fenced as untrusted.",
        InputSchema = ContextTools.Schema(ContextTools.PageProperties()),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    private static Tool GetTool { get; } = new()
    {
        Name = Get,
        Description = "Read one Sindri board composed with its stored cards, live open-PR radar and session links. Board names, card titles and PR text are fenced as untrusted.",
        InputSchema = ContextTools.Schema(ContextTools.PageProperties(("board", BoardIdProp)), required: ["board"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    private static Tool CreateTool { get; } = new()
    {
        Name = Create,
        Description = "Create a Sindri board with the default columns (To Do, In Progress, Drafts, In Review, Done). Optionally scope it to a profile repo or link it to a Linear project so its issues sync onto the board.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["name"] = ContextTools.Property("string", "Board name, 1 to 80 characters on one line"),
            ["repo"] = ContextTools.Property("string", "Optional profile repo name or owner/name whose open PRs this board reads"),
            ["projectKey"] = ContextTools.Property("string", "Optional Linear project key ('linear:project/<id>') or attached project id ('prj_...') to pull Linear issues from"),
        }, required: ["name"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = false, OpenWorldHint = false },
    };

    private static Tool SyncLinearTool { get; } = new()
    {
        Name = SyncLinear,
        Description = "Pull Linear issues from a project-backed Sindri board's linked Linear project onto the board as cards (idempotent; respects hands-off cards).",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["board"] = BoardIdProp,
        }, required: ["board"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static Tool CardGetTool { get; } = new()
    {
        Name = CardGet,
        Description = "Read one Sindri board card with its links, conflicts and history. Titles, issue keys, reasons and link notes are fenced as untrusted.",
        InputSchema = ContextTools.Schema(ContextTools.PageProperties(("card", CardIdProp)), required: ["card"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    private static Tool CardUpsertTool { get; } = new()
    {
        Name = CardUpsert,
        Description = "Add a card to a Sindri board or update the existing card for the same work (idempotent by linearIssue or localKey). Optionally link a primary PR in the same call.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["board"] = BoardIdProp,
            ["title"] = ContextTools.Property("string", "Card title, 1 to 300 characters on one line"),
            ["column"] = ContextTools.Property("string", "Initial column for a new card; existing cards keep their column"),
            ["source"] = ContextTools.Property("string", "Work source kind: 'linear' (requires linearIssue) or 'local'", bounds: new ContextTools.PropertyBounds(Allowed: ["linear", "local"])),
            ["linearIssue"] = ContextTools.Property("string", "Linear issue immutable UUID or 'linear:issue/<uuid>' (never the issue key)"),
            ["workspace"] = ContextTools.Property("string", "Linear workspace slug for display"),
            ["localKey"] = ContextTools.Property("string", "Stable caller key for local work without a Linear issue"),
            ["issueKey"] = ContextTools.Property("string", "Display issue key, e.g. AW-4916"),
            ["pr"] = ContextTools.Property("string", "Optional PR reference ('owner/name#42') to link as the card's primary PR"),
        }, required: ["board", "title"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static Tool CardLinkTool { get; } = new()
    {
        Name = CardLink,
        Description = "Link a Sindri board card to a PR, workflow run, session, branch or evidence reference. Pass exactly one of pr, run, session, branch or evidence.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["card"] = CardIdProp,
            ["pr"] = ContextTools.Property("string", "PR reference in owner/name#number form"),
            ["run"] = ContextTools.Property("string", "Workflow run id"),
            ["session"] = ContextTools.Property("string", "Session id"),
            ["branch"] = ContextTools.Property("string", "Branch reference in owner/name:branch form"),
            ["evidence"] = ContextTools.Property("string", "Evidence link or file path"),
            ["primary"] = ContextTools.Property("boolean", "Mark a linked PR as the card's primary PR"),
            ["from"] = ContextTools.Property("string", "One-line note describing what created the link"),
            ["version"] = VersionProp,
        }, required: ["card"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static Tool CardMoveTool { get; } = new()
    {
        Name = CardMove,
        Description = "Move a Sindri board card to another column on its board (case-insensitive match).",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["card"] = CardIdProp,
            ["column"] = ContextTools.Property("string", "Target column name on the card's board"),
            ["version"] = VersionProp,
        }, required: ["card", "column"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static Tool CardReopenTool { get; } = new()
    {
        Name = CardReopen,
        Description = "Reopen a Sindri board card with a reason and optional reverting PR reference.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["card"] = CardIdProp,
            ["reason"] = ContextTools.Property("string", "Why the card is reopened, 1 to 300 characters on one line"),
            ["revertPr"] = ContextTools.Property("string", "Optional PR that reverted the fix, in owner/name#number form"),
            ["version"] = VersionProp,
        }, required: ["card", "reason"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = false, OpenWorldHint = false },
    };

    private static Tool CardHandsOffTool { get; } = new()
    {
        Name = CardHandsOff,
        Description = "Turn a Sindri board card's hands-off flag on (pauses background automation and cancels in-flight automated runs) or off. Pass on (true/false) or off (true).",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["card"] = CardIdProp,
            ["on"] = ContextTools.Property("boolean", "True turns hands-off on; false turns it off"),
            ["off"] = ContextTools.Property("boolean", "True turns hands-off off (alternative to on: false)"),
            ["version"] = VersionProp,
        }, required: ["card"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    /// <summary>Every board_* tool in registration order.</summary>
    internal static IReadOnlyList<Tool> All { get; } =
        [ListTool, GetTool, CreateTool, SyncLinearTool, CardGetTool, CardUpsertTool, CardLinkTool, CardMoveTool, CardReopenTool, CardHandsOffTool];
}
