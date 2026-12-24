using System.Net;
using Aw.Kernel.Testing;
using Microsoft.Extensions.Time.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Settings;

namespace Aw.Sindri.Ui.Tests.Settings;

/// <summary>Settings' switch for the banner that says something waits (issue 3026).</summary>
[Lane(TestLane.Unit)]
public sealed class BannerSwitchTests
{
    private readonly FakeSindriApi _server = new();

    private readonly FakeTimeProvider _clock = new(DateTimeOffset.Parse("2026-01-02T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private BannerSwitchViewModel Switch() => new(static () => new Uri("http://127.0.0.1:7410/"), _server, _clock);

    [Fact]
    public async Task An_older_Sindri_draws_no_row()
    {
        var row = Switch();

        await row.Refresh(Token);

        Assert.False(row.IsAvailable);
    }

    [Fact]
    public async Task Turning_it_off_writes_the_setting()
    {
        _server.BannersAnswer = new(HttpStatusCode.OK, """{"banners":true}""");
        var row = Switch();
        await row.Refresh(Token);

        await row.Change(on: false, Token);

        Assert.Equal((true, false, false), (row.IsAvailable, row.IsOn, Assert.Single(_server.BannerWrites)));
    }

    [Fact]
    public async Task A_write_that_fails_puts_the_switch_back_and_says_why()
    {
        _server.BannersAnswer = new(HttpStatusCode.OK, """{"banners":true}""");
        _server.BannersWriteAnswer = new(HttpStatusCode.InternalServerError, string.Empty);
        var row = Switch();
        await row.Refresh(Token);

        await row.Change(on: false, Token);

        Assert.True(row.IsOn);
        Assert.True(row.HasError);
    }

    [Fact]
    public async Task While_the_page_is_shown_a_Sindri_that_answers_late_draws_the_row()
    {
        var row = Switch();
        await row.Refresh(Token);   // nothing answers yet
        var shown = true;
        var watch = row.Watch(() => shown, Token);

        _server.BannersAnswer = new(HttpStatusCode.OK, """{"banners":false}""");
        for (var i = 0; i < 200 && !row.IsAvailable; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(5, Token);
        }

        Assert.Equal((true, false), (row.IsAvailable, row.IsOn));
        shown = false;
        for (var i = 0; i < 200 && !watch.IsCompleted; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(5));   // one advance can come before the next delay is set
            await Task.Delay(5, Token);
        }

        await watch.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);
    }
}
