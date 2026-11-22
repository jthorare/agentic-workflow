using Aw.Sindri.Tests.Messages;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// The Messages goldens (messages spec §8.2, §14 M1f). <see cref="Built"/> holds the rows whose routes serve the store (lists, conversations, a window, a
/// thread and, from M1h, the local read-pointer writes): they are the "Messages" group of <see cref="ApiScenarios.Groups"/>, run by <see cref="MessagesApiGoldenTests"/>. <see cref="Pending"/> holds
/// status and local search, whose services are still stubs until M1f's second PR; they join the group with their golden files. Every scenario but the
/// empty list seeds <see cref="MessageSeed"/> through the host's own store; each request is the owner's, except the session row's.
/// </summary>
internal static class MessageScenarios
{
    /// <summary>The rows the routes serve now, each with its golden file.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> Built { get; } =
    [
        ("messages-lists-id", "needs-reply"), ("messages-lists-id", "unread"), ("messages-lists-id", "needs-reply-empty"), ("messages-lists-id", "session-needs-reply"),
        ("messages-conversations", "some"),
        ("messages-conversations-id-messages", "with-gap"),
        ("messages-threads-id-id", "root-and-replies"),
        ("messages-conversations-id-read", "read"), ("messages-conversations-id-read", "session"), ("messages-conversations-id-read", "unknown"),
        ("messages-conversations-id-unread", "unread"),
        ("messages-lists-unread-read", "all"),
        ("messages-lists-unread-unread", "undo"),
    ];

    /// <summary>The rows of M1f's second PR (status, local search): no golden file yet.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> Pending { get; } =
    [
        ("messages-status", "polling"),
        ("messages-search", "local"),
    ];

    /// <summary>The (slug, scenario) pairs of this class: one per list, its empty state and a session's reading.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [.. Built, .. Pending];

    /// <summary>The list rows only (the first red test of M1f, 'ApiGoldens_messages_lists').</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> Lists { get; } = [.. All.Where(static r => r.Slug == "messages-lists-id")];

    /// <summary>Whether this class owns a row of the group.</summary>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>True when it does.</returns>
    public static bool Handles(string slug, string scenario) => Built.Contains((slug, scenario));

    /// <summary>The route a row asks.</summary>
    /// <param name="slug">The slug.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>The path under the host.</returns>
    public static string Path(string slug, string scenario) => (slug, scenario) switch
    {
        ("messages-lists-id", "unread") => "/sindri/messages/lists/unread",
        ("messages-lists-id", _) => "/sindri/messages/lists/needs-reply",
        ("messages-status", _) => "/sindri/messages/status",
        ("messages-conversations", _) => "/sindri/messages/conversations",
        ("messages-conversations-id-messages", _) => "/sindri/messages/conversations/C0HARBOR/messages",
        ("messages-threads-id-id", _) => "/sindri/messages/threads/C0HARBOR/1767771000.000100",
        ("messages-conversations-id-read", "unknown") => "/sindri/messages/conversations/D0NOWHERE/read",
        ("messages-conversations-id-read", _) => "/sindri/messages/conversations/D0SAM/read",
        ("messages-conversations-id-unread", _) => "/sindri/messages/conversations/C0HARBOR/unread",
        ("messages-lists-unread-read", _) => "/sindri/messages/lists/unread/read",
        ("messages-lists-unread-unread", _) => "/sindri/messages/lists/unread/unread",
        _ => "/sindri/messages/search?q=fare&scope=local",
    };

    /// <summary>Seeds the row's store (all but the empty list) and returns the answer's body.</summary>
    /// <param name="host">The golden host.</param>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <param name="ct">Cancels the run.</param>
    /// <returns>The body.</returns>
    public static async Task<string> Body(GoldenHost host, string slug, string scenario, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (scenario != "needs-reply-empty")
        {
            await MessageSeed.Seed(host.App.Services, host.Home, ct);
        }

        if (Pointer(slug) is { } json)
        {
            return await Write(host, Path(slug, scenario), json, session: scenario == "session");
        }

        if (scenario != "session-needs-reply")
        {
            return (await host.Http.Ask(Get(Path(slug, scenario), Human(host.Token.Value)))).Body;
        }

        using (AsSession())   // why: Human reads the scope when it builds the headers, so the request is built inside it
        {
            return (await host.Http.Ask(Get(Path(slug, scenario), Human(host.Token.Value)))).Body;
        }
    }

    // The body of a local read-pointer write (M1h), or null for a read: '{ts}' for one conversation, '{conversations: [{id, ts}]}' for Mark all read.
    private static string? Pointer(string slug) => slug switch
    {
        "messages-conversations-id-read" => $$"""{"ts":"{{MessageSeed.SamAsk}}"}""",
        "messages-conversations-id-unread" => $$"""{"ts":"{{MessageSeed.KimReply}}"}""",
        "messages-lists-unread-read" => $$"""{"conversations":[{"id":"{{MessageSeed.Sam}}","ts":"{{MessageSeed.SamAsk}}"},{"id":"{{MessageSeed.Harbor}}","ts":"{{MessageSeed.LeeLunch}}"}]}""",
        "messages-lists-unread-unread" => $$"""{"conversations":[{"id":"{{MessageSeed.Sam}}","ts":"0000000000.000000"}]}""",
        _ => null,
    };

    private static async Task<string> Write(GoldenHost host, string path, string json, bool session)
    {
        if (!session)
        {
            return (await host.Http.Ask(Post(path, json, Human(host.Token.Value)))).Body;
        }

        using (AsSession())   // why: a session is refused (SND-AUTH-002): the read pointers are the owner's (§8.4)
        {
            return (await host.Http.Ask(Post(path, json, Human(host.Token.Value)))).Body;
        }
    }
}
