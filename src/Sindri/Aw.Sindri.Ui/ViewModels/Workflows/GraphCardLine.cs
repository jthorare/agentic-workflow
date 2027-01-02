using System.Buffers;
using System.Globalization;
using System.Text.Json;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// The words on a workflow card (#3684): line 1 is the step's title or, with no title, the block's name (never the id); line 2 is one settings line per block kind,
/// made from the node's config as the workflow read serves it. A pure function: no Avalonia, no API calls.
/// </summary>
internal static class GraphCardLine
{
    // The catalog's block titles (Aw.Sindri.Core/Graph/Blocks/*Block.cs Title): the name when the server sent no kindTitle for a node.
    private static readonly Dictionary<string, string> _names = new(StringComparer.Ordinal)
    {
        ["manual"] = "When called",
        ["schedule"] = "Schedule",
        ["connection_event"] = "Connection event",
        ["code"] = "Code",
        ["condition"] = "If",
        ["http"] = "HTTP request",
        ["notify"] = "Send notification",
        ["run_outcome"] = "Record how the run ended",
        ["wait"] = "Wait",
        ["collect"] = "Collect",
        ["prompt"] = "Prompt",
        ["create_item"] = "Create item",
        ["board_card"] = "Board card",
        ["board_create"] = "Create board",
        ["board_card_upsert"] = "Upsert board card",
        ["board_card_link"] = "Link board card",
        ["board_card_move"] = "Move board card",
        ["board_list_cards"] = "List board cards",
        ["board_card_merge"] = "Merge board card",
        ["proof_evaluate"] = "Check the card's proof",
        ["run_agent"] = "Run agent",
        ["run_workflow"] = "Run workflow",
        ["for_each"] = "For each",
        ["call_tool"] = "Toolkit tool",
        ["ask_owner"] = "Ask owner",
        ["only_new"] = "Only new",
        ["memory_search"] = "Recall",
        ["memory_write"] = "Remember",
        ["memory_forget"] = "Forget",
    };

    /// <summary>The block's name: the served kind title, else the catalog's title for the type, else the type itself with its underscores as spaces.</summary>
    /// <param name="type">The block type, such as "code".</param>
    /// <param name="kindTitle">The kind title the workflow read served for the node, or null.</param>
    /// <returns>The name, never empty for a non-empty type.</returns>
    internal static string KindName(string type, string? kindTitle) =>
        kindTitle is { Length: > 0 } served ? served
        : _names.TryGetValue(type, out var name) ? name
        : type.Replace('_', ' ');

    /// <summary>Card line 1: the title in the person's words, or the block's name when the step has none.</summary>
    /// <param name="title">The node's title as served (may be empty).</param>
    /// <param name="type">The block type.</param>
    /// <param name="kindTitle">The served kind title, or null.</param>
    /// <returns>The line.</returns>
    internal static string Title(string title, string type, string? kindTitle) =>
        title.Trim().Length > 0 ? title.Trim() : KindName(type, kindTitle) is { Length: > 0 } name ? name : NoKind;

    /// <summary>Line 1 of an untitled step whose type is empty too: the card never shows an empty first line (#4032).</summary>
    internal const string NoKind = "Step";

    /// <summary>Card line 2: one settings line for the block kind. The schedule's line is the server's (it knows the time zone rules); the other kinds read their config.
    /// When a kind's settings are missing the line is the block's name.</summary>
    /// <param name="type">The block type.</param>
    /// <param name="config">The node's "config" object as served, or default when there is none.</param>
    /// <param name="summary">The summary line the workflow read served for the node, or null.</param>
    /// <param name="kindTitle">The served kind title, or null.</param>
    /// <returns>The line, never empty.</returns>
    internal static string Settings(string type, JsonElement config, string? summary, string? kindTitle)
    {
        var name = KindName(type, kindTitle);
        var line = string.Equals(type, "schedule", StringComparison.Ordinal)
            ? (summary is { Length: > 0 } && !string.Equals(summary, name, StringComparison.Ordinal) ? summary : null)
            : _lines.TryGetValue(type, out var read) ? read(config) : null;
        return line ?? (summary is { Length: > 0 } ? summary : name);
    }

