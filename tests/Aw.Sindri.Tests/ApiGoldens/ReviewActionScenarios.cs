using Aw.Sindri.Core.Reviews;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// The custom review action run (#5525 R3): 'POST /reviews/{owner}/{repo}/{number}/action' with a shell command and the PR's values. The shell is a fake that prints the script it was given, so the
/// goldens show the quoting; a session is refused (SND-AUTH-002), because the command is a shell script on the owner's machine.
/// </summary>
internal static class ReviewActionScenarios
{
    private const string Route = "/sindri/reviews/acme/api/7/action";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } =
        [("reviews-action", "done"), ("reviews-action", "failed"), ("reviews-action", "hostile-branch"), ("reviews-action", "invalid"), ("reviews-action", "session")];

    /// <summary>Whether <paramref name="slug"/> and <paramref name="scenario"/> belong to this class.</summary>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Starts the scenario's host with a fake shell.</summary>
    public static Task<GoldenHost> Start(string scenario, CancellationToken ct) =>
        GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, extra: services =>
            _ = services.Replace(ServiceDescriptor.Singleton<IReviewActionRunner>(new EchoShell(string.Equals(scenario, "failed", StringComparison.Ordinal)))));

    /// <summary>Runs the scenario against <paramref name="host"/> and returns the body to compare.</summary>
    public static async Task<string> Body(GoldenHost host, string scenario, CancellationToken ct)
    {
        _ = ct;
        var url = "https://github.com/acme/api/pull/7";
        return scenario switch
        {
            "invalid" => await Send(host, $$"""{"command":"  ","url":"{{url}}","head":"feat/retry","base":"main"}"""),
            "hostile-branch" => await Send(host, $$"""{"command":"git switch {head}","url":"{{url}}","head":"x'; rm -rf ~; '","base":"main"}"""),
            "session" => (await host.Http.Ask(Post(Route, $$"""{"command":"echo {number}","url":"{{url}}","head":"feat/retry","base":"main"}""", ItemScenarios.Session("demo")))).Body,
            _ => await Send(host, $$"""{"command":"gh pr checkout {number} -R {repo} # {url} {head} {base}","url":"{{url}}","head":"feat/retry","base":"main"}"""),
        };

        static async Task<string> Send(GoldenHost h, string body) => (await h.Http.Ask(Post(Route, body, ItemScenarios.Human(h)))).Body;
    }

    private sealed class EchoShell(bool fails) : IReviewActionRunner
    {
        public ValueTask<ReviewActionRun> Run(string script, TimeSpan timeout, CancellationToken cancellationToken) =>
            ValueTask.FromResult(fails ? new ReviewActionRun(ReviewActionEnd.Exited, 3, "fatal: not a git repository\n") : new ReviewActionRun(ReviewActionEnd.Exited, 0, "ran: " + script + "\n"));
    }
}
