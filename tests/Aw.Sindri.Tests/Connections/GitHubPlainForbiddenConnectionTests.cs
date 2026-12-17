using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Infrastructure.Connections;

namespace Aw.Sindri.Tests.Connections;

/// <summary>#5150's guard: a plain 403 still asks for a new sign-in or key, and GitHub's shapes change nothing for another service.</summary>
[Lane(TestLane.Unit)]
public sealed class GitHubPlainForbiddenConnectionTests
{
    private const string Key = "pasted-key-0001";
    private const string PlainBody = """{"message":"Resource not accessible by personal access token"}""";
    private const string HalfCharacterBody = """{"message":"\ud800"}""";   // valid JSON whose text can't be read

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ConnectionPreset Preset(string id) => new EmbeddedConnectionPresets().Find(id) ?? throw new InvalidOperationException(id);

    [Theory]
    [InlineData(PlainBody)]
    [InlineData(HalfCharacterBody)]
    public async Task The_poller_reads_a_plain_403_as_a_new_sign_in(string body)
    {
        using var handler = new GitHubForbiddenHandler(body);

        var polled = await GitHubForbiddenPollTests.Poll(handler);

        Assert.True(polled.IsError);
        Assert.Equal("SND-CONN-002", polled.Error.Code);
    }

    [Theory]
    [InlineData(PlainBody)]
    [InlineData(HalfCharacterBody)]
    public async Task The_key_check_reads_a_plain_403_as_a_refused_key(string body)
    {
        using var handler = new GitHubForbiddenHandler(body);
        using var http = new HttpClient(handler);

        var checkedKey = await new HttpKeyCheck(http).Check(Preset("github"), Key, Ct);

        Assert.Equal("SND-CONN-018", checkedKey.Error.Code);
    }

    [Theory]
    [InlineData(PlainBody)]
    [InlineData(HalfCharacterBody)]
    public async Task The_probe_reads_a_plain_403_as_a_new_sign_in(string body)
    {
        using var handler = new GitHubForbiddenHandler(body);
        using var http = new HttpClient(handler);

        var probed = await new HttpConnectionProbe(http).Probe("https://api.github.com/user", new TokenSet(Key, RefreshToken: null, ExpiresAt: null), Ct);

        Assert.Equal("SND-CONN-002", probed.Error.Code);
    }

    [Theory]
    [InlineData("slack")]
    [InlineData("linear")]
    public async Task The_key_check_of_another_service_is_unchanged_by_githubs_secondary_limit_words(string preset)
    {
        using var handler = new GitHubForbiddenHandler(GitHubForbiddenHandler.SecondaryLimitBody);
        using var http = new HttpClient(handler);

        var checkedKey = await new HttpKeyCheck(http).Check(Preset(preset), Key, Ct);

        Assert.Equal("SND-CONN-018", checkedKey.Error.Code);
    }

    [Fact]
    public async Task The_probe_of_another_host_is_unchanged_by_githubs_secondary_limit_words()
    {
        using var handler = new GitHubForbiddenHandler(GitHubForbiddenHandler.SecondaryLimitBody);
        using var http = new HttpClient(handler);

        var probed = await new HttpConnectionProbe(http).Probe("https://slack.com/api/auth.test", new TokenSet(Key, RefreshToken: null, ExpiresAt: null), Ct);

        Assert.Equal("SND-CONN-002", probed.Error.Code);
    }
}
