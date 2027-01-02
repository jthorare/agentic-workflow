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
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [("boards", "created"), ("boards", "name-taken"), (BoardStatusScenarios.Slug, BoardStatusScenarios.Composed), (BoardStatusScenarios.Slug, BoardStatusScenarios.Skipped), (BoardAgentsScenarios.Slug, BoardAgentsScenarios.Listed), (BoardOutcomesScenarios.Slug, BoardOutcomesScenarios.Listed), (AgentChoicesScenarios.Slug, AgentChoicesScenarios.Listed), .. BoardWriteScenarios.All];

    /// <summary>Whether this class owns the scenario.</summary>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>True when it does.</returns>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>The host the scenario runs on.</summary>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <param name="ct">Cancels the start.</param>
    /// <returns>A started host.</returns>
    public static Task<GoldenHost> Start(string slug, string scenario, CancellationToken ct) =>
        scenario == BoardStatusScenarios.Skipped ? BoardStatusScenarios.StartSkipped(ct) :
        slug == BoardAgentsScenarios.Slug ? BoardAgentsScenarios.Start(ct) :
        slug == AgentChoicesScenarios.Slug ? AgentChoicesScenarios.Start(ct) :
        string.Equals(slug, "boards", StringComparison.Ordinal) || string.Equals(slug, BoardOutcomesScenarios.Slug, StringComparison.Ordinal) || string.Equals(slug, BoardStatusScenarios.Slug, StringComparison.Ordinal) ? GoldenHost.Start(temporary: true, ct) : BoardWriteScenarios.Start(slug, ct);

    /// <summary>Runs the scenario against <paramref name="host"/> and returns the answer's body.</summary>
    /// <param name="host">The golden host.</param>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <param name="ct">Cancels the run.</param>
    /// <returns>The body.</returns>
    public static async Task<string> Answer(GoldenHost host, string slug, string scenario, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (slug == BoardStatusScenarios.Slug)
        {
            return scenario == BoardStatusScenarios.Skipped ? await BoardStatusScenarios.AnswerSkipped(host, ct) : await BoardStatusScenarios.Answer(host, ct);
        }

        if (slug == BoardAgentsScenarios.Slug)
        {
            return await BoardAgentsScenarios.Answer(host, ct);
        }

        if (slug == BoardOutcomesScenarios.Slug)
        {
            return await BoardOutcomesScenarios.Answer(host, ct);
        }

        if (slug == AgentChoicesScenarios.Slug)
        {
            return await AgentChoicesScenarios.Answer(host);
        }

        if (slug != "boards")
        {
            return await BoardWriteScenarios.Answer(host, slug, scenario, ct);
        }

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
