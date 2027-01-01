using System.Net;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ReviewLogin;

/// <summary>POST /sindri/reviews/login refuses sessions (OwnerCaller.IsPerson) and allows the owner to save the login into the live profile.</summary>
public sealed class ReviewLoginSessionTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task A_session_post_is_refused_and_an_owner_post_saves_the_login()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        var file = Path.Combine(host.Home, "profile", "profile.yaml");
        var before = await File.ReadAllTextAsync(file, ct);
        var inUseBefore = (await host.App.Services.GetRequiredService<IApprovedProfile>().Latest(ct)).Value!.Hash;

        var refused = await host.Http.Ask(Post("/sindri/reviews/login", """{"login":"joi-example"}""", ItemScenarios.Session("demo")));
        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Equal("SND-AUTH-002", refused.Code);
        Assert.Equal(before, await File.ReadAllTextAsync(file, ct), StringComparer.Ordinal);

        var answer = await host.Http.Ask(Post("/sindri/reviews/login", """{"login":"joi-example"}""", Human(host.Token.Value)));

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        var after = await File.ReadAllTextAsync(file, ct);
        Assert.NotEqual(before, after, StringComparer.Ordinal);
        Assert.Contains("joi-example", after, StringComparison.Ordinal);
        Assert.NotEqual(inUseBefore, (await host.App.Services.GetRequiredService<IApprovedProfile>().Latest(ct)).Value!.Hash);
    }
}
