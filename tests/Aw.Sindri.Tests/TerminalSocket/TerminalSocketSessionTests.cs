using System.Globalization;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.TerminalSocket;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.TerminalSocket;

/// <summary>The terminal WebSocket's protocol (agents spec §15.8; A8 red), driven over a fake channel and the fixture-playing pane source.</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalSocketSessionTests
{
    private const string Token = "good-token";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string Hello(string token = Token) => $$"""{"t":"hello","v":1,"token":"{{token}}","cols":120,"rows":36}""";

    private static (TerminalSocketSession Session, FakeTerminalPaneSource Source, FakeTime Time) Build(FakeTerminalPaneSource? source = null)
    {
        var time = new FakeTime();
        var fake = source ?? FakeTerminalPaneSource.FromFixture();
        return (new TerminalSocketSession(fake, t => t == Token, time.Provider), fake, time);
    }

    [Fact]
    public async Task A_good_hello_is_answered_by_ready_then_the_first_frame()
    {
        var (session, source, _) = Build();
        var channel = new FakeTerminalChannel(Hello());

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(2, Cancel);
        channel.End();
        await run;

        using var ready = JsonDocument.Parse(channel.Sent[0]);
        Assert.Equal("ready", ready.RootElement.GetProperty("t").GetString());
        Assert.Equal(source.Host.Pane, ready.RootElement.GetProperty("host").GetProperty("pane").GetString());
        using var frame = JsonDocument.Parse(channel.Sent[1]);
        Assert.Equal("frame", frame.RootElement.GetProperty("t").GetString());
        Assert.Equal(1, frame.RootElement.GetProperty("seq").GetInt64());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task First_message_says_who_started_the_session(bool startedBySindri)
    {
        var (session, source, _) = Build();
        source.StartedBySindri = startedBySindri;
        var channel = new FakeTerminalChannel(Hello());

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(1, Cancel);
        channel.End();
        await run;

        using var ready = JsonDocument.Parse(channel.Sent[0]);
        Assert.Equal(startedBySindri, ready.RootElement.GetProperty("startedBySindri").GetBoolean());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task First_message_says_whether_a_size_message_changes_the_size(bool resizable)
    {
        var (session, source, _) = Build();
        source.Resizable = resizable;
        var channel = new FakeTerminalChannel(Hello());

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(1, Cancel);
        channel.End();
        await run;

        using var ready = JsonDocument.Parse(channel.Sent[0]);
        Assert.Equal(resizable, ready.RootElement.GetProperty("resizable").GetBoolean());
    }

    [Fact]
    public async Task A_key_or_a_paste_is_recorded_as_typed_for_the_session()
    {
        var time = new FakeTime();
        var input = new TerminalInputTimes(time.Provider);
        var session = new SessionRef(AgentId.From("claude-code"), SessionId.From("live"));
        var channel = new FakeTerminalChannel(Hello(), """{"t":"key","text":"half a line"}""");

        var run = new TerminalSocketSession(FakeTerminalPaneSource.FromFixture(), static t => t == Token, time.Provider, input: input).Run(session, channel, Cancel).AsTask();
        await channel.WaitForSent(1, Cancel);
        channel.End();
        await run;

        Assert.Equal(time.Provider.GetUtcNow(), input.At(session));
    }

    [Fact]
    public async Task A_bad_token_closes_1008_with_SND_AUTH_002()
    {
        var (session, _, _) = Build();
        var channel = new FakeTerminalChannel(Hello("wrong"));

        await session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel);

        Assert.Equal((1008, "SND-AUTH-002"), channel.Closed);
        Assert.Empty(channel.Sent);
    }

    [Fact]
    public async Task No_hello_in_3_seconds_closes_1008()
    {
        var (session, _, time) = Build();
        var channel = new FakeTerminalChannel();

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        time.Advance(TimeSpan.FromSeconds(3.1));
        await run;

        Assert.Equal(1008, channel.Closed?.Code);
    }

    [Theory]
    [InlineData("SND-AGENT-015", 4015)]
    [InlineData("SND-AGENT-016", 4016)]
    [InlineData("SND-AGENT-020", 4017)]
    public async Task A_pane_that_cannot_open_closes_4015_4016_or_4017(string code, int closeCode)
    {
        var source = FakeTerminalPaneSource.FromFixture();
        source.OpenFails = SindriErrors.All.Single(e => string.Equals(e.Code, code, StringComparison.Ordinal)).With("fake");
        var (session, _, _) = Build(source);
        var channel = new FakeTerminalChannel(Hello());

        await session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("warp")), channel, Cancel);

        Assert.Equal((closeCode, closeCode == 4017 ? code + ": fake" : code), channel.Closed);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("\u00e9")]         // 2 bytes each
    [InlineData("\u20ac")]         // 3 bytes each
    [InlineData("\ud83d\ude00")]   // 4 bytes each, two chars: the cut must not split them
    public async Task A_long_4017_detail_is_cut_to_the_123_bytes_a_close_reason_holds(string unit)
    {
        var detail = string.Concat(Enumerable.Repeat(unit, 200));
        var source = FakeTerminalPaneSource.FromFixture();
        source.OpenFails = SindriErrors.AgentPaneUnknown.With(detail);
        var (session, _, _) = Build(source);
        var channel = new FakeTerminalChannel(Hello());

        await session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("warp")), channel, Cancel);

        var reason = Assert.NotNull(channel.Closed).Reason;
        const string Head = "SND-AGENT-020: ";
        Assert.StartsWith(Head, reason, StringComparison.Ordinal);
        Assert.StartsWith(reason[Head.Length..], detail, StringComparison.Ordinal);
        Assert.InRange(System.Text.Encoding.UTF8.GetByteCount(reason), 123 - System.Text.Encoding.UTF8.GetByteCount(unit) + 1, 123);
        Assert.Equal(0, (reason.Length - Head.Length) % unit.Length);   // whole characters only
    }

    [Fact]
    public async Task An_attention_message_sets_the_capture_rate_and_an_unknown_state_is_dropped()
    {
        var (session, source, _) = Build();
        var channel = new FakeTerminalChannel(
            Hello(), """{"t":"attention","state":"visible"}""", """{"t":"attention","state":"asleep"}""", """{"t":"attention"}""", """{"t":"attention","state":"hidden"}""", """{"t":"key","key":"Enter"}""");

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(3, Cancel);   // ready, first frame, the frame the key made: the key is the last message, so the attention ones were applied
        channel.End();
        await run;

        Assert.Equal(["attention:Visible", "attention:Hidden", "key:Enter"], source.Sent);
    }

    [Fact]
    public async Task A_read_only_pane_says_so_in_ready_and_a_tmux_pane_does_not_name_it()
    {
        var (session, source, _) = Build();
        source.ReadOnly = true;
        var channel = new FakeTerminalChannel(Hello(), """{"t":"key","key":"Enter"}""", """{"t":"paste","text":"hi"}""");

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(2, Cancel);
        channel.End();
        await run;

        using var ready = JsonDocument.Parse(channel.Sent[0]);
        Assert.True(ready.RootElement.GetProperty("readOnly").GetBoolean());
        Assert.Empty(source.Sent);   // the key and the paste were refused by the pane
        Assert.DoesNotContain("readOnly", TerminalSocketText.Ready(source.Host, startedBySindri: false, resizable: false), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_message_reaches_the_pane_and_is_answered_by_a_frame_before_the_next_tick()
    {
        var (session, source, _) = Build();
        var channel = new FakeTerminalChannel(Hello(), """{"t":"key","key":"Enter"}""");

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(3, Cancel);   // ready, first frame, the frame the key made — the fake clock never ticked
        channel.End();
        await run;

        Assert.Equal(["key:Enter"], source.Sent);
    }

    [Fact]
    public async Task A_key_outside_the_list_is_dropped_with_no_echo()
    {
        var (session, source, _) = Build();
        var channel = new FakeTerminalChannel(Hello(), """{"t":"key","key":"F13"}""");

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(2, Cancel);
        channel.End();
        await run;

        Assert.Empty(source.Sent);
        Assert.Equal(2, channel.Sent.Count);
    }

    [Fact]
    public async Task Every_frame_carries_back_and_hist()
    {
        var (session, _, _) = Build();
        var channel = new FakeTerminalChannel(Hello());

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(2, Cancel);
        channel.End();
        await run;

        using var frame = JsonDocument.Parse(channel.Sent[1]);
        Assert.Equal(0, frame.RootElement.GetProperty("back").GetInt32());
        Assert.Equal(0, frame.RootElement.GetProperty("hist").GetInt32());
    }

    [Fact]
    public async Task A_scroll_message_reaches_the_pane_and_is_answered_by_a_frame_with_back()
    {
        var source = FakeTerminalPaneSource.FromFixture();
        source.History = [.. Enumerable.Range(1, 100).Select(n => $"history {n.ToString(CultureInfo.InvariantCulture)}")];
        var (session, _, _) = Build(source);
        var channel = new FakeTerminalChannel(Hello(), """{"t":"scroll","back":5}""");

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(3, Cancel);   // ready, first frame, the frame the scroll made
        channel.End();
        await run;

        Assert.Equal(["scroll:5"], source.Sent);
        using var frame = JsonDocument.Parse(channel.Sent[2]);
        Assert.Equal(5, frame.RootElement.GetProperty("back").GetInt32());
        Assert.Equal(100, frame.RootElement.GetProperty("hist").GetInt32());
        Assert.Equal(frame.RootElement.GetProperty("h").GetInt32(), frame.RootElement.GetProperty("rows").GetArrayLength());
    }

    [Fact]
    public async Task A_scroll_past_the_history_is_clamped_in_the_frame()
    {
        var source = FakeTerminalPaneSource.FromFixture();
        source.History = [.. Enumerable.Range(1, 20).Select(n => $"history {n.ToString(CultureInfo.InvariantCulture)}")];
        var (session, _, _) = Build(source);
        var channel = new FakeTerminalChannel(Hello(), """{"t":"scroll","back":999}""");

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(3, Cancel);
        channel.End();
        await run;

        using var frame = JsonDocument.Parse(channel.Sent[2]);
        Assert.Equal(20, frame.RootElement.GetProperty("back").GetInt32());
    }

    [Fact]
    public async Task A_key_after_a_scroll_sends_a_live_frame()
    {
        var source = FakeTerminalPaneSource.FromFixture();
        source.History = [.. Enumerable.Range(1, 100).Select(n => $"history {n.ToString(CultureInfo.InvariantCulture)}")];
        var (session, _, _) = Build(source);
        var channel = new FakeTerminalChannel(Hello(), """{"t":"scroll","back":5}""");

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(3, Cancel);
        await channel.Feed("""{"t":"key","key":"Enter"}""");
        await channel.WaitForSent(4, Cancel);
        channel.End();
        await run;

        using var frame = JsonDocument.Parse(channel.Sent[3]);
        Assert.Equal(0, frame.RootElement.GetProperty("back").GetInt32());
    }

    [Fact]
    public async Task A_scroll_message_without_a_whole_number_is_dropped()
    {
        var (session, source, _) = Build();
        var channel = new FakeTerminalChannel(Hello(), """{"t":"scroll"}""", """{"t":"scroll","back":"up"}""", """{"t":"scroll","back":1.5}""");

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(2, Cancel);
        channel.End();
        await run;

        Assert.Empty(source.Sent);
        Assert.Equal(2, channel.Sent.Count);
    }

    [Fact]
    public async Task A_wheel_message_reaches_the_pane_and_invalid_deltas_are_dropped()
    {
        var source = FakeTerminalPaneSource.FromFixture();
        source.History = [.. Enumerable.Range(1, 50).Select(n => $"history {n.ToString(CultureInfo.InvariantCulture)}")];
        var (session, _, _) = Build(source);
        var channel = new FakeTerminalChannel(
            Hello(),
            """{"t":"wheel"}""",
            """{"t":"wheel","delta":0}""",
            """{"t":"wheel","delta":1.5}""",
            """{"t":"wheel","delta":3,"col":12,"row":8}""");

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(3, Cancel);
        channel.End();
        await run;

        Assert.Equal(["wheel:3@12,8"], source.Sent);
        using var frame = JsonDocument.Parse(channel.Sent[2]);
        Assert.Equal(3, frame.RootElement.GetProperty("back").GetInt32());
    }

    [Fact]
    public async Task An_unknown_message_type_is_ignored_and_the_socket_stays_open()
    {
        var (session, source, _) = Build();
        var channel = new FakeTerminalChannel(Hello(), """{"t":"future-thing","x":1}""", "not json at all", """{"t":"key","key":"Enter"}""");

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(3, Cancel);   // the key after them still works
        channel.End();
        await run;

        Assert.Null(channel.Closed);
        Assert.Equal(["key:Enter"], source.Sent);
    }

    [Fact]
    public async Task A_paste_over_256_KiB_closes_1009()
    {
        var (session, _, _) = Build();
        var channel = new FakeTerminalChannel(Hello(), "{\"t\":\"paste\",\"text\":\"" + new string('a', (256 * 1024) + 1) + "\"}");

        await session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel);

        Assert.Equal(1009, channel.Closed?.Code);
    }

    [Fact]
    public async Task Closing_the_socket_detaches_and_does_not_stop_the_session()
    {
        var (session, source, _) = Build();
        var channel = new FakeTerminalChannel(Hello());

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(2, Cancel);
        channel.End();
        await run;

        Assert.Equal(1, source.Detached);
    }

    [Fact]
    public async Task No_pong_in_10_seconds_after_a_ping_closes_the_socket()
    {
        var (session, _, time) = Build();
        var channel = new FakeTerminalChannel(Hello());

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(2, Cancel);
        await time.WaitForTimers(2, Cancel);    // the hello deadline, then the ping delay: the pinger runs on its own task (#3597)
        time.Advance(TimeSpan.FromSeconds(15));
        await channel.WaitForSent(3, Cancel);   // the ping
        await time.WaitForTimers(3, Cancel);    // the pong deadline starts just after the ping is sent
        time.Advance(TimeSpan.FromSeconds(10.1));
        await run;

        _ = Assert.NotNull(channel.Closed);
        Assert.Contains("\"t\":\"ping\"", channel.Sent[^1], StringComparison.Ordinal);
    }

    // A phone that drops without closing leaves the send stuck. The view must still end, or the window keeps the phone's size.
    [Fact]
    public async Task A_peer_that_vanished_in_the_middle_of_a_send_lets_the_pane_go()
    {
        var (session, source, time) = Build();
        var channel = new FakeTerminalChannel(Hello());

        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();
        await channel.WaitForSent(2, Cancel);
        await time.WaitForTimers(2, Cancel);
        channel.Stuck = true;
        time.Advance(TimeSpan.FromSeconds(15));
        await channel.WaitForSent(3, Cancel);   // the ping, which never finishes
        await time.WaitForTimers(3, Cancel);    // its deadline
        time.Advance(TimeSpan.FromSeconds(10.1));
        await time.WaitForTimers(4, Cancel);    // the close's own limit: the stuck send still holds the channel
        time.Advance(TimeSpan.FromSeconds(1.1));
        await run.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Cancel);

        Assert.Equal(1, source.Detached);
    }
}
