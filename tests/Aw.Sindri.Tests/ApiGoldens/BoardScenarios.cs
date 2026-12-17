using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// The goldens of 'POST /sindri/boards' (issue 5044): a board made with the default columns, and a second board of the same name for the same repo refused with SND-BOARD-409.
/// Neither names a repo, so the boards read every synced repo and no checkout's origin is asked; the board id comes from the golden host's id sequence.
/// </summary>
internal static class BoardScenarios
{
    private const string Route = "/sindri/boards";
    private const string Body = """{"name":"Sprint 12"}""";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [("boards", "created"), ("boards", "name-taken")];

    /// <summary>Whether this class owns the scenario.</summary>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>True when it does.</returns>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Runs the scenario against <paramref name="host"/> and returns the answer's body.</summary>
    /// <param name="host">The golden host.</param>
    /// <param name="scenario">The scenario.</param>
    /// <param name="ct">Cancels the run.</param>
    /// <returns>The body.</returns>
    public static async Task<string> Answer(GoldenHost host, string scenario, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(host);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);   // why: the write reads the views (the name check), so they must be live first
        var owner = Human(host.Token.Value);
        if (scenario == "name-taken")
        {
            _ = await host.Http.Ask(Post(Route, Body, owner));
            await ViewScenarios.CatchUp(host, ct);
        }

        return (await host.Http.Ask(Post(Route, Body, owner))).Body;
    }
}
