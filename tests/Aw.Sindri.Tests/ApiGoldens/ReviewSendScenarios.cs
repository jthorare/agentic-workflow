using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>Sending a review (issue 3099): 'POST /reviews/{owner}/{repo}/{number}/review' against the fake forge.</summary>
internal static class ReviewSendScenarios
{
    private const string Route = "/sindri/reviews/acme/api/1/review";
    private static readonly string _head = new('a', 40);

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [("reviews-send", "sent"), ("reviews-send", "moved"), ("reviews-send", "invalid"), ("reviews-rerun", "rerun-moved")];

    /// <summary>Whether <paramref name="slug"/> and <paramref name="scenario"/> belong to this class.</summary>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Starts the scenario's host with one stored PR and its forge pull.</summary>
    public static Task<GoldenHost> Start(CancellationToken ct) =>
        GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml + "context:\n  sources:\n    github: { repos: [acme/api] }\n", extra: services =>
        {
            var forge = new FakePullRequests(["github.com"]);
            _ = forge.Add(new PullRepo("github.com", "acme", "api"), 1, "feat/retry", _head);
            var record = new ReviewPull("acme/api", 1, "Add retry budget", "sam-dev", Draft: false, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, _head, [], [], ReviewersRead: true, [], Url: "https://github.com/acme/api/pull/1");
            _ = services.Replace(ServiceDescriptor.Singleton<IPullRequests>(forge));
            _ = services.Replace(ServiceDescriptor.Singleton<IReviewFacts>(new FakeReviewFacts().With(new ReviewFactsSnapshot([record], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, [])))));
        });

    /// <summary>Runs the scenario against <paramref name="host"/> and returns the body to compare.</summary>
    public static async Task<string> Body(GoldenHost host, string scenario, CancellationToken ct)
    {
        if (string.Equals(scenario, "rerun-moved", StringComparison.Ordinal))
        {
            return (await host.Http.Ask(Post("/sindri/reviews/acme/api/1/rerun", $$"""{"head":"{{new string('b', 40)}}"}""", ItemScenarios.Human(host)))).Body;
        }

        _ = ct;
        var head = string.Equals(scenario, "moved", StringComparison.Ordinal) ? new string('b', 40) : _head;
        var verdict = string.Equals(scenario, "invalid", StringComparison.Ordinal) ? "merge" : "approve";
        var body = $$"""{"verdict":"{{verdict}}","head":"{{head}}","send":"6f1f6e0a-9d0b-4a55-9b1a-0d8f4f3b7a11","body":"Looks right."}""";
        return (await host.Http.Ask(Post(Route, body, ItemScenarios.Human(host)))).Body;
    }
}
