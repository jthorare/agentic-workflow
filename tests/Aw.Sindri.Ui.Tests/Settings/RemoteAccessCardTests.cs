using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Remote;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Settings;

/// <summary>Settings' Remote access card: on or off, what listens, the paired devices and whether the computer stays awake.</summary>
[Lane(TestLane.Unit)]
public sealed class RemoteAccessCardTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly FakeClipboard _clipboard = new();
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.Parse("2026-01-02T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_open_port_says_where_it_listens_and_how_to_reach_it()
    {
        var card = await Read(Status(sleep: "kept-awake"));

        Assert.True(card.IsAvailable);
        Assert.True(card.IsOn);
        Assert.Equal("Listening on 127.0.0.1:7411, for ssh tunnels only.", card.PortText);
        Assert.Equal("Remote access is on.", card.StatusLine);
        Assert.Equal("ssh -N -L 7411:127.0.0.1:7411 USER@HOST", card.TunnelText);
        Assert.Equal("This computer stays awake while remote access is on.", card.SleepText);
    }

    [Theory]
    [InlineData("switched-off", "This computer may sleep: remote.stayAwake is off in the profile.")]
    [InlineData("on-battery", "This computer may sleep while it runs on battery.")]
    [InlineData("no-tool", "This computer may sleep: Sindri found no tool to keep it awake.")]
    [InlineData(null, "")]
    public async Task Sleep_is_said_in_words(string? sleep, string expected)
    {
        var card = await Read(Status(sleep: sleep));

        Assert.Equal(expected, card.SleepText);
    }

    [Fact]
    public async Task Off_shows_no_command_and_a_closed_port_shows_its_reason()
    {
        var off = await Read(Status(enabled: false, listening: false));

        Assert.False(off.IsOn);
        Assert.Equal("Remote access is off.", off.StatusLine);
        Assert.Empty(off.TunnelText);

        var held = await Read(Status(listening: false, closedReason: "another program holds port 7411"));

        Assert.Equal("Remote access is on, but the port is closed: another program holds port 7411", held.StatusLine);
        Assert.Empty(held.TunnelText);
    }

    [Fact]
    public async Task Removed_devices_are_not_listed_and_a_name_stays_on_one_line()
    {
        var card = await Read(Status(devices: Device("dev_1", "Phone\\nTwo") + "," + Device("dev_2", "Old", revoked: true)));

        var only = Assert.Single(card.Devices);
        Assert.Equal("Phone Two", only.Name);
        Assert.Contains("Paired", only.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Removing_a_device_asks_first_then_revokes_and_reads_again()
    {
        var card = await Read(Status(devices: Device("dev_1", "Phone")));

        card.AskRemove("dev_1");

        Assert.Equal("Remove Phone? This ends its access to Sindri now. The phone can still sign in to this computer over ssh and pair again. If it's lost, also take its key out of ~/.ssh/authorized_keys on this computer (a phone's line ends in sindri-phone:), or change your password if it signed in with one.", card.RemoveQuestion);
        Assert.Empty(_server.RemoteWrites);

        card.KeepDevice();
        await card.Remove(Ct);
        Assert.Empty(_server.RemoteWrites);

        card.AskRemove("dev_1");
        _server.RemoteAnswer = Status();
        await card.Remove(Ct);

        Assert.Equal(["/sindri/remote/devices/dev_1/revoke"], _server.RemoteWrites);
        Assert.Empty(card.Devices);
        Assert.Empty(card.RemoveQuestion);
        Assert.Equal("Phone was removed. It can still sign in to this computer over ssh and pair again. If it's lost, also take its key out of ~/.ssh/authorized_keys on this computer (a phone's line ends in sindri-phone:), or change your password if it signed in with one.", card.RemovedText);
    }

    [Fact]
    public async Task The_switch_turns_remote_access_off_and_on()
    {
        var card = await Read(Status());

        _server.RemoteAnswer = Status(enabled: false, listening: false);
        await card.Toggle(Ct);
        Assert.False(card.IsOn);

        _server.RemoteAnswer = Status();
        await card.Toggle(Ct);

        Assert.True(card.IsOn);
        Assert.Equal(["/sindri/remote/off", "/sindri/remote/on"], _server.RemoteWrites);
    }

    [Fact]
    public async Task A_refused_write_says_why_and_keeps_what_was_read()
    {
        var card = await Read(Status());

        _server.RemoteWriteAnswer = RouteAnswer.Refused("Only the owner may do this.");
        await card.Toggle(Ct);

        Assert.True(card.IsOn);
        Assert.Contains("Only the owner may do this.", card.ErrorText, StringComparison.Ordinal);

        await card.Refresh(Ct);
        Assert.Contains("Only the owner may do this.", card.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_first_read_says_why_in_place_of_hiding_the_card()
    {
        var card = await Read(RouteAnswer.Refused("Only the owner may do this."));

        Assert.True(card.IsAvailable);
        Assert.Contains("Only the owner may do this.", card.ErrorText, StringComparison.Ordinal);
        Assert.Equal("Remote access can't be shown.", card.StatusLine);
    }

    [Fact]
    public async Task A_read_that_failed_says_what_helps_and_can_be_tried_again()
    {
        var card = await Read(RouteAnswer.Refused("Only the owner may do this."));
        Assert.Equal("If this stays, run 'sindri restart' on this computer, then try again.", card.HelpText);

        _server.RemoteAnswer = Status();
        await card.Refresh(Ct);

        Assert.Empty(card.HelpText);
        Assert.Equal("Remote access is on.", card.StatusLine);
    }

    [Fact]
    public async Task With_no_device_it_says_so_and_how_one_gets_there()
    {
        var open = await Read(Status());
        Assert.True(open.HasNoDevices);
        Assert.Equal("No device is paired yet. A phone shows up here once it has connected.", open.NoDevicesText);

        var off = await Read(Status(enabled: false, listening: false));
        Assert.Equal("No device is paired yet.", off.NoDevicesText);
        Assert.False(off.HasHowTo);
        Assert.Empty(off.PortText);
    }

    [Fact]
    public async Task The_phone_comes_first_and_the_tunnel_is_for_another_computer()
    {
        var card = await Read(Status());

        Assert.True(card.HasHowTo);
        Assert.Equal("In the iPhone app, add this computer: a name, its address, your user name and your password. The phone makes the ssh tunnel itself.", card.PhoneText);
        Assert.Equal("From another computer", card.OtherTitle);
        Assert.Equal("Run this there, open http://127.0.0.1:7411/app in its browser, and enter a code from 'sindri remote pair' run on this computer. That page pairs the browser and shows your boards and sessions.", card.OtherText);
        Assert.Equal("Change USER@HOST if the other computer reaches this one by another name.", card.TargetText);
        Assert.Empty(card.MacText);
    }

    [Fact]
    public async Task A_Mac_is_told_to_switch_Remote_Login_on()
    {
        var card = await Read(Status(), mac: true);

        Assert.Equal("On this Mac, ssh needs Remote Login switched on: System Settings, General, Sharing.", card.MacText);
    }

    [Fact]
    public async Task Copy_puts_the_ssh_command_on_the_clipboard()
    {
        var card = await Read(Status());

        await card.CopyTunnel(Ct);

        Assert.Equal("ssh -N -L 7411:127.0.0.1:7411 USER@HOST", _clipboard.Text);
    }

    [Fact]
    public async Task A_failed_switch_reads_the_card_again()
    {
        var card = await Read(Status());

        _server.RemoteWriteAnswer = RouteAnswer.Refused("The port is closed, but that isn't recorded.");
        _server.RemoteAnswer = Status(enabled: false, listening: false);
        await card.Toggle(Ct);

        Assert.False(card.IsOn);
        Assert.Contains("isn't recorded", card.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_read_that_fails_later_stops_saying_it_listens()
    {
        var card = await Read(Status(devices: Device("dev_1", "Phone")));

        _server.RemoteAnswer = RouteAnswer.Refused("Sindri did not answer.");
        await card.Refresh(Ct);

        Assert.False(card.HasStatus);
        Assert.Equal("Remote access can't be shown.", card.StatusLine);
        Assert.Empty(card.TunnelText);
        Assert.Empty(card.Devices);
    }

    [Fact]
    public async Task A_read_keeps_the_rows_it_already_has()
    {
        var card = await Read(Status(devices: Device("dev_1", "Phone")));
        var row = card.Devices[0];

        await card.Refresh(Ct);

        Assert.Same(row, card.Devices[0]);
    }

    [Fact]
    public async Task Two_devices_of_one_name_are_told_apart_by_when_they_paired()
    {
        var card = await Read(Status(devices: Device("dev_1", "iPhone") + "," + Device("dev_2", "iPhone")));

        card.AskRemove("dev_2");

        Assert.StartsWith("Remove iPhone, paired 1 Jan 09:00?", card.RemoveQuestion, StringComparison.Ordinal);
    }

    [Fact]
    public async Task While_the_page_is_shown_a_phone_that_pairs_appears()
    {
        var card = await Read(Status());
        var shown = true;
        var watch = card.Watch(() => shown, Ct);

        _server.RemoteAnswer = Status(devices: Device("dev_1", "Phone"));
        for (var i = 0; i < 200 && card.HasNoDevices; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(5, Ct);
        }

        _ = Assert.Single(card.Devices);
        shown = false;
        for (var i = 0; i < 200 && !watch.IsCompleted; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(5));   // one advance can come before the next delay is set
            await Task.Delay(5, Ct);
        }

        await watch.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Ct);
    }

    [Fact]
    public async Task Leaving_the_page_clears_the_question_and_what_was_said_about_the_last_click()
    {
        var card = await Read(Status(devices: Device("dev_1", "Phone")));
        _server.RemoteWriteAnswer = RouteAnswer.Refused("Only the owner may do this.");
        await card.Toggle(Ct);
        card.AskRemove("dev_1");

        card.Leave();

        Assert.Empty(card.RemoveQuestion);
        Assert.Empty(card.ErrorText);
        Assert.Empty(card.RemovedText);
    }

    [Fact]
    public async Task An_older_Sindri_has_no_card()
    {
        var card = await Read(new RouteAnswer(HttpStatusCode.NotFound, string.Empty));

        Assert.False(card.IsAvailable);
    }

    private async Task<RemoteAccessViewModel> Read(RouteAnswer answer, bool mac = false)
    {
        _server.RemoteAnswer = answer;
        var card = new RemoteAccessViewModel(() => _url, _server, _clock, _clipboard, mac);
        await card.Refresh(Ct);
        return card;
    }

    private static RouteAnswer Status(bool enabled = true, bool listening = true, string? closedReason = null, string? sleep = null, string devices = "") =>
        new(HttpStatusCode.OK,
            $$"""{"enabled":{{(enabled ? "true" : "false")}},"running":true,"listening":{{(listening ? "true" : "false")}},"closedReason":{{Quoted(closedReason)}},"remotePort":7411,"tunnel":"ssh -N -L 7411:127.0.0.1:7411 USER@HOST","sleep":{{Quoted(sleep)}},"devices":[{{devices}}]}""");

    private static string Quoted(string? value) => value is null ? "null" : "\"" + value + "\"";

    private static string Device(string id, string name, bool revoked = false) =>
        $$"""{"id":"{{id}}","name":"{{name}}","pairedAt":"2026-01-01T09:00:00Z","lastSeenAt":"2026-01-02T09:30:00Z","expiresAt":"2026-02-01T09:30:00Z","revokedAt":{{(revoked ? "\"2026-01-01T12:00:00Z\"" : "null")}}}""";
}
