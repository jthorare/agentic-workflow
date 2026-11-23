using Aw.Sindri.Host.Commands;
using Aw.Sindri.Host.Mcp;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.AspNetCore.Routing;

namespace Aw.Sindri.Tests.Messages;

/// <summary>
/// Every /sindri/messages route has a verb, or an owner-only row naming the phase that adds its verb (messages spec §8.4,
/// 'Every_route_has_a_verb_or_an_owner_only_row'). The routes are read from the host's endpoint table, so a new route fails here the day it is mapped
/// until it gets a row; a row for a route the host no longer maps fails too. A verb row names the CLI verb (its line must be in 'sindri help') and the
/// MCP tool (it must be in tools/list).
/// </summary>
public sealed class MessagesRouteVerbsTests
{
    // why: one row per route: the 'sindri messages' verb and the messages_* tool that call it
    private static readonly Dictionary<string, (string Cli, string Tool)> _verbs = new(StringComparer.Ordinal)
    {
        ["GET /sindri/messages/status"] = ("messages status", MessagesTools.Status),
        ["GET /sindri/messages/lists/{list}"] = ("messages list", MessagesTools.List),
        ["GET /sindri/messages/conversations"] = ("messages conversations", MessagesTools.Conversations),
        ["GET /sindri/messages/conversations/{conversation}/messages"] = ("messages show", MessagesTools.Show),
        ["GET /sindri/messages/threads/{conversation}/{ts}"] = ("messages thread", MessagesTools.Thread),
        ["GET /sindri/messages/search"] = ("messages search", MessagesTools.Search),
    };

    // why: a route the owner's app calls before its verb lands, with the phase that adds the verb (the write verbs are M2f). Empty today: every
    // Messages route in this build has a verb.
    private static readonly Dictionary<string, string> _ownerOnly = new(StringComparer.Ordinal);

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Every_route_has_a_verb_or_an_owner_only_row()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);

        var routes = MessagesRoutes(host);

        Assert.NotEmpty(routes);   // the table was read: an empty set would pass every check below
        Assert.DoesNotContain(routes, r => !_verbs.ContainsKey(r) && !_ownerOnly.ContainsKey(r));
        Assert.DoesNotContain(_verbs.Keys.Concat(_ownerOnly.Keys), r => !routes.Contains(r));
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_verb_row_names_a_help_line_and_a_listed_tool()
    {
        var help = Usage.Text.Split('\n').Select(static l => l.Trim().Replace("usage: ", string.Empty, StringComparison.Ordinal)).ToList();
        var tools = MessagesTools.All.Select(static t => t.Name).ToHashSet(StringComparer.Ordinal);

        Assert.All(_verbs.Values, v => Assert.Contains(help, l => l.StartsWith($"sindri {v.Cli} ", StringComparison.Ordinal)));
        Assert.All(_verbs.Values, v => Assert.Contains(v.Tool, tools));
        Assert.Equal(tools.Order(StringComparer.Ordinal), _verbs.Values.Select(static v => v.Tool).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_owner_only_row_names_the_phase_that_adds_its_verb() =>
        Assert.All(_ownerOnly.Values, phase => Assert.Matches("^M[0-9][a-z]", phase));

    // "GET /sindri/messages/..." for every mapped route under /sindri/messages, whatever prefix the group's raw text carries
    private static HashSet<string> MessagesRoutes(GoldenHost host)
    {
        var routes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var endpoint in new CompositeEndpointDataSource(((IEndpointRouteBuilder)host.App).DataSources).Endpoints.OfType<RouteEndpoint>())
        {
            var raw = endpoint.RoutePattern.RawText ?? string.Empty;
            var path = "/" + raw.TrimStart('/');
            path = path.StartsWith("/sindri/", StringComparison.Ordinal) ? path : "/sindri" + path;
            if (!path.StartsWith("/sindri/messages/", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["ANY"])
            {
                _ = routes.Add($"{method} {path}");
            }
        }

        return routes;
    }
}