    // One reader per block kind: the settings line from the config, or null when the setting it needs is missing.
    private static readonly Dictionary<string, Func<JsonElement, string?>> _lines = new(StringComparer.Ordinal)
    {
        ["manual"] = static _ => "From Run now or the API",
        ["code"] = Code,
        ["condition"] = static c => Prefixed("If ", Str(c, "when")),
        ["http"] = Http,
        ["notify"] = static c => Prefixed("Notify: ", Str(c, "title")),
        ["run_outcome"] = static c => Prefixed("Outcome: ", Str(c, "kind")),
        ["wait"] = Wait,
        ["collect"] = static c => Prefixed("Collect ", Str(c, "items")),
        ["prompt"] = Prompt,
        ["create_item"] = static c => "Create item in " + (Str(c, "repo") ?? "the queue"),
        ["board_card"] = static c => Prefixed("Read card ", Str(c, "cardId")),
        ["board_create"] = static c => Prefixed("Create board ", Str(c, "name")),
        ["board_card_upsert"] = static c => Prefixed("Upsert card ", Str(c, "title")),
        ["board_card_link"] = static c => Prefixed("Link ", Str(c, "reference")),
        ["board_card_move"] = static c => Prefixed("Move card to ", Str(c, "column")),
        ["board_list_cards"] = static c => Prefixed("List cards in ", Str(c, "column")),
        ["board_card_merge"] = static c => Str(c, "approvalNode") is { } asked ? "Merge after your yes in " + asked : "Merge when the board allows it",
        ["proof_evaluate"] = static c =>
            c.ValueKind == JsonValueKind.Object && c.TryGetProperty("run", out var run) && run.ValueKind == JsonValueKind.True
                ? "Run the board's proof command"
                : "Read the card's proof",
        ["run_agent"] = RunAgent,
        ["run_workflow"] = static c => Prefixed("Run workflow ", Str(c, "workflow")),
        ["for_each"] = static c => Prefixed("For each of ", Str(c, "items")),
        ["call_tool"] = CallTool,
        ["ask_owner"] = static c => Prefixed("Ask: ", Str(c, "question")),
    };

    private static string? Prefixed(string prefix, string? value) => value is null ? null : prefix + value;

    private static string? Http(JsonElement config) =>
        Str(config, "url") is { } url ? (Str(config, "method") ?? "GET").ToUpperInvariant() + " " + Host(url) : null;

    private static string? Prompt(JsonElement config)
    {
        if (config.ValueKind == JsonValueKind.Object && config.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Object)
        {
            return "Prompt, answer as fields";
        }

        return Str(config, "prompt") is null ? null : "Prompt, answer in text";
    }

    private static string? RunAgent(JsonElement config) =>
        Str(config, "agent") is { } agent ? "Run " + agent + (Str(config, "repo") is { } repo ? " in " + repo : string.Empty) : null;

    private static string? CallTool(JsonElement config) =>
        Str(config, "tool") is { } tool ? (Str(config, "toolkit") is { } kit ? kit + " · " + tool : tool) : null;

    private static string? Code(JsonElement config)
    {
        if (Str(config, "code") is not { } code)
        {
            return null;
        }

        var lines = code.Split('\n').Count(l => l.Trim().Length > 0);
        return string.Create(CultureInfo.InvariantCulture, $"C# · {lines} {(lines == 1 ? "line" : "lines")}");
    }

    private static string? Wait(JsonElement config) =>
        Str(config, "duration") is { } duration ? "Wait " + Duration(duration)
        : Str(config, "until") is { } until ? "Wait until " + until + (Str(config, "timezone") is { } zone ? " " + zone : string.Empty)
        : null;

