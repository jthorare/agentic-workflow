using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Infrastructure.Connections;

namespace Aw.Sindri.Tests.Messages;

/// <summary>
/// M1d (messages spec §5.1): the connection test's probe on a slack.com URL reads Slack's 'ok', because Slack answers 200 with 'ok:false' for a revoked token;
/// so 'sindri connection test slack:messages' shows red for it. Any other host is judged by its HTTP status alone, as before.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class SlackProbeTests
{
    private const string AuthTest = "https://slack.com/api/auth.test";

    private static readonly TokenSet _token = new(string.Concat("xo", "xp-", "1234567890-", "A0B1C2D3E4"), RefreshToken: null, ExpiresAt: null);   // why: split so no token-shaped literal sits in the source

    [Fact]
    public async Task Connection_test_of_a_revoked_slack_token_is_red()
    {
        var probed = await Probe(AuthTest, "{\"ok\":false,\"error\":\"token_revoked\"}");

        Assert.Equal("SND-CONN-002", probed.Error.Code);
        Assert.Contains("token_revoked", probed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Connection_test_of_a_good_slack_token_is_green() =>
        Assert.True((await Probe(AuthTest, "{\"ok\":true,\"team_id\":\"T0HARBOR\",\"user_id\":\"U0JOI\"}")).IsSuccess);

    [Theory]
    [InlineData("{\"ok\":false,\"error\":\"team_access_not_granted\"}", "SND-CONN-005")]
    [InlineData("{\"ok\":false,\"error\":\"<b>made up</b>\"}", "SND-CONN-005")]
    [InlineData("not json", "SND-CONN-012")]
    public async Task Any_other_slack_answer_fails_the_test(string body, string code) =>
        Assert.Equal(code, (await Probe(AuthTest, body)).Error.Code);

    [Fact]
    public async Task A_made_up_slug_never_reaches_the_reason()
    {
        var probed = await Probe(AuthTest, "{\"ok\":false,\"error\":\"<b>made up</b>\"}");

        Assert.Contains("ok:false (unknown)", probed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Another_host_is_still_judged_by_its_status_alone() =>
        Assert.True((await Probe("https://api.linear.app/graphql", "{\"ok\":false}")).IsSuccess);

    private static async Task<Result<Unit>> Probe(string url, string body)
    {
        using var slack = new SlackStubHandler(_ => SlackStubHandler.Json(body));
        using var http = new HttpClient(slack);
        return await new HttpConnectionProbe(http).Probe(url, _token, TestContext.Current.CancellationToken);
    }
}
