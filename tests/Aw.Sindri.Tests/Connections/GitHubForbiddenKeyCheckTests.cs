using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Infrastructure.Connections;

namespace Aw.Sindri.Tests.Connections;

/// <summary>#5150: the pasted-key check and the connection probe on GitHub's 403s that a new key or sign-in can't fix. SSO is SND-CONN-021; a secondary rate limit named only in the body is a rate limit (SND-CONN-020 for the key check, SND-CONN-014 for the probe).</summary>
[Lane(TestLane.Unit)]
public sealed class GitHubForbiddenKeyCheckTests
{
    private const string Key = "pasted-key-0001";
    private const string GitHubUser = "https://api.github.com/user";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ConnectionPreset GitHub => new EmbeddedConnectionPresets().Find("github") ?? throw new InvalidOperationException("github");

    [Fact]
    public async Task The_key_check_reads_a_403_with_the_sso_header_as_SND_CONN_021()
    {
        using var handler = new GitHubForbiddenHandler("{}", GitHubForbiddenHandler.SsoHeader);
        using var http = new HttpClient(handler);

        var checkedKey = await new HttpKeyCheck(http).Check(GitHub, Key, Ct);

        Assert.True(checkedKey.IsError);
        Assert.Equal("SND-CONN-021", checkedKey.Error.Code);
        Assert.Contains("SSO", checkedKey.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GitHubForbiddenHandler.SsoRequest, checkedKey.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Key, checkedKey.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_key_check_reads_a_body_only_secondary_rate_limit_as_SND_CONN_020()
    {
        using var handler = new GitHubForbiddenHandler(GitHubForbiddenHandler.SecondaryLimitBody);
        using var http = new HttpClient(handler);

        var checkedKey = await new HttpKeyCheck(http).Check(GitHub, Key, Ct);

        Assert.True(checkedKey.IsError);
        Assert.Equal("SND-CONN-020", checkedKey.Error.Code);
    }

    [Fact]
    public async Task The_probe_reads_a_403_with_the_sso_header_as_SND_CONN_021()
    {
        using var handler = new GitHubForbiddenHandler("{}", GitHubForbiddenHandler.SsoHeader);
        using var http = new HttpClient(handler);

        var probed = await new HttpConnectionProbe(http).Probe(GitHubUser, new TokenSet(Key, RefreshToken: null, ExpiresAt: null), Ct);

        Assert.True(probed.IsError);
        Assert.Equal("SND-CONN-021", probed.Error.Code);
        Assert.DoesNotContain(GitHubForbiddenHandler.SsoRequest, probed.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Key, probed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_probe_reads_a_body_only_secondary_rate_limit_as_SND_CONN_014()
    {
        using var handler = new GitHubForbiddenHandler(GitHubForbiddenHandler.SecondaryLimitBody);
        using var http = new HttpClient(handler);

        var probed = await new HttpConnectionProbe(http).Probe(GitHubUser, new TokenSet(Key, RefreshToken: null, ExpiresAt: null), Ct);

        Assert.True(probed.IsError);
        Assert.Equal("SND-CONN-014", probed.Error.Code);
    }
}
