using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A pane's own tmux paste buffer (boards spec PR 4): 'sindri-paste-&lt;hash&gt;', one name per socket, session and pane, and the only buffer shape the allowlist takes.</summary>
[Lane(TestLane.Unit)]
public sealed class TmuxPasteBufferTests
{
    private static TerminalTarget Pane(string session, string pane, string socket = "sindri") => new(socket, SocketIsPath: false, session, pane, Foreign: false);

    [Fact]
    public void Two_panes_of_one_server_never_share_a_buffer()
    {
        var a = TmuxPasteBuffer.Name(Pane("sindri-abcd1234", "%1"));
        var b = TmuxPasteBuffer.Name(Pane("sindri-abcd1234", "%2"));
        var c = TmuxPasteBuffer.Name(Pane("sindri-abcd5678", "%1"));

        Assert.Equal(3, new[] { a, b, c }.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void One_pane_keeps_its_name_and_another_socket_gets_another()
    {
        Assert.Equal(TmuxPasteBuffer.Name(Pane("main", "%3")), TmuxPasteBuffer.Name(Pane("main", "%3")));
        Assert.NotEqual(TmuxPasteBuffer.Name(Pane("main", "%3")), TmuxPasteBuffer.Name(Pane("main", "%3", socket: "team")), StringComparer.Ordinal);
    }

    [Fact]
    public void The_name_is_the_prefix_and_12_lower_case_hex_digits_and_passes_both_allowlists()
    {
        var name = TmuxPasteBuffer.Name(Pane("sindri-abcd1234", "%1"));

        Assert.Matches("^sindri-paste-[0-9a-f]{12}$", name);
        Assert.True(TmuxPasteBuffer.IsName(name));
        foreach (var list in new[] { TmuxList.Foreign, TmuxList.Launch })
        {
            Assert.True(TmuxAllowlist.Check(list, ["load-buffer", "-b", name, "-"]).IsSuccess);
            Assert.True(TmuxAllowlist.Check(list, ["paste-buffer", "-p", "-d", "-b", name, "-t", "%1"]).IsSuccess);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sindri-paste")]
    [InlineData("sindri-paste-")]
    [InlineData("sindri-paste-0123456789AB")]
    [InlineData("sindri-paste-0123456789abc")]
    [InlineData("sindri-paste-0123456789ab\n")]
    [InlineData("other-0123456789ab")]
    public void Any_other_name_is_not_a_pane_buffer(string? name) =>
        Assert.False(TmuxPasteBuffer.IsName(name));
}
