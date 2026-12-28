using System.Globalization;
using Aw.Context.Core.Linear;
using Aw.Context.Infrastructure.Linear;
using Aw.Context.Testing.Linear;
using Aw.Kernel;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Linear;

/// <summary>The lists of 50 teams take 7 pages: each page has its own deadline, and the read as a whole still ends.</summary>
[Trait("Lane", "integration")]
public sealed class LinearLookupsDeadlineTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pages_that_are_each_in_time_succeed_though_together_they_take_longer_than_one_deadline()
    {
        var read = await ReadFiftyTeams(eachPageTakes: TimeSpan.FromSeconds(3));

        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : null);
        Assert.Equal(50, read.Value.Count);
    }

    [Fact]
    public async Task Pages_that_together_take_too_long_end_the_read()
    {
        var read = await ReadFiftyTeams(eachPageTakes: TimeSpan.FromSeconds(14));

        Assert.True(read.IsError);
        Assert.Equal("SND-CONTEXT-010", read.Error.Code);
    }

    // why: the pages take their time on the fake clock the reader reads, so no test waits
    private static async Task<Result<IReadOnlyList<LinearTeamLookups>>> ReadFiftyTeams(TimeSpan eachPageTakes)
    {
        await using var linear = await FakeLinear.Start(static seed =>
        {
            foreach (var n in Enumerable.Range(1, 50))
            {
                _ = seed.Team(string.Create(CultureInfo.InvariantCulture, $"T{n:00}"));
            }
        });
        var clock = new FakeTimeProvider(LinearSourceHarness.Now);
        using var http = new HttpClient(new SlowPages(clock, eachPageTakes));
        var sources = new LinearSources(new LinearSourceParts(http, _ => linear.Token, clock, new CapturingLogger<LinearClient>()) { CallDeadline = TimeSpan.FromSeconds(15) });
        var settings = LinearSettings.Create(linear.Url.ToString(), LinearSourceHarness.Pointer, []).Value;

        return await sources.CreateLookupsReader(settings).Read(Ct);
    }

    private sealed class SlowPages(FakeTimeProvider clock, TimeSpan each) : DelegatingHandler(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false })
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            clock.Advance(each);
            return response;
        }
    }
}
