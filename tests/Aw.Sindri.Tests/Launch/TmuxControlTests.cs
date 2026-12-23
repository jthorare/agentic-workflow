using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

[Lane(TestLane.Unit)]
public sealed class TmuxControlTests
{
    private static List<TmuxControlEvent> Read(params string[] lines)
    {
        var parser = new TmuxControlParser();
        return [.. lines.Select(l => parser.Feed(Encoding.UTF8.GetBytes(l))).OfType<TmuxControlEvent>()];
    }

    [Fact]
    public void A_reply_ends_only_at_the_line_with_its_own_time_and_number()
    {
        var reply = Assert.IsType<TmuxControlEvent.Reply>(Assert.Single(Read("%begin 10 7 1", "%end 10 6 1", "%exit", "%output %0 x", "%end 10 7 1")));

        Assert.True(reply.Ok);
        Assert.True(reply.Ours);
        Assert.Equal(["%end 10 6 1", "%exit", "%output %0 x"], reply.Lines, StringComparer.Ordinal);
    }

    [Fact]
    public void An_error_reply_is_not_ok_and_the_attach_block_is_not_ours()
    {
        var events = Read("%begin 10 1 0", "%end 10 1 0", "%begin 11 2 1", "can't find pane: %99", "%error 11 2 1");

        Assert.Equal([(true, false), (false, true)], events.Cast<TmuxControlEvent.Reply>().Select(static r => (r.Ok, r.Ours)));
    }

    [Fact]
    public void Attach_output_pause_and_exit_name_what_they_are_about_and_keep_no_bytes()
    {
        var events = Read("%session-changed $0 s", "%output %3 abc", "%extended-output %4 0 : abc", "%pause %4", "%exit");

        Assert.Equal<TmuxControlEvent>([new TmuxControlEvent.Attached("$0"), new TmuxControlEvent.Output("%3"), new TmuxControlEvent.Output("%4"), new TmuxControlEvent.Paused("%4"), new TmuxControlEvent.Exited()], events);
    }

    private static string Line(IReadOnlyList<string> args) => TmuxControlLine.From(TmuxList.Foreign, args)!.Text;

    [Fact]
    public void Typed_text_reaches_the_command_line_only_as_hex()
    {
        var line = Line(Assert.Single(TmuxControlCommand.Type("%0", "é;#{\n'\"")));

        Assert.Equal("send-keys -t %0 -H c3 a9 3b 23 7b 0a 27 22", line);
    }

    [Fact]
    public void A_long_text_is_split_and_empty_text_makes_no_call()
    {
        Assert.Equal(3, TmuxControlCommand.Type("%0", new string('a', 600)).Count);
        Assert.Empty(TmuxControlCommand.Type("%0", string.Empty));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("ls\n")]
    [InlineData("a\n\n\nb\n")]
    [InlineData("\r\n")]
    public void No_line_is_empty_or_holds_a_line_break_whatever_was_typed(string text)
    {
        var lines = TmuxControlCommand.Type("%0", text).Select(Line).ToList();

        Assert.NotEmpty(lines);
        Assert.All(lines, static line => Assert.StartsWith("send-keys -t %0 -H ", line, StringComparison.Ordinal));
        Assert.All(lines, static line => Assert.DoesNotContain('\n', line));
    }

    [Theory]
    [InlineData("kill-server")]
    [InlineData("send-keys", "-t", "%0\nkill-server", "Up")]
    [InlineData("send-keys", "-t", "%0", "-H", "0a;")]
    [InlineData("send-keys", "-t", "%0", "Up; kill-server")]
    [InlineData("refresh-client", "-A", "%0:off")]
    [InlineData("display-message", "-p", "-t", "%0", "a'\nkill-server")]
    public void A_call_the_allowlist_refuses_gets_no_line(params string[] args) => Assert.Null(TmuxControlLine.From(TmuxList.Foreign, args));

    [Fact]
    public void A_format_is_quoted_and_the_attach_call_keeps_the_window_size()
    {
        Assert.Equal("display-message -p -t %0 '#{cursor_x} #{pid}'", Line(["display-message", "-p", "-t", "%0", "#{cursor_x} #{pid}"]));
        Assert.Equal("-u -C attach-session -E -f ignore-size,pause-after=5 -t =snd-mate", Line(TmuxControlCommand.Attach("snd-mate")));
    }

    [Fact]
    public void A_reply_over_the_line_limit_is_not_ok()
    {
        var reply = Assert.IsType<TmuxControlEvent.Reply>(Assert.Single(Read(["%begin 1 1 1", .. Enumerable.Repeat("x", 4097), "%end 1 1 1"])));

        Assert.False(reply.Ok);
    }

    [Theory]
    [InlineData(PaneAttention.Focused, 0, 16)]
    [InlineData(PaneAttention.Focused, 199, 16)]
    [InlineData(PaneAttention.Focused, 200, 66)]
    [InlineData(PaneAttention.Visible, 0, 200)]
    public void Only_what_follows_a_key_is_captured_faster_than_the_poll(PaneAttention attention, int sinceKey, int floor) =>
        Assert.Equal(TimeSpan.FromMilliseconds(floor), TmuxTerminalPaneSource.Floor(attention, TimeSpan.FromMilliseconds(sinceKey)));
}
