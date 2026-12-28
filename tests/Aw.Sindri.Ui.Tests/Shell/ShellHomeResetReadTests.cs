using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>A reset time and its words change with no event, so a ping reads the rows again, and only while they are behind and shown (issue 5962).</summary>
[Lane(TestLane.Unit)]
public sealed class ShellHomeResetReadTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog") };
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static RouteAnswer Limited(string lanes, string? resetsAt)
    {
        var reset = resetsAt is null ? string.Empty : ",\"resetsAt\":\"" + resetsAt + "\"";
        return new(
            HttpStatusCode.OK,
            $$$"""
            {"asOf":{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false},"counts":{"needsYou":1,"moving":0,"snoozed":0,"done":0},
            "moving":[],"cursor":null,"degraded":[],"sources":[{"name":"home-lanes","lastGoodRead":null,"state":"{{{lanes}}}"}],
            "needsYou":[{"id":"lane:limited:api","version":1,"kind":"agent-limited","group":"needs-you","title":"api: stopped at its weekly limit","facts":[],"waitsOn":"you",
            "since":"2026-10-11T11:00:00Z","rank":{"blocks":0,"weight":1,"sinceRank":1,"position":1},"blocksList":[],"links":[],"state":"open","snoozeUntil":null,"doneAt":null,
            "actions":["open-session"],"source":{"name":"home-lanes","readAt":"2026-10-11T11:00:00Z","connection":null}{{{reset}}}}]}
            """);
    }

    private async Task<ShellViewModel> Connected()
    {
        await new Preferences(_store).Update(static p => p with { HomeLayout = UiPreferences.HomeRows });
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(_store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Eventually(() => shell.State == ShellState.Normal && shell.HomeRows.Groups.SelectMany(static g => g.Rows).Any(), "the first read");
        return shell;
    }

    private static string? Line(ShellViewModel shell) => shell.HomeRows.Groups.SelectMany(static g => g.Rows).Single().SubLine;

    private static bool Says(ShellViewModel shell, string start) => Line(shell)?.StartsWith(start, StringComparison.Ordinal) == true;

    private static async Task Eventually(Func<bool> condition, string what)
    {
        for (var i = 0; i < 2000 && !condition(); i++)
        {
            await Task.Delay(1, Token);
        }

        Assert.True(condition(), what);
    }

    // why: a ping is counted before its beat reads, so the second one says that the first beat ran
    private async Task TwoPings()
    {
        for (var beat = 0; beat < 2; beat++)
        {
            var pings = _server.PingCalls;
            _clock.Advance(HealthViewModel.PingEvery);
            await Eventually(() => _server.PingCalls > pings, "a ping");
        }
    }

    [Fact]
    public Task A_missing_reset_time_is_read_until_the_lanes_were_read() => UiThread.Run(async () =>
    {
        _server.HomeFirstPage = Limited("unavailable", resetsAt: null);
        var shell = await Connected();
        _server.HomeFirstPage = Limited("ok", "2026-10-11T18:00:00Z");

        _clock.Advance(HealthViewModel.PingEvery);

        await Eventually(() => Says(shell, "Resets today at "), "the reset time");
    }, Token);

    [Theory]
    [InlineData("ok")]
    [InlineData("not-set-up")]
    public Task With_the_lanes_read_and_no_reset_time_a_ping_reads_no_rows(string lanes) => UiThread.Run(async () =>
    {
        _server.HomeFirstPage = Limited(lanes, resetsAt: null);
        _ = await Connected();
        var reads = _server.HomeReads.Count;

        await TwoPings();

        Assert.Equal(reads, _server.HomeReads.Count);
    }, Token);

    [Fact]
    public Task A_passed_reset_is_read_once() => UiThread.Run(async () =>
    {
        _server.HomeFirstPage = Limited("ok", "2026-10-11T12:00:05Z");
        var shell = await Connected();
        _clock.Advance(HealthViewModel.PingEvery);
        await Eventually(() => Says(shell, "Reset at "), "the passed reset");
        var reads = _server.HomeReads.Count;

        await TwoPings();

        Assert.Equal(reads, _server.HomeReads.Count);
    }, Token);

    [Fact]
    public Task Nothing_is_read_while_Home_is_not_shown_and_it_is_read_when_opened() => UiThread.Run(async () =>
    {
        _server.HomeFirstPage = Limited("ok", "2026-10-11T12:00:05Z");
        var shell = await Connected();
        shell.GoTo(PageId.System);
        var reads = _server.HomeReads.Count;

        await TwoPings();
        Assert.Equal(reads, _server.HomeReads.Count);
        shell.GoTo(PageId.Home);

        await Eventually(() => Says(shell, "Reset at "), "the read on opening Home");
    }, Token);
}
