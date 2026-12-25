using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>'POST /reviews/repos' {repo}: the board's and Reviews' offer to read a repo's pull requests.</summary>
internal static class ReadPullRequestsScenarios
{
    internal const string Route = "/sindri/reviews/repos";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [("reviews-repos", "added"), ("reviews-repos", "not-in-profile")];

    /// <summary>Whether <paramref name="slug"/> and <paramref name="scenario"/> belong to this class.</summary>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Runs the scenario against <paramref name="host"/> and returns the body to compare.</summary>
    public static async Task<string> Body(GoldenHost host, string scenario, CancellationToken ct)
    {
        await File.WriteAllTextAsync(Path.Combine(host.Home, "profile", "profile.yaml"), GoldenHost.ProfileYaml + "repos:\n  - name: app\n    path: /work/app\n", ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var body = string.Equals(scenario, "added", StringComparison.Ordinal) ? """{"repo":"acme/app"}""" : """{"repo":"acme/other"}""";
        return (await host.Http.Ask(Post(Route, body, ItemScenarios.Human(host)))).Body;
    }
}
