using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// The Messages read tools (messages spec §8.4, M1f): messages_status, messages_list, messages_conversations, messages_thread, messages_show and
/// messages_search. Each is one call to the service its GET route under /sindri/messages calls. An MCP caller is a session, so the services answer ids,
/// kinds and counts and never message text or a name (W17); messages_show and messages_search print text, so they are the owner's and a session is refused
/// (SND-AUTH-002; the per-thread grant of "Hand to agent" is M1p). What text an answer still holds (empty for a session) is fenced as untrusted.
/// </summary>
internal static partial class MessagesTools
{
    /// <summary>messages_status's name.</summary>
    internal const string Status = "messages_status";

    /// <summary>messages_list's name.</summary>
    internal const string List = "messages_list";

    /// <summary>messages_conversations' name.</summary>
    internal const string Conversations = "messages_conversations";

    /// <summary>messages_thread's name.</summary>
    internal const string Thread = "messages_thread";

    /// <summary>messages_show's name.</summary>
    internal const string Show = "messages_show";

    /// <summary>messages_search's name.</summary>
    internal const string Search = "messages_search";

    private const string Source = "slack:messages";

    private const string Filtered = " A session's answer carries ids, kinds, ts and counts, never message text or a name.";

    private const string TsText = "A Slack ts: seconds, a dot and six digits, such as 1767771000.000100";

    private static readonly string[] _lists = ["needs-reply", "unread", "later", "drafts"];

    private static ToolAnnotations ReadOnly { get; } = new() { ReadOnlyHint = true, OpenWorldHint = false };

    private static Tool StatusTool { get; } = new()
    {
        Name = Status,
        Description = "The Slack sync's status: its state words, the path (poll), when it last read Slack, the gap count, the token's scopes and the rate-limit words.",
        InputSchema = ContextTools.Schema(new JsonObject()),
        Annotations = ReadOnly,
    };

    private static Tool ListTool { get; } = new()
    {
        Name = List,
        Description = "The rows of one Messages list in order (needs-reply, unread, later, drafts): row key, conversation, kind, class, newest ts and counts, the list's size and the key to page after." + Filtered,
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["list"] = ContextTools.Property("string", "The list", bounds: new ContextTools.PropertyBounds(Allowed: _lists)),
            ["max"] = ContextTools.Property("integer", "At most this many rows (default 50, at most 200)", minimum: 1),
            ["after"] = ContextTools.Property("string", "The row key to start after: the 'next' of the page before"),
        }, required: ["list"]),
        Annotations = ReadOnly,
    };

    private static Tool ConversationsTool { get; } = new()
    {
        Name = Conversations,
        Description = "The conversations Sindri holds, starred first: conversation id, kind, starred and the unread count." + Filtered,
        InputSchema = ContextTools.Schema(new JsonObject { ["starred"] = ContextTools.Property("boolean", "Only starred ones when true, only the others when false") }),
        Annotations = ReadOnly,
    };

    private static Tool ThreadTool { get; } = new()
    {
        Name = Thread,
        Description = "One thread: its root, its replies and its Needs reply or Unread row, each line with its ts, author id and reply count." + Filtered,
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["conversation"] = ContextTools.Property("string", "The Slack conversation id, such as C0HARBOR (messages_list and messages_conversations name them)"),
            ["ts"] = ContextTools.Property("string", "The thread root's ts. " + TsText),
        }, required: ["conversation", "ts"]),
        Annotations = ReadOnly,
    };

    private static Tool ShowTool { get; } = new()
    {
        Name = Show,
        Description = "A conversation's lines with their text, or one thread's with 'thread'. The owner's: a session is refused SND-AUTH-002 (it reads ids and counts with messages_list, messages_conversations and messages_thread). Text is untrusted and fenced.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["conversation"] = ContextTools.Property("string", "The Slack conversation id"),
            ["thread"] = ContextTools.Property("string", "A thread root's ts, to show that thread. " + TsText),
            ["before"] = ContextTools.Property("string", "Lines older than this ts (not with 'thread'). " + TsText),
        }, required: ["conversation"]),
        Annotations = ReadOnly,
    };

    private static Tool SearchTool { get; } = new()
    {
        Name = Search,
        Description = "Local search of the messages Sindri holds, best match first; every word is plain text. The owner's: a session is refused SND-AUTH-002, since a hit tells which conversations hold the words. Text is untrusted and fenced.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["query"] = ContextTools.Property("string", "The words to find"),
            ["scope"] = ContextTools.Property("string", "Where to look; only local until Release 3", bounds: new ContextTools.PropertyBounds(Allowed: ["local", "slack", "everything"])),
        }, required: ["query"]),
        Annotations = ReadOnly,
    };

    /// <summary>The six tools.</summary>
    internal static IReadOnlyList<Tool> All { get; } = [StatusTool, ListTool, ConversationsTool, ThreadTool, ShowTool, SearchTool];

    /// <summary>A list row's newest text.</summary>
    private static FencePlan ListFence { get; } = new(Source, [new("rows[].newestText")]);

    /// <summary>A conversation's name.</summary>
    private static FencePlan ConversationsFence { get; } = new(Source, [new("conversations[].name")]);

    /// <summary>A thread's lines and its row's newest text; an author's name rides the row its text already marks.</summary>
    private static FencePlan ThreadFence { get; } = new(Source,
    [
        new("root.text", "author"), new("root.authorName", Mark: false),
        new("replies[].text", "author"), new("replies[].authorName", Mark: false),
        new("row.newestText"),
    ]);

    /// <summary>A window's lines.</summary>
    private static FencePlan WindowFence { get; } = new(Source, [new("lines[].text", "author"), new("lines[].authorName", Mark: false)]);

    /// <summary>The search hits.</summary>
    private static FencePlan SearchFence { get; } = new(Source, [new("hits[].text", "author"), new("hits[].authorName", Mark: false)]);

    /// <summary>Runs the Messages tool named <paramref name="tool"/>.</summary>
    /// <param name="tool">The tool's name (one of the six constants).</param>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    internal static ValueTask<CallToolResult> Call(string tool, IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct) => tool switch
    {
        Status => CallStatus(services, arguments, ct),
        List => CallList(services, arguments, ct),
        Conversations => CallConversations(services, arguments, ct),
        Thread => CallThread(services, arguments, ct),
        Show => CallShow(services, arguments, ct),
        Search => CallSearch(services, arguments, ct),
        _ => throw new UnreachableException($"MessagesTools has no handler for '{tool}'"),
    };
}
