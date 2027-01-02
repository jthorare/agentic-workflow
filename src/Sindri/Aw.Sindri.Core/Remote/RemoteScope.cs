using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Remote;

/// <summary>
/// What a paired device may do (boards PR 13, D10; issue 5561): two allow lists, so a command or a route added later is closed to a paired device until
/// someone adds it here. The set is the spec's: Boards, NeedsYou, the Wall with its terminals, the Mate, the open-PR radar, Linear edits, starting an agent (issue 7039) and the chat with any agent session (issue 7040), plus what the shell of
/// the app reads (ping, status, events, the catalog). Never on a list: pairing and revoking devices, turning remote access on or off, restart and stop, the
/// profile, connections and their keys, setup, the ledger route, MCP, the sandbox, toolkits, workflows and their runs, todos and messages.
/// </summary>
public static class RemoteScope
{
    private static readonly HashSet<string> _allowed = new(StringComparer.Ordinal)
    {
        // pairing itself, before a device exists, and a paired page's ticket for one WebSocket
        "PairDevice", "IssueSocketTicket",
        // the device's own address for Apple's notifications: set it and take it back
        "SetPushAddress", "ClearPushAddress",
        // boards and the wall
        "CreateBoard", "SetBoardSettings", "SaveBoardBinding", "SetBoardBindingState", "ArchiveBoard",
        "MoveBoardCard", "ReopenBoardCard", "UpsertBoardCard", "LinkBoardCard", "SetBoardCardDetails", "ArchiveBoardCard",
        "SetBoardCardHandsOff", "MergeCard", "AcceptProofBaseline", "SyncBoardLinear", "SyncRexWall", "FocusRexSession", "FocusSession", "ReplyToCard",
        "ReleaseCardReply",
        // what needs you
        "ActOnDecision", "Decide", "AnswerQuestion",
        // a card's agent (issue 6030): wake it, and take a waiting message back
        "WakeCardAgent", "CancelCardWake",
        // the Mate: restart, switch agent/model, answer card-agent asks, and edit standing instructions. Its terminal is a wall route
        "RestartMate", "SwitchMate", "AnswerMateAsk", "SetStandingInstructions",
        // a one-off agent in a repo of the profile (issue 7039): it runs without permission prompts, and it costs usage
        "StartSession",
        // the owner's messages to the Mate (issue 5668), typed into its terminal
        "MessageMate",
        // the owner's messages to any other agent (issue 7040): typed into its terminal, never into a question or a draft
        "MessageSession",
        // projects
        "AttachProject", "ChangeProject", "DetachProject", "HideProject",
        // reviews (RunReviewAction stays local-only: it runs host shell scripts)
        "SetReviewLogin", "SendReviewFix", "PostReviewFinding", "SubmitPullReview",
        // Linear edits
        "ActLinearTriage", "SetLinearTriageOnCall", "ChangeLinearIssue", "ChangeLinearProject",
        "CommentLinearIssue", "CreateLinearIssue", "CreateLinearProject", "PostLinearProjectUpdate",
    };

    // GET routes, each '{parameter}' written '{}' (see NormalizeRoute)
    private static readonly HashSet<string> _reads = new(StringComparer.Ordinal)
    {
        // the device's own session, and what the app's shell reads
        "/app/session", "/sindri/ping", "/sindri/status", "/sindri/events", "/sindri/events/catalog", "/sindri/commands", "/sindri/agent-choices",
        // boards
        "/sindri/boards", "/sindri/boards/{}", "/sindri/boards/{}/agents", "/sindri/boards/{}/bindings", "/sindri/boards/{}/skills",
        "/sindri/board-cards/{}", "/sindri/board-cards/{}/merge", "/sindri/board-cards/{}/proof", "/sindri/board-cards/{}/proof/{}",
        "/sindri/boards/cards/{}/agent",
        // standing instructions
        "/sindri/instructions",
        // what needs you
        "/sindri/needs-you", "/sindri/decisions", "/sindri/home", "/sindri/home/done", "/sindri/home/rank/{}", "/sindri/home/rows/{}",
        // how much of each provider is left: percentages and times only
        "/sindri/usage-limits",
        // the wall: sessions and a session's terminal (a WebSocket; typing there is a shell on the host)
        "/sindri/sessions", "/sindri/sessions/last-start", "/sindri/sessions/{}/{}", "/sindri/sessions/{}/{}/terminal",
        // the chat with any agent: what was said in its conversation (issue 7040)
        "/sindri/sessions/{}/{}/messages",
        // whether the Mate runs, its messages, and open card-agent asks. Its watch (/sindri/mate/events) saves progress when read, so it stays closed
        "/sindri/mate", "/sindri/mate/messages", "/sindri/mate/asks", "/sindri/mate/asks/{}",
        // the open-PR radar
        "/sindri/reviews", "/sindri/reviews/{}/{}/{}",
        // Linear
        "/sindri/linear/connection", "/sindri/linear/issues", "/sindri/linear/issues/{}", "/sindri/linear/lookups/{}",
        "/sindri/linear/projects/{}", "/sindri/linear/since", "/sindri/linear/triage",
        "/sindri/projects", "/sindri/projects/linear", "/sindri/projects/{}",
    };

    /// <summary>The GET routes a paired device may read, normalized.</summary>
    public static IReadOnlyCollection<string> Reads => _reads;

    /// <summary>Whether a paired device may run <paramref name="action"/> ('MarkTodo:done' is judged as 'MarkTodo').</summary>
    /// <param name="action">The catalog row's action id.</param>
    /// <returns>True when it is on the allow list.</returns>
    public static bool Allows(ActionId action)
    {
        var name = action.Value;
        var colon = name.IndexOf(':', StringComparison.Ordinal);
        return _allowed.Contains(colon < 0 ? name : name[..colon]);
    }

    /// <summary>Whether a paired device may read the GET route <paramref name="pattern"/>.</summary>
    /// <param name="pattern">The route's pattern as mapped ('/sindri/boards/{board}').</param>
    /// <returns>True when it is on the allow list.</returns>
    public static bool AllowsRead(string pattern) => _reads.Contains(NormalizeRoute(pattern));

    /// <summary>A route pattern with every parameter written '{}', so '/sindri/items/{id:long}' and '/sindri/items/{itemId}' compare equal.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <returns>The normalized text, without a trailing slash.</returns>
    public static string NormalizeRoute(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        var parts = pattern.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(static p => p.StartsWith('{') && p.EndsWith('}') ? "{}" : p);
        return "/" + string.Join('/', parts);
    }
}
