using System.Globalization;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// Settings -> Library's three writes (PR review page spec §6.3): 'POST /library/roots', 'DELETE /library/roots/{name}' and 'POST /library/aw', every answer under the one
/// slug library-roots. A row that needs a vault adds it through the route first.
/// </summary>
internal static class LibraryRootScenarios
{
    private const string Roots = "/sindri/library/roots";
    private const string Aw = "/sindri/library/aw";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } =
    [
        ("library-roots", "added"), ("library-roots", "removed"), ("library-roots", "aw-off"),
        ("library-roots", "bad-name"), ("library-roots", "duplicate-name"), ("library-roots", "path-not-absolute"), ("library-roots", "path-too-wide"),
        ("library-roots", "too-many-vaults"), ("library-roots", "inside-another"), ("library-roots", "bad-deny"),
        ("library-roots", "remove-not-vault"), ("library-roots", "remove-unknown"), ("library-roots", "remove-repo-root"), ("library-roots", "remove-escaped-unknown"),
        ("library-roots", "session-refused"),
    ];

    /// <summary>Whether <paramref name="slug"/> and <paramref name="scenario"/> belong to this class.</summary>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Runs the scenario against <paramref name="host"/> and returns the body to compare.</summary>
    public static async Task<string> Body(GoldenHost host, string scenario, CancellationToken ct)
    {
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var human = ItemScenarios.Human(host);
        var work = """{"name":"work","path":"~/Documents/WorkVault","deny":["Private/**"]}""";
        if (Array.IndexOf(["removed", "duplicate-name", "inside-another"], scenario) >= 0)
        {
            _ = await host.Http.Ask(Post(Roots, work, human));
        }

        for (var i = 0; string.Equals(scenario, "too-many-vaults", StringComparison.Ordinal) && i < 10; i++)
        {
            _ = await host.Http.Ask(Post(Roots, string.Create(CultureInfo.InvariantCulture, $$"""{"name":"v{{i}}","path":"~/Documents/V{{i}}","deny":[]}"""), human));
        }

        return scenario switch
        {
            "added" => (await host.Http.Ask(Post(Roots, """{"name":"harbor-notes","path":"~/Documents/Harbor","deny":["Private/**"]}""", human))).Body,
            "removed" => (await host.Http.Ask(Delete(Roots + "/work", human))).Body,
            "aw-off" => (await host.Http.Ask(Post(Aw, """{"on":false}""", human))).Body,
            "bad-name" => (await host.Http.Ask(Post(Roots, """{"name":"Work Notes","path":"~/Documents/Notes","deny":[]}""", human))).Body,
            "duplicate-name" => (await host.Http.Ask(Post(Roots, """{"name":"work","path":"~/Documents/Other","deny":[]}""", human))).Body,
            "path-not-absolute" => (await host.Http.Ask(Post(Roots, """{"name":"notes","path":"Documents/Notes","deny":[]}""", human))).Body,
            "path-too-wide" => (await host.Http.Ask(Post(Roots, """{"name":"notes","path":"~","deny":[]}""", human))).Body,
            "too-many-vaults" => (await host.Http.Ask(Post(Roots, """{"name":"eleventh","path":"~/Documents/Eleventh","deny":[]}""", human))).Body,
            "inside-another" => (await host.Http.Ask(Post(Roots, """{"name":"q4","path":"~/Documents/WorkVault/Q4","deny":[]}""", human))).Body,
            "bad-deny" => (await host.Http.Ask(Post(Roots, """{"name":"notes","path":"~/Documents/Notes","deny":["/etc/**"]}""", human))).Body,
            "remove-not-vault" => (await host.Http.Ask(Delete(Roots + "/aw", human))).Body,
            "remove-unknown" => (await host.Http.Ask(Delete(Roots + "/old-notes", human))).Body,
            "remove-repo-root" => (await host.Http.Ask(Delete(Roots + "/repo%3Aacme%2Fapi", human))).Body,
            "remove-escaped-unknown" => (await host.Http.Ask(Delete(Roots + "/no%2Fsuch", human))).Body,
            _ => (await host.Http.Ask(Post(Roots, """{"name":"harbor-notes","path":"~/Documents/Harbor","deny":[]}""", ItemScenarios.Session("demo")))).Body,
        };
    }
}
