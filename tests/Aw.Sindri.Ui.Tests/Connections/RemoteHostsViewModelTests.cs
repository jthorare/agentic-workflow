using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Connections;

namespace Aw.Sindri.Ui.Tests.Connections;

/// <summary>The Connections page's Remote hosts section: a row per host with a state word, the keeper's reason as it came, and the row actions, over the in-memory port.</summary>
[Lane(TestLane.Unit)]
public sealed class RemoteHostsViewModelTests
{
    private const string HostKeyReason = "The host key of box isn't known to ssh yet. Fix: run `ssh box` once in a terminal, answer the host key question, then Connect again.";

    private readonly FakeRemoteHosts _port = new();
    private readonly List<string?> _used = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private RemoteHostsViewModel Section(IRemoteHosts? port = null) => new(port ?? _port, _used.Add);

    private async Task<RemoteHostsViewModel> Loaded(params RemoteHostRow[] hosts)
    {
        _port.Hosts.AddRange(hosts);
        var section = Section();
        await section.Load(Token);
        return section;
    }

    [Fact]
    public async Task With_no_host_the_section_says_how_to_add_one()
    {
        var section = await Loaded();

        Assert.True(section.ShowsEmpty);
        Assert.Equal("No hosts yet. Add one to use the Sindri that runs on another computer over ssh.", section.EmptyText);
        Assert.Empty(section.Rows);
    }

    [Theory]
    [InlineData(RemoteHostPhase.Connected, "Connected")]
    [InlineData(RemoteHostPhase.Connecting, "Connecting…")]
    [InlineData(RemoteHostPhase.Reconnecting, "Reconnecting…")]
    [InlineData(RemoteHostPhase.NeedsYou, "Needs you")]
    [InlineData(RemoteHostPhase.Disconnected, "Disconnected")]
    public async Task Each_state_is_a_word_not_only_a_colour(RemoteHostPhase phase, string word)
    {
        var section = await Loaded(new RemoteHostRow("box", phase, target: "me@10.0.0.2"));

        var row = Assert.Single(section.Rows);
        Assert.Equal((word, "box", "me@10.0.0.2", "box, " + word), (row.ChipText, row.Host, row.TargetText, row.AccessibleName));
        Assert.False(section.ShowsEmpty);
    }

