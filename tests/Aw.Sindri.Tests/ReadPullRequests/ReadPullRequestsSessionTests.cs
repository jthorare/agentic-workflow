using System.Net;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ReadPullRequests;

/// <summary>POST /sindri/reviews/repos over the real host: the repo is in the profile file and in the profile in use, every other line stays, and a second click changes nothing.</summary>
public sealed class ReadPullRequestsSessionTests
{
    private const string Before = GoldenHost.ProfileYaml + "# my repos\nrepos:\n  - name: app   # the app\n    path: /work/app\n";

    [Fact, Trait("Lane", "integration")]
    public async Task A_session_adds_the_repo_and_the_rest_of_the_profile_stays()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, Before);
        await ViewScenarios.Approve(host, ct);
        var file = Path.Combine(host.Home, "profile", "profile.yaml");

        var answer = await host.Http.Ask(Post(ReadPullRequestsScenarios.Route, """{"repo":"acme/app"}""", ItemScenarios.Session("demo")));
        var again = await host.Http.Ask(Post(ReadPullRequestsScenarios.Route, """{"repo":"Acme/App"}""", ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (answer.Status, again.Status));
        Assert.Equal(Before + "context:\n  sources:\n    github:\n      repos: [acme/app]\n", await File.ReadAllTextAsync(file, ct));
        var inUse = (await host.App.Services.GetRequiredService<IApprovedProfile>().Latest(ct)).Value!;
        Assert.Equal("""["acme/app"]""", inUse.Profile.Context!.Value.GetProperty("sources").GetProperty("github").GetProperty("repos").GetRawText());
    }
}
