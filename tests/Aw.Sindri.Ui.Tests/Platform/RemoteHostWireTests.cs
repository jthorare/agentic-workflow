using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Platform;

/// <summary>What 'sindri remote connect --json' and 'sindri remote list --json' print, as the app reads it: a pure function, so a stray line never throws.</summary>
[Lane(TestLane.Unit)]
public sealed class RemoteHostWireTests
{
    [Fact]
    public void A_connected_line_reads_as_a_row_with_its_port()
    {
        var row = RemoteHostWire.ParseStatusLine("""{"host":"box","phase":"connected","localPort":50001,"code":null,"reason":null}""");

        Assert.NotNull(row);
        Assert.Equal(("box", RemoteHostPhase.Connected, 50001, null, null), (row.Host, row.Phase, row.LocalPort, row.Code, row.Reason));
    }

    [Theory]
    [InlineData("disconnected", RemoteHostPhase.Disconnected)]
    [InlineData("connecting", RemoteHostPhase.Connecting)]
    [InlineData("connected", RemoteHostPhase.Connected)]
    [InlineData("reconnecting", RemoteHostPhase.Reconnecting)]
    [InlineData("needsYou", RemoteHostPhase.NeedsYou)]
    public void Every_phase_the_keeper_prints_has_a_state(string word, RemoteHostPhase phase) =>
        Assert.Equal(phase, RemoteHostWire.ParseStatusLine($$"""{"host":"box","phase":"{{word}}"}""")?.Phase);

    [Fact]
    public void A_needs_you_line_keeps_its_code_and_reason_as_printed()
    {
        var row = RemoteHostWire.ParseStatusLine("""{"host":"box","phase":"needsYou","localPort":null,"code":"SND-REMOTE-011","reason":"Host key unknown. Fix: run `ssh box` once."}""");

        Assert.Equal(("SND-REMOTE-011", "Host key unknown. Fix: run `ssh box` once."), (row?.Code, row?.Reason));
    }

    [Fact]
    public void Members_the_app_doesnt_know_are_ignored()
    {
        var row = RemoteHostWire.ParseStatusLine("""{"host":"box","phase":"connecting","later":{"a":1},"localPort":null}""");

        Assert.Equal(("box", RemoteHostPhase.Connecting), (row?.Host, row?.Phase));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json at all")]
    [InlineData("[1,2]")]
    [InlineData("null")]
    [InlineData("""{"phase":"connected"}""")]
    [InlineData("""{"host":"box","phase":"flying"}""")]
    [InlineData("""{"host":"box"}""")]
    [InlineData("""{"host":"","phase":"connected"}""")]
    public void A_line_that_is_not_a_state_line_reads_as_null(string line) => Assert.Null(RemoteHostWire.ParseStatusLine(line));

    [Fact]
    public void A_null_line_reads_as_null() => Assert.Null(RemoteHostWire.ParseStatusLine(null));

    [Fact]
    public void The_list_reads_hosts_and_suggestions_and_ignores_extra_members()
    {
        var list = RemoteHostWire.ParseList("""
            {"hosts":[{"host":"box","phase":"connected","target":"me@10.0.0.2","localPort":50001,"paired":true,"code":null,"reason":null,"more":1},
                      {"host":"lab","phase":"needsYou","target":null,"localPort":null,"paired":false,"code":"SND-REMOTE-011","reason":"run ssh lab"},
                      {"host":"","phase":"connected"},{"host":"odd","phase":"flying"}],
             "suggestions":["work","","home"],"x":true}
            """);

        Assert.NotNull(list);
        Assert.Equal(["box", "lab"], list.Hosts.Select(h => h.Host));
        Assert.Equal(("me@10.0.0.2", true, 50001), (list.Hosts[0].Target, list.Hosts[0].Paired, list.Hosts[0].LocalPort));
        Assert.Equal((RemoteHostPhase.NeedsYou, "run ssh lab"), (list.Hosts[1].Phase, list.Hosts[1].Reason));
        Assert.Equal(["work", "home"], list.Suggestions);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nope")]
    [InlineData("[]")]
    public void Output_that_is_not_a_list_reads_as_null(string output) => Assert.Null(RemoteHostWire.ParseList(output));

    [Fact]
    public void An_empty_list_reads_as_an_empty_list() => Assert.Empty(Assert.NotNull(RemoteHostWire.ParseList("""{"hosts":[],"suggestions":[]}""")).Hosts);

    [Theory]
    [InlineData("box", true)]
    [InlineData("me@10.0.0.2", true)]
    [InlineData("work_lab-2.example.com", true)]
    [InlineData("-oProxyCommand=x", false)]
    [InlineData(".hidden", false)]
    [InlineData("@box", false)]
    [InlineData("a b", false)]
    [InlineData("a/b", false)]
    [InlineData("..", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_a_name_the_cli_accepts_names_a_host(string? name, bool valid) => Assert.Equal(valid, RemoteHostName.IsValid(name));

    [Fact]
    public void The_selection_trims_a_host_and_raises_Changed_only_when_it_changes()
    {
        var selection = new CurrentHostSelection();
        var raised = 0;
        selection.Changed += (_, _) => raised++;

        selection.Set(" box ");
        selection.Set("box");
        selection.Set("  ");

        Assert.Equal((2, null), (raised, selection.Host));
    }

    [Fact]
    public void The_current_host_round_trips_through_the_file_and_an_invalid_one_reads_as_this_computer()
    {
        var read = PreferencesJson.Read(PreferencesJson.Write(UiPreferences.Defaults with { CurrentHost = "me@box" }));
        var bad = PreferencesJson.Read("""{"version":1,"currentHost":"-oProxyCommand=x"}"""u8);
        var none = PreferencesJson.Read("""{"version":1}"""u8);

        Assert.Equal(("me@box", null, null), (read.CurrentHost, bad.CurrentHost, none.CurrentHost));
    }
}