    [Fact]
    public async Task A_host_that_needs_the_person_shows_the_keepers_reason_verbatim_with_its_code()
    {
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.NeedsYou, code: "SND-REMOTE-011", reason: HostKeyReason));

        var row = Assert.Single(section.Rows);
        Assert.True(row.HasReason);
        Assert.Contains(HostKeyReason, row.ReasonText, StringComparison.Ordinal);
        Assert.Contains("SND-REMOTE-011", row.ReasonText, StringComparison.Ordinal);
        Assert.Contains("ssh box", row.ReasonText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_connected_host_shows_no_reason()
    {
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.Connected, reason: "stale words"));

        Assert.False(Assert.Single(section.Rows).HasReason);
    }

    [Fact]
    public async Task The_ssh_config_names_not_added_yet_are_offered_and_picking_one_fills_the_box()
    {
        _port.Suggestions.AddRange(["work", "lab"]);
        var section = await Loaded(new RemoteHostRow("home", RemoteHostPhase.Disconnected));

        section.PickedSuggestion = "lab";

        Assert.Equal(["work", "lab"], section.Suggestions);
        Assert.True(section.HasSuggestions);
        Assert.Equal("lab", section.HostText);
        Assert.True(section.CanAdd);
    }

    [Fact]
    public async Task Add_connects_the_typed_host_shows_its_row_and_clears_the_box()
    {
        var section = await Loaded();
        section.HostText = "  me@box  ";

        await section.Add(Token);

        Assert.Equal(["me@box"], _port.Connects);
        var row = Assert.Single(section.Rows);
        Assert.Equal(("me@box", "Connected", true), (row.Host, row.ChipText, row.CanDisconnect));
        Assert.Equal(string.Empty, section.HostText);
        Assert.False(section.CanAdd);
    }

    [Theory]
    [InlineData("-oProxyCommand=x")]
    [InlineData("a b")]
    [InlineData("../x")]
    public async Task A_host_that_cant_be_one_is_refused_before_anything_connects(string typed)
    {
        var section = await Loaded();
        section.HostText = typed;

        await section.Add(Token);

        Assert.Empty(_port.Connects);
        Assert.True(section.HasAddError);
        Assert.Empty(section.Rows);
    }

    [Fact]
    public async Task While_connecting_the_row_says_Connecting_and_a_second_press_cant_start_another()
    {
        _port.ConnectGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var section = await Loaded();
        section.HostText = "box";

        var adding = section.Add(Token);

        var row = Assert.Single(section.Rows);
        Assert.Equal(("Connecting…", true, false), (row.ChipText, row.IsBusy, row.IsIdle));
        Assert.False(section.CanAdd);
        _port.ConnectGate.SetResult();
        await adding;
        Assert.Equal(("Connected", false), (row.ChipText, row.IsBusy));
    }

    [Fact]
    public async Task A_connect_that_ends_needing_the_person_shows_its_reason_on_the_row()
    {
        _port.ConnectPhase = RemoteHostPhase.NeedsYou;
        _port.ConnectCode = "SND-REMOTE-011";
        _port.ConnectReason = HostKeyReason;
        var section = await Loaded();
        section.HostText = "box";

        await section.Add(Token);

        var row = Assert.Single(section.Rows);
        Assert.Equal(("Needs you", true, true), (row.ChipText, row.HasReason, row.CanConnect));
        Assert.Contains(HostKeyReason, row.ReasonText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_error_from_Connect_is_shown_on_the_row_and_the_row_is_disconnected()
    {
        _port.ConnectFailure = new Error("SND-CLI-002", ErrorKind.Unavailable, "sindri isn't installed beside the app");
        var section = await Loaded();
        section.HostText = "box";

        await section.Add(Token);

        var row = Assert.Single(section.Rows);
        Assert.Equal(("Disconnected", true, false), (row.ChipText, row.HasError, row.IsBusy));
        Assert.Equal("sindri isn't installed beside the app (SND-CLI-002)", row.ErrorText);
    }

    [Fact]
    public async Task Disconnect_stops_the_keeper_and_the_row_reads_Disconnected()
    {
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.Connected, localPort: 50001));
        var row = section.Rows[0];

        await row.Disconnect(Token);

        Assert.Equal([("box", false)], _port.Disconnects);
        Assert.Equal(("Disconnected", true), (row.ChipText, row.CanConnect));
    }

    [Fact]
    public async Task A_failed_Disconnect_says_why_and_keeps_the_state()
    {
        _port.DisconnectFailure = new Error("SND-CLI-002", ErrorKind.Unavailable, "didn't answer in time");
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.Connected));
        var row = section.Rows[0];

        await row.Disconnect(Token);

        Assert.Equal(("Connected", "didn't answer in time (SND-CLI-002)"), (row.ChipText, row.ErrorText));
    }

    [Fact]
    public async Task Use_this_host_shows_only_for_a_connected_host_that_is_not_in_use_and_asks_the_shell()
    {
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.Connected), new RemoteHostRow("lab", RemoteHostPhase.Disconnected));

        Assert.Equal([true, false], section.Rows.Select(r => r.CanUse));
        section.Rows[0].Use();

        Assert.Equal(["box"], _used);
    }

    [Fact]
    public async Task The_host_in_use_says_In_use_and_offers_the_way_back()
    {
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.Connected));

        section.SetCurrent("box");

        var row = section.Rows[0];
        Assert.Equal((true, false), (row.InUse, row.CanUse));
        Assert.Equal(("This app is showing box.", true), (section.ShowingText, section.ShowsRemote));
        section.UseThisComputer();
        Assert.Equal(new string?[] { null }, _used);
        section.SetCurrent(null);
        Assert.Equal((string.Empty, false, true), (section.ShowingText, section.ShowsRemote, row.CanUse));
    }

    [Fact]
    public async Task Forget_asks_once_first_and_Cancel_leaves_the_host_alone()
    {
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.Disconnected, paired: true));
        var row = section.Rows[0];

        row.AskForget();
        Assert.Equal(("Forget box? This removes its pairing from this computer.", true), (row.ForgetAsk, row.IsConfirmingForget));
        Assert.Empty(_port.Disconnects);
        row.KeepHost();

        Assert.False(row.IsConfirmingForget);
        Assert.Empty(_port.Disconnects);
        Assert.Single(section.Rows);
    }

    [Fact]
    public async Task Confirming_Forget_removes_the_pairing_and_the_row()
    {
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.Disconnected, paired: true));

        section.Rows[0].AskForget();
        await section.Rows[0].ConfirmForget(Token);

        Assert.Equal([("box", true)], _port.Disconnects);
        Assert.Empty(section.Rows);
        Assert.True(section.IsEmpty);
    }

    [Fact]
    public async Task Forgetting_the_host_in_use_points_the_app_back_at_this_computer()
    {
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.Connected), new RemoteHostRow("lab", RemoteHostPhase.Disconnected));
        section.SetCurrent("box");

        await section.Rows[1].ConfirmForget(Token);
        Assert.Empty(_used);
        await section.Rows[0].ConfirmForget(Token);

        Assert.Equal(new string?[] { null }, _used);
    }

    [Fact]
    public Task A_status_line_from_a_keeper_updates_its_row_and_keeps_its_target() => UiThread.Run(async () =>
    {
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.Connected, target: "me@10.0.0.2", localPort: 50001));

        _port.Emit(new RemoteHostRow("box", RemoteHostPhase.Reconnecting, code: "SND-REMOTE-020", reason: "the tunnel dropped"));

        var row = section.Rows[0];
        Assert.Equal(("Reconnecting…", "me@10.0.0.2", true), (row.ChipText, row.TargetText, row.HasReason));
        _port.Emit(new RemoteHostRow("box", RemoteHostPhase.Connected, localPort: 50002));
        Assert.Equal(("Connected", false), (row.ChipText, row.HasReason));
    }, Token);

    [Fact]
    public Task A_status_line_for_a_host_with_no_row_is_ignored() => UiThread.Run(async () =>
    {
        var section = await Loaded();

        _port.Emit(new RemoteHostRow("ghost", RemoteHostPhase.Connected));

        Assert.Empty(section.Rows);
    }, Token);

    [Fact]
    public async Task A_list_that_cant_be_read_says_so_and_keeps_the_rows()
    {
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.Connected));
        _port.ListFailure = new Error("SND-CLI-002", ErrorKind.Unavailable, "didn't answer in time");

        await section.Load(Token);

        Assert.Equal(("Couldn't read the remote hosts just now.", 1, false), (section.UnreadableText, section.Rows.Count, section.ShowsEmpty));
    }

    [Fact]
    public async Task Without_a_port_the_section_says_it_is_unavailable()
    {
        var section = new RemoteHostsViewModel(hosts: null, _used.Add);

        await section.Load(Token);
        section.HostText = "box";
        await section.Add(Token);

        Assert.Equal(("Remote hosts aren't available in this build.", true, false), (section.UnavailableText, section.Unavailable, section.ShowsEmpty));
        Assert.Empty(section.Rows);
    }

    [Fact]
    public async Task Every_action_is_named_with_its_host()
    {
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.Connected));

        var row = section.Rows[0];

        Assert.Equal(["Connect box", "Disconnect box", "Use this host box", "Forget box", "Cancel box"], new[] { row.ConnectName, row.DisconnectName, row.UseName, row.ForgetName, row.KeepName });
    }

    [Fact]
    public async Task A_second_list_updates_rows_in_place_and_drops_hosts_that_left()
    {
        var section = await Loaded(new RemoteHostRow("box", RemoteHostPhase.Connected), new RemoteHostRow("old", RemoteHostPhase.Disconnected));
        var box = section.Rows[0];
        _port.Hosts.Clear();
        _port.Hosts.Add(new RemoteHostRow("box", RemoteHostPhase.Reconnecting));

        await section.Load(Token);

        Assert.Same(box, Assert.Single(section.Rows));
        Assert.Equal("Reconnecting…", box.ChipText);
    }
}
