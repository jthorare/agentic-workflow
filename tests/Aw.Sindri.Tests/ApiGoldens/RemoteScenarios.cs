using System.Text.RegularExpressions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// The goldens of 'GET /sindri/remote' and 'POST /sindri/remote/pair-codes' (issue 5561), the two answers 'sindri remote status --json' and 'sindri remote pair --json' print and the phone app reads over ssh: a contract. A session is refused both. Two values differ per machine and per
/// home, the ssh target and the install id, so the scenario writes a fixed word in their place and the golden pins every other field.
/// </summary>
internal static partial class RemoteScenarios
{
    private const string Slug = "remote";
    private const string PairSlug = "remote-pair-codes";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [(Slug, "on-by-default"), (Slug, "session-refused"), (PairSlug, "minted"), (PairSlug, "session-refused")];

    /// <summary>Whether this class owns the scenario.</summary>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>True when it does.</returns>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Runs the scenario against <paramref name="host"/> and returns the answer's body.</summary>
    /// <param name="host">The golden host.</param>
    /// <param name="slug">The route's slug.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>The body, with the ssh target and the install id replaced.</returns>
    public static async Task<string> Body(GoldenHost host, string slug, string scenario)
    {
        ArgumentNullException.ThrowIfNull(host);
        return (slug, scenario) switch
        {
            (Slug, "on-by-default") => Fixed((await host.Http.Ask(Get("/sindri/remote", Human(host.Token.Value)))).Body),
            (PairSlug, "minted") => Fixed((await host.Http.Ask(Post("/sindri/remote/pair-codes", json: null, Human(host.Token.Value)))).Body),
            (Slug, _) => await AsSessionBody(host, () => Get("/sindri/remote", Human(host.Token.Value))),
            _ => await AsSessionBody(host, () => Post("/sindri/remote/pair-codes", json: null, Human(host.Token.Value))),
        };
    }

    // The request is built inside the scope: Human() answers a session's headers only there.
    private static async Task<string> AsSessionBody(GoldenHost host, Func<HttpRequestMessage> request)
    {
        using (AsSession())
        {
            return (await host.Http.Ask(request())).Body;
        }
    }

    private static string Fixed(string body) => Code.Replace(Target.Replace(Install.Replace(body, "\"installId\":\"INSTALL\""), "127.0.0.1:${port} USER@HOST\""), "\"code\":\"CODE\"");

    [GeneratedRegex("\"code\":\"[0-9A-Za-z-]+\"", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Code { get; }

    [GeneratedRegex("\"installId\":\"[0-9a-f]{32}\"", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Install { get; }

    [GeneratedRegex("127\\.0\\.0\\.1:(?<port>\\d+) [^\"\\\\ ]+\"", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Target { get; }
}
