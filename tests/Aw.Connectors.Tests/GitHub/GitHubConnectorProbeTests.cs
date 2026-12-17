using System.Net;
using Aw.Connectors.Core;
using Aw.Connectors.Core.GitHub;
using Aw.Connectors.Features;
using Aw.Connectors.Infrastructure.GitHub;
using Aw.Connectors.Testing.GitHub;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Connectors.Tests.GitHub;

/// <summary>#5325: a read GitHub rate limited is a success with RateLimitedUntil set, and it checked nothing, so the probe answers AW-CONNECTORS-009. The real client reads a scripted server.</summary>
public sealed class GitHubConnectorProbeTests : IDisposable
{
    private static readonly DateTimeOffset _now = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeGitHubServer _server = new();

    public void Dispose() => _server.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IConnector Connector(params string[] repos)
    {
        var clock = new FakeTimeProvider(_now);
        var reader = new GitHubClient(new HttpClient(_server), new GitHubClientSettings(), new PublicResolver(), clock);
        var provider = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddSingleton<IGitHubReader>(reader).AddConnectorsFeatures().BuildServiceProvider();
        var settings = GitHubSettings.Create(repos, token: null, host: null, allowPrivateHost: false, commentCap: null).Value;
        return provider.GetRequiredService<IGitHubConnectorFactory>().Create(settings, reader, TimeSpan.FromDays(30));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_probe_that_meets_the_rate_limit_says_so_and_names_the_repo_and_when_it_lifts()
    {
        _ = _server.ScriptRateLimit(_now.AddMinutes(30));

        var result = await Connector("acme/widgets", "acme/gadgets").Probe(Ct);

        Assert.True(result.IsError, "the probe answered success for a rate-limited read");
        Assert.Equal(ConnectorsErrors.RateLimited.Code, result.Error.Code);
        Assert.Contains("acme/widgets", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("12:30 UTC", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_probe_that_is_not_rate_limited_succeeds_with_one_read_of_the_first_repo()
    {
        var result = await Connector("acme/widgets", "acme/gadgets").Probe(Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal("/repos/acme/widgets/issues", Assert.Single(_server.Requests).Uri.AbsolutePath);
    }

    private sealed class PublicResolver : IHostResolver
    {
        public ValueTask<IReadOnlyList<IPAddress>> Resolve(string host, CancellationToken cancellationToken)
            => ValueTask.FromResult<IReadOnlyList<IPAddress>>([IPAddress.Parse("140.82.112.5")]);
    }
}
