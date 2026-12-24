using Aw.Sindri.Tests.Launch.Usage;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// The goldens of 'GET /sindri/usage-limits' (issue 6062), one per state word. The real Codex reader answers, over a temp CODEX_HOME: with that variable unset it would read the sessions of
/// whoever runs the test.
/// </summary>
internal static class UsageLimitScenarios
{
    private const string Slug = "usage-limits";
    private const string Figure = "figure";
    private const string Unreadable = "unreadable";
    private const string Rollout = "sessions/2025/12/31/rollout-a.jsonl";

    // The host's clock stands at 2026-01-01T00:00:00Z: the first window started over an hour before (1767222000), the second does in three days (1767484800).
    private const string FigureLine = """{"timestamp":"2025-12-31T23:50:00.000Z","type":"event_msg","payload":{"type":"token_count","rate_limits":{"primary":{"used_percent":97,"window_minutes":300,"resets_at":1767222000},"secondary":{"used_percent":12.5,"window_minutes":10080,"resets_at":1767484800}}}}""";

    private const string DamagedLine = """{"timestamp":"2025-12-31T23:50:00.000Z","payload":{"rate_limits":{"primary":{"used_percent":"lots"}}}}""";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [(Slug, Figure), (Slug, "missing"), (Slug, Unreadable)];

    /// <summary>Whether this class owns the scenario.</summary>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>True when it does.</returns>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Starts the host over a Codex home with the scenario's rollout; 'missing' has none.</summary>
    /// <param name="scenario">The scenario.</param>
    /// <param name="ct">Cancels the start.</param>
    /// <returns>The host, which deletes the Codex home when it is disposed.</returns>
    public static async Task<GoldenHost> Start(string scenario, CancellationToken ct)
    {
        var codex = new UsageFixture();
        try
        {
            var line = scenario switch
            {
                Figure => FigureLine,
                Unreadable => DamagedLine,
                _ => null,
            };
            if (line is not null)
            {
                codex.Write(Rollout, line);
            }

            var host = await GoldenHost.Start(temporary: true, ct, environment: new Dictionary<string, string>(StringComparer.Ordinal) { ["CODEX_HOME"] = codex.Root });
            host.Own(codex);
            return host;
        }
        catch
        {
            codex.Dispose();
            throw;
        }
    }

    /// <summary>The route's body.</summary>
    /// <param name="host">The golden host.</param>
    /// <returns>The body.</returns>
    public static async Task<string> Body(GoldenHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        return (await host.Http.Ask(Get("/sindri/usage-limits", Human(host.Token.Value)))).Body;
    }
}
