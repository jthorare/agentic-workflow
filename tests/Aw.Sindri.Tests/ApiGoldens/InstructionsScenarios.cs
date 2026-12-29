using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The goldens of the standing instructions: the read with its versions, a write, and a write from an older version. The app's tests read these files too.</summary>
internal static class InstructionsScenarios
{
    private const string Slug = "instructions";
    private const string Route = "/sindri/instructions";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [(Slug, "read"), (Slug, "written"), (Slug, "stale")];

    /// <summary>Whether this class owns the scenario.</summary>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>True when it does.</returns>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Runs the scenario against <paramref name="host"/> and returns the answer's body.</summary>
    /// <param name="host">The golden host.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>The body.</returns>
    public static async Task<string> Body(GoldenHost host, string scenario)
    {
        ArgumentNullException.ThrowIfNull(host);
        var headers = Human(host.Token.Value);
        var written = (await host.Http.Ask(Post(Route, """{"text":"Write plain English."}""", headers))).Body;
        return scenario switch
        {
            "written" => written,
            "stale" => (await host.Http.Ask(Post(Route, """{"text":"Use tabs.","baseVersion":"e3b0c44298fc1c14"}""", headers))).Body,
            _ => (await host.Http.Ask(Get(Route, headers))).Body,
        };
    }
}
