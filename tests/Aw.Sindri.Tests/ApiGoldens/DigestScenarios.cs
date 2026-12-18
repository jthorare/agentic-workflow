using Aw.Sindri.Core.Digests;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Tests.Digests;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The goldens of 'GET /sindri/digest' (issue 5255): off, on with nothing delivered, a delivered digest, and what a session of one repo reads of it. The delivered one is seeded as its ledger event.</summary>
internal static class DigestScenarios
{
    private const string Slug = "digest";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [(Slug, "off"), (Slug, "on"), (Slug, "delivered"), (Slug, "session-own-repo"), (Slug, "session-other-repo")];

    /// <summary>Whether this class owns the scenario.</summary>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>True when it does.</returns>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>The live profile the scenario starts with: the digest is on in all but 'off'.</summary>
    /// <param name="scenario">The scenario.</param>
    /// <returns>The YAML.</returns>
    public static string ProfileYaml(string scenario) =>
        scenario == "off" ? ItemScenarios.ProfileYaml : ItemScenarios.ProfileYaml + "digest: { enabled: true, timezone: America/Los_Angeles, at: \"08:30\" }\n";

    /// <summary>Runs the scenario against <paramref name="host"/> and returns the answer's body.</summary>
    /// <param name="host">The golden host.</param>
    /// <param name="scenario">The scenario.</param>
    /// <param name="ct">Cancels the run.</param>
    /// <returns>The body.</returns>
    public static async Task<string> Body(GoldenHost host, string scenario, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (string.Equals(scenario, "delivered", StringComparison.Ordinal) || string.Equals(scenario, "session-own-repo", StringComparison.Ordinal) || string.Equals(scenario, "session-other-repo", StringComparison.Ordinal))
        {
            var record = Record();
            await ViewScenarios.AppendMany(host, EventTypes.DigestDelivered, [(record, record.Key())], ct);
        }

        var headers = scenario switch
        {
            "session-own-repo" => ItemScenarios.Session("demo"),
            "session-other-repo" => ItemScenarios.Session("other"),
            _ => Human(host.Token.Value),
        };
        return (await host.Http.Ask(Get("/sindri/digest", headers))).Body;
    }

    private static DigestRecord Record()
    {
        var since = DigestRig.At("2025-12-30T16:30:00Z");
        var due = since.AddDays(1);
        DigestGroup[] groups =
        [
            new("web", [new DigestEntry("wf:nightly@3:12:ask", "Ship the drifted contracts?", RepoName.From("demo"), since.AddHours(3), "workflow-run/nightly@3:12", New: true)], [], []),
            new(Project: null, [],
                [new DigestEntry("failure:service:index-sync", "failure · index-sync", Repo: null, since.AddHours(1), "service/index-sync", New: false, Failures: 3)],
                [new DigestEntry("workflow:triage", "Workflow triage works again", Repo: null, since.AddHours(5), "workflow/triage", New: true)]),
        ];
        return new DigestRecord(due, due.AddSeconds(20), since, Cursor: 7, "America/Los_Angeles", ["service:index-sync"], ["workflow:triage"], [], new DailyDigest(groups, Omitted: 1));
    }
}
