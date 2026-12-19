using System.Text.RegularExpressions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// The goldens of 'GET /sindri/remote' (issue 5561): where remote access stands, for the owner; a session is refused. Two values differ per machine and per
/// home, the ssh target and the install id, so the scenario writes a fixed word in their place and the golden pins every other field.
/// </summary>
internal static partial class RemoteScenarios
{
    private const string Slug = "remote";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [(Slug, "off"), (Slug, "session-refused")];

    /// <summary>Whether this class owns the scenario.</summary>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>True when it does.</returns>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Runs the scenario against <paramref name="host"/> and returns the answer's body.</summary>
    /// <param name="host">The golden host.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>The body, with the ssh target and the install id replaced.</returns>
    public static async Task<string> Body(GoldenHost host, string scenario)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (string.Equals(scenario, "off", StringComparison.Ordinal))
        {
            return Fixed((await host.Http.Ask(Get("/sindri/remote", Human(host.Token.Value)))).Body);
        }

        using (AsSession())
        {
            return (await host.Http.Ask(Get("/sindri/remote", Human(host.Token.Value)))).Body;
        }
    }

    private static string Fixed(string body) => Target().Replace(Install().Replace(body, "\"installId\":\"INSTALL\""), "127.0.0.1:$1 USER@HOST\"");

    [GeneratedRegex("\"installId\":\"[0-9a-f]{32}\"", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Install();

    [GeneratedRegex("127\\.0\\.0\\.1:(\\d+) [^\"\\\\ ]+\"", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Target();
}
