using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.TerminalSocket;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.TerminalSocket;

/// <summary>A pane call that hits its call budget surfaces as a cancel nobody asked for; the socket answers with a close code, never a silent stop (agents spec §15.8).</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalSocketTimeoutTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;
    private static readonly TimeSpan _within = TimeSpan.FromSeconds(5);

    private static string Hello() => """{"t":"hello","v":1,"token":"good-token","cols":120,"rows":36}""";

    private static TerminalSocketSession Build(FakeTerminalPaneSource source) => new(source, t => t == "good-token", new FakeTime().Provider);

    private static SessionRef Live() => new(AgentId.From("claude-code"), SessionId.From("live"));

    [Fact]
    public async Task A_capture_that_times_out_closes_4017_instead_of_freezing_the_screen()
    {
        var source = FakeTerminalPaneSource.FromFixture();
        source.CaptureTimesOut = true;
        var channel = new FakeTerminalChannel(Hello());

        await Build(source).Run(Live(), channel, Cancel).AsTask().WaitAsync(_within, Cancel);

        Assert.Equal(4017, channel.Closed?.Code);
    }

    [Fact]
    public async Task A_send_that_times_out_closes_4017_instead_of_ending_without_a_close_frame()
    {
        var source = FakeTerminalPaneSource.FromFixture();
        source.SendTimesOut = true;
        var channel = new FakeTerminalChannel(Hello(), """{"t":"key","key":"Enter"}""");

        await Build(source).Run(Live(), channel, Cancel).AsTask().WaitAsync(_within, Cancel);

        Assert.Equal(4017, channel.Closed?.Code);
    }

    [Fact]
    public async Task A_typed_text_send_that_times_out_closes_4017()
    {
        var source = FakeTerminalPaneSource.FromFixture();
        source.SendTimesOut = true;
        var channel = new FakeTerminalChannel(Hello(), """{"t":"key","text":"ls"}""");

        await Build(source).Run(Live(), channel, Cancel).AsTask().WaitAsync(_within, Cancel);

        Assert.Equal(4017, channel.Closed?.Code);
    }

    [Fact]
    public async Task A_close_by_Sindri_waits_for_the_answer_before_it_stops_receiving()
    {
        var source = FakeTerminalPaneSource.FromFixture();
        source.CaptureTimesOut = true;
        var channel = new FakeTerminalChannel(Hello()) { AnswersClose = true };

        await Build(source).Run(Live(), channel, Cancel).AsTask().WaitAsync(_within, Cancel);

        Assert.False(channel.ReceiveCancelled);   // a cancelled receive aborts the socket: a TCP reset in place of the 4017
    }

    [Fact]
    public async Task A_close_by_Sindri_that_is_never_answered_stops_receiving()
    {
        var source = FakeTerminalPaneSource.FromFixture();
        source.CaptureTimesOut = true;
        var channel = new FakeTerminalChannel(Hello());

        await Build(source).Run(Live(), channel, Cancel).AsTask().WaitAsync(_within, Cancel);

        Assert.True(channel.ReceiveCancelled);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_close_that_a_vanished_peer_never_takes_still_lets_the_pane_go(bool capture)
    {
        var source = FakeTerminalPaneSource.FromFixture();
        (source.CaptureTimesOut, source.SendTimesOut) = (capture, !capture);
        var time = new FakeTime();
        var channel = new FakeTerminalChannel(Hello(), """{"t":"key","key":"Enter"}""") { CloseHangs = true };

        var run = new TerminalSocketSession(source, t => t == "good-token", time.Provider).Run(Live(), channel, Cancel).AsTask();
        await time.WaitForTimers(3, Cancel);   // hello, the next ping, and the close's own limit
        time.Advance(TimeSpan.FromSeconds(1.1));
        await run.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Cancel);

        Assert.Equal(1, source.Detached);
    }
}
