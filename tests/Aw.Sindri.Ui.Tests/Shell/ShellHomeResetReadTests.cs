using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>A reset time and its words change with no event, so rows with a limited one are read again at each ping (issue 5962).</summary>
[Lane(TestLane.Unit)]
public sealed class ShellHomeResetReadTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog") };
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static RouteAnswer Limited(string more) => new(
        HttpStatusCode.OK,
        """{"asOf":{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false},"counts":{"needsYou":1,"moving":0,"snoozed":0,"done":0},"moving":[],"cursor":null,"degraded":[],"sources":[],"needsYou":[{"id":"lane:limited:api","version":1,"kind":"agent-limited","group":"needs-you","title":"api: stopped at its weekly limit","facts":[],"waitsOn":"you","since":"2026-10-11T11:00:00Z","rank":{"blocks":0,"weight":1,"sinceRank":1,"position":1},"blocksList":[],"links":[],"state":"open","snoozeUntil":null,"doneAt":null,"actions":["open-session"],"source":{"name":"home-lanes","readAt":"2026-10-11T11:00:00Z","connection":null}""" + more + "}]}");

    private async Task<ShellViewModel> Connected()
    {
        await new Preferences(_store).Update(static p => p with { HomeLayout = UiPreferences.HomeRows });
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(_store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal && shell.HomeRows.Groups.Count > 0, Token);
        return shell;
    }

    private static string? Line(ShellViewModel shell) => shell.HomeRows.Groups.SelectMany(static g => g.Rows).Single().SubLine;

    [Fact]
    public Task A_reset_time_known_after_the_first_read_shows_at_the_next_ping_and_passes_there_too() => UiThread.Run(async () =>
    {
        _server.HomeFirstPage = Limited(string.Empty);
        var shell = await Connected();
        Assert.Null(Line(shell));

        _server.HomeFirstPage = Limited(",\"resetsAt\":\"2026-10-11T12:00:15Z\"");
        _clock.Advance(HealthViewModel.PingEvery);
        await ShellWait.Until(shell, () => Line(shell) is not null, Token);
        Assert.StartsWith("Resets today at ", Line(shell), StringComparison.Ordinal);

        _clock.Advance(HealthViewModel.PingEvery);
        await ShellWait.Until(shell, () => Line(shell)?.StartsWith("Reset at ", StringComparison.Ordinal) == true, Token);
    }, Token);

    [Fact]
    public Task With_no_limited_row_a_ping_reads_no_rows() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        var reads = _server.HomeReads.Count;
        var pings = _server.PingCalls;

        _clock.Advance(HealthViewModel.PingEvery);
        await ShellWait.Until(shell, () => _server.PingCalls > pings, Token);

        Assert.Equal(reads, _server.HomeReads.Count);
    }, Token);
}
