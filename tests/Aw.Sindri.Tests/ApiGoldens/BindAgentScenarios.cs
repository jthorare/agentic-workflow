using Aw.Sindri.Core.Ids;
using Aw.Sindri.Host;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Callers;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// The goldens of 'POST /sindri/agents/bind' (agent_bind, boards spec D6). 'launched-session': a session Sindri launched ties itself to an issue and a PR; the session bound is its launch's own, and
/// 'session.linked' carries the launch's actor (the write-attribution sweep covers the route with it). 'no-rex-block': a caller with no launch and no REX_BLOCK has no session of its own, SND-AUTH-002.
/// </summary>
internal static class BindAgentScenarios
{
    private const string Route = "/sindri/agents/bind";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [("agents-bind", "launched-session"), ("agents-bind", "no-rex-block")];

    /// <summary>Whether <paramref name="slug"/> and <paramref name="scenario"/> belong to this class.</summary>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Runs the scenario against <paramref name="host"/> and returns the body to compare.</summary>
    public static async Task<string> Body(GoldenHost host, string scenario, CancellationToken ct)
    {
        if (scenario == "no-rex-block")
        {
            return (await host.Http.Ask(Post(Route, """{"issue":"AW-4916"}""", Human(host.Token.Value)))).Body;
        }

        // why: agent_bind reads the session from the caller's own launch row, so the launch the call comes from must be a real one. Alone that is the first launch; under the write-attribution sweep
        // it is the sweep's launch (CallerRequests.LaunchedAs), so the 'session.linked' it appends is that launch's
        var launch = LaunchedAs is { } swept ? LaunchId.From(swept) : A.FirstLaunchId;
        using (AsHuman())   // the seeding is the launcher's and the owner's, never the session's: its first call is the bind
        {
            _ = await WrapSessionScenarios.StartLaunch(host, launch, ct);
        }

        var session = new[] { (SindriHeaders.Caller, "session"), (SindriHeaders.Client, "cli"), (SindriHeaders.Launch, launch.Value) };
        return (await host.Http.Ask(Post(Route, """{"issue":"AW-4916","pr":"jthorare/agentic-workflow#4916"}""", session))).Body;
    }
}
