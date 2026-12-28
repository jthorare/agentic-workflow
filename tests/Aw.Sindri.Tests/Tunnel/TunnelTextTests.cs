using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Features.DisconnectRemoteHost;
using Aw.Sindri.Features.ListRemoteHosts;
using Aw.Sindri.Host.Commands;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>The words 'sindri remote connect|list|disconnect' print.</summary>
public sealed class TunnelTextTests
{
    [Fact, Trait("Lane", "unit")]
    public void Connecting_and_disconnected_lines_name_the_host()
    {
        Assert.Equal("connecting to box\n", TunnelText.Line(new TunnelStatus("box", TunnelPhase.Connecting, LocalPort: null, Code: null, Reason: null)));
        Assert.Equal("disconnected from box\n", TunnelText.Line(new TunnelStatus("box", TunnelPhase.Disconnected, LocalPort: null, Code: null, Reason: null)));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_starting_line_says_it_in_plain_words_and_json_leaves_the_change_out()
    {
        var starting = new TunnelStatus("box", TunnelPhase.Connecting, LocalPort: null, Code: null, Reason: null) { SindriStarting = true };

        Assert.Equal("Sindri on box is still starting. This command tries again by itself.\n", TunnelText.Line(starting));
        Assert.Equal((true, false, true), (TunnelText.Printed(starting, json: false), TunnelText.Printed(starting, json: true), TunnelText.Printed(starting with { SindriStarting = false }, json: true)));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_connected_line_names_the_local_url()
    {
        var line = TunnelText.Line(new TunnelStatus("box", TunnelPhase.Connected, LocalPort: 50001, Code: null, Reason: null));

        Assert.StartsWith("connected: box at http://127.0.0.1:50001", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Reconnecting_and_needs_you_lines_carry_the_code_and_the_reason()
    {
        var retry = TunnelText.Line(new TunnelStatus("box", TunnelPhase.Reconnecting, LocalPort: null, Code: "SND-REMOTE-013", Reason: "ssh couldn't reach box"));
        var stuck = TunnelText.Line(new TunnelStatus("box", TunnelPhase.NeedsYou, LocalPort: null, Code: "SND-REMOTE-011", Reason: "run ssh box once"));

        Assert.Equal("reconnecting to box: SND-REMOTE-013 ssh couldn't reach box\n", retry);
        Assert.Equal("needs you: SND-REMOTE-011 run ssh box once\n", stuck);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_empty_list_says_how_to_add_a_host()
    {
        var text = TunnelText.List(new ListRemoteHostsResponse([], []));

        Assert.Contains("no hosts yet", text, StringComparison.Ordinal);
        Assert.Contains("sindri remote connect <ssh host>", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_list_shows_a_row_per_host_with_phase_target_url_and_reason_and_then_the_suggestions()
    {
        var hosts = new[]
        {
            new RemoteHostView("up", TunnelPhase.Connected, "joi@up.example", 50001, Paired: true, Code: null, Reason: null),
            new RemoteHostView("stuck", TunnelPhase.NeedsYou, Target: null, LocalPort: null, Paired: false, Code: "SND-REMOTE-011", Reason: "run ssh stuck once"),
        };

        var lines = TunnelText.List(new ListRemoteHostsResponse(hosts, ["a", "b"])).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(3, lines.Length);
        Assert.StartsWith("up", lines[0], StringComparison.Ordinal);
        Assert.Contains("connected", lines[0], StringComparison.Ordinal);
        Assert.Contains("joi@up.example", lines[0], StringComparison.Ordinal);
        Assert.Contains("http://127.0.0.1:50001", lines[0], StringComparison.Ordinal);
        Assert.Contains("needs you", lines[1], StringComparison.Ordinal);
        Assert.Contains("SND-REMOTE-011 run ssh stuck once", lines[1], StringComparison.Ordinal);
        Assert.Equal("in your ssh config, not added: a, b", lines[2]);
    }

    [Fact, Trait("Lane", "unit")]
    public void Done_says_what_happened_in_each_of_the_four_cases()
    {
        Assert.Equal("disconnected from box and forgot it: the next connect pairs anew", TunnelText.Done(new DisconnectRemoteHostResponse("box", Stopped: true, Forgotten: true)));
        Assert.Equal("disconnected from box", TunnelText.Done(new DisconnectRemoteHostResponse("box", Stopped: true, Forgotten: false)));
        Assert.Equal("forgot box: the next connect pairs anew", TunnelText.Done(new DisconnectRemoteHostResponse("box", Stopped: false, Forgotten: true)));
        Assert.Equal("box was not connected", TunnelText.Done(new DisconnectRemoteHostResponse("box", Stopped: false, Forgotten: false)));
    }
}
