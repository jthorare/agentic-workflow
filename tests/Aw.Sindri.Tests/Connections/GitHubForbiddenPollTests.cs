using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Infrastructure.Connections.Polling;
using Aw.Sindri.Testing.Connections;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Connections;

/// <summary>#5150: the GitHub poller's 403s that a new sign-in can't fix. An SSO 403 is its own error (SND-CONN-021), and a secondary rate limit named only in the body waits a minute; neither is SND-CONN-002.</summary>
[Lane(TestLane.Unit)]
public sealed class GitHubForbiddenPollTests
{
    private const string Before = "2026-11-08T10:00:00Z";

    internal static async Task<Result<PollResult>> Poll(HttpMessageHandler handler)
    {
        using var http = new HttpClient(handler, disposeHandler: false);
        var secrets = new FakeConnectionSecrets();
        var name = ConnectionSamples.Name("github", "work");
        _ = secrets.Store(name, new TokenSet(PollerHarness.Token, RefreshToken: null, ExpiresAt: null));
        var connection = ConnectionSamples.Oauth(name) with { Config = new Dictionary<string, string>(StringComparer.Ordinal) { ["repo"] = "acme/app" } };
        var poller = new GitHubEventPoller(http, secrets, new FakeTimeProvider(KnownInstants.Epoch), PollLimits.DefaultPageCap);
        return await poller.Poll(connection, EventKind.GitHubPrMerged, Before, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_403_with_the_sso_header_is_SND_CONN_021_and_not_a_new_sign_in()
    {
        using var handler = new GitHubForbiddenHandler("""{"message":"Resource protected by organization SAML enforcement."}""", GitHubForbiddenHandler.SsoHeader);

        var polled = await Poll(handler);

        Assert.True(polled.IsError);
        Assert.Equal("SND-CONN-021", polled.Error.Code);
        Assert.Contains("SSO", polled.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GitHubForbiddenHandler.SsoRequest, polled.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(PollerHarness.Token, polled.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_403_whose_body_alone_names_a_secondary_rate_limit_is_rate_limited_for_a_minute()
    {
        using var handler = new GitHubForbiddenHandler(GitHubForbiddenHandler.SecondaryLimitBody);

        var polled = await Poll(handler);

        Assert.Null(polled.IsError ? polled.Error.Code : null);
        Assert.True(polled.Value.RateLimited);
        Assert.Equal(TimeSpan.FromSeconds(60), polled.Value.RetryAfter);
        Assert.Equal(Before, polled.Value.NextCursor);
    }

    [Fact]
    public async Task A_body_only_secondary_rate_limit_waits_a_minute_and_not_until_the_hourly_reset()
    {
        var reset = KnownInstants.Epoch.AddMinutes(50).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        using var handler = new GitHubForbiddenHandler(GitHubForbiddenHandler.SecondaryLimitBody, ("x-ratelimit-remaining", "4000"), ("x-ratelimit-reset", reset));

        var polled = await Poll(handler);

        Assert.Null(polled.IsError ? polled.Error.Code : null);
        Assert.True(polled.Value.RateLimited);
        Assert.Equal(TimeSpan.FromSeconds(60), polled.Value.RetryAfter);
    }
}