    // "15m" reads "15 minutes"; a value it can't read is shown as written.
    private static string Duration(string text)
    {
        var t = text.Trim();
        if (t.Length < 2 || !int.TryParse(t[..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            return t;
        }

        var unit = t[^1] switch { 's' => "second", 'm' => "minute", 'h' => "hour", 'd' => "day", _ => null };
        return unit is null ? t : string.Create(CultureInfo.InvariantCulture, $"{n} {unit}{(n == 1 ? string.Empty : "s")}");
    }

    // The host and path only: no scheme, no user or password before an @, no query, no fragment. "https://status.example.com/api?key=1#top" reads "status.example.com/api".
    private static string Host(string url)
    {
        var rest = PastToken(PastPassword(url[SchemeEnd(url)..]));
        var end = rest.IndexOfAny(['?', '#']);   // the query and the fragment never show: a key can sit in either (#4032)
        rest = end < 0 ? rest : rest[..end];
        var slash = rest.IndexOf('/', StringComparison.Ordinal);
        var user = (slash < 0 ? rest : rest[..slash]).LastIndexOf('@');   // user:password@ before the host, never an @ in the path
        return user < 0 ? rest : rest[(user + 1)..];
    }

    // A url password never shows (#4063, #4156). The text before the last @ of the whole url is a user and password whenever it holds a ':', wherever that
    // ':' sits: a raw /, ? or # in the user name or the password moves it past the first separator, so no separator is trusted to end the host. The card
    // then keeps only what follows the last @, and no password reaches past its own @. The ':' inside a leading [IPv6 address] are the host's own.
    // The cost, on purpose: host:8080/@name and host/a:b@c show the text after the @. A wrong host on an odd url is better than a password on screen.
    private static string PastPassword(string rest)
    {
        var lastAt = rest.LastIndexOf('@');
        var colon = lastAt < 0 ? -1 : rest.IndexOf(':', AfterAddress(rest));
        return colon < 0 || colon > lastAt ? rest : rest[(lastAt + 1)..];
    }

    // The index after "scheme://", or 0 (#4168): a "://" ends a scheme only after one or more letters, digits, '+', '-' or '.'; one inside a password does not.
    private static int SchemeEnd(string url)
    {
        var at = url.IndexOf("://", StringComparison.Ordinal);
        return at > 0 && !url.AsSpan(0, at).ContainsAnyExcept(_schemeChars) ? at + 3 : 0;
    }

    // A token as the user name, with no ':' and a raw /, ? or # in it (#4168): when an @ comes after the first separator and the text before that separator
    // is no host (no '.', not localhost, no [address], each with an optional :port), only what follows the last @ is kept. The cost, on purpose: a bare
    // one-word host with an @ later in its path (host/x@y) shows the text after the @, because a one-word first segment can't be told from a token.
    private static string PastToken(string rest)
    {
        var first = rest.IndexOfAny(['/', '?', '#']);
        var lastAt = rest.LastIndexOf('@');
        return first < 0 || lastAt < first || LooksLikeHost(rest[..first]) ? rest : rest[(lastAt + 1)..];
    }

    // A host as the card may show one: a dotted name, localhost (any case) or a [IPv6 address], with an optional :digits port.
    private static bool LooksLikeHost(string head)
    {
        var address = AfterAddress(head);
        var colon = address > 0 ? address : head.IndexOf(':', StringComparison.Ordinal);
        var name = colon < 0 ? head : head[..colon];
        var port = colon < 0 ? string.Empty : head[colon..];
        var portOk = port.Length == 0 || (port.Length > 1 && port[0] == ':' && !port.AsSpan(1).ContainsAnyExcept(_digits));
        return portOk && (address > 0 || name.Contains('.', StringComparison.Ordinal) || string.Equals(name, "localhost", StringComparison.OrdinalIgnoreCase));
    }

    private static readonly SearchValues<char> _schemeChars = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789+-.");

    private static readonly SearchValues<char> _digits = SearchValues.Create("0123456789");

    // The index after a leading [IPv6 address], or 0. Only hex digits, ':' and '.' with two or more ':' count as an address, so "[a:secret]" hides no ':', and the
    // ']' must end the text or come before ':', '/', '?' or '#', so "[a::1]p/w" (a user name and password) is no address.
    private static int AfterAddress(string rest)
    {
        var close = rest.StartsWith('[') ? rest.IndexOf(']', StringComparison.Ordinal) : -1;
        if (close < 2)
        {
            return 0;
        }

        var inside = rest.AsSpan(1, close - 1);
        var next = close + 1 < rest.Length ? rest[close + 1] : ':';   // an address ends the host or is followed by its port or a separator (#4168)
        var isAddress = inside.Count(':') >= 2 && !inside.ContainsAnyExcept(_addressChars) && next is ':' or '/' or '?' or '#';
        return isAddress ? close + 1 : 0;
    }

    private static readonly SearchValues<char> _addressChars = SearchValues.Create("0123456789abcdefABCDEF:.");

    private static string? Str(JsonElement config, string name) =>
        config.ValueKind == JsonValueKind.Object && config.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { } s && s.Trim().Length > 0 ? s.Trim() : null;
}
