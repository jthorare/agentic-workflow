using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Settings;

namespace Aw.Sindri.Ui.Tests.Settings;

/// <summary>Settings' switch for the banner that says something waits (issue 3026).</summary>
[Lane(TestLane.Unit)]
public sealed class BannerSwitchTests
{
    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private BannerSwitchViewModel Switch() => new(static () => new Uri("http://127.0.0.1:7410/"), _server);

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
}
