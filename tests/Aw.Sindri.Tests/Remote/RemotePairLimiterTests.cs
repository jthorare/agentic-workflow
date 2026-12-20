using Aw.Kernel.Testing;
using Aw.Sindri.Host.Remote;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Remote;

/// <summary>The pairing rate limit (REQ-13): 10 attempts a minute for the whole port, since every caller arrives from 127.0.0.1 through a tunnel.</summary>
[Lane(TestLane.Unit)]
public sealed class RemotePairLimiterTests
{
    [Fact]
    public void Ten_attempts_pass_the_eleventh_waits_and_the_minute_frees_them()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var limiter = new RemotePairLimiter(clock);

        var first = Enumerable.Range(0, RemotePairLimiter.PerMinute).Select(_ => limiter.Take()).ToArray();
        clock.Advance(TimeSpan.FromSeconds(20));
        var eleventh = limiter.Take();
        clock.Advance(TimeSpan.FromSeconds(41));
        var afterTheMinute = limiter.Take();

        Assert.All(first, static wait => Assert.Null(wait));
        Assert.Equal(TimeSpan.FromSeconds(40), eleventh);
        Assert.Null(afterTheMinute);
    }

    [Fact]
    public void A_right_code_gives_its_place_back_and_never_more_than_it_took()
    {
        var limiter = new RemotePairLimiter(new FakeTimeProvider(KnownInstants.Epoch));
        limiter.GiveBack();
        for (var attempt = 0; attempt < RemotePairLimiter.PerMinute; attempt++)
        {
            Assert.Null(limiter.Take());
        }

        Assert.True(limiter.Take().HasValue);
        limiter.GiveBack();

        Assert.Null(limiter.Take());
        Assert.True(limiter.Take().HasValue);
    }
}
