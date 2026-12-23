using System.Net;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Remote;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Settings;

/// <summary>Settings' Remote access card: on or off, what listens, the paired devices and whether the computer stays awake.</summary>
public sealed class RemoteAccessCardTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_open_port_says_where_it_listens_and_how_to_reach_it()
    {
        var card = await Read(Status(sleep: "kept-awake"));

        Assert.True(card.IsAvailable);
        Assert.True(card.IsOn);
        Assert.Equal("Listening on 127.0.0.1:7411, for ssh tunnels only.", card.StatusLine);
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

        Assert.Equal("The port is closed: another program holds port 7411", held.StatusLine);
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

        Assert.Equal("Remove Phone? It has to pair again to get back in.", card.RemoveQuestion);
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

        _server.RemoteAnswer = RouteAnswer.Refused("Only the owner may do this.");
        await card.Toggle(Ct);

        Assert.True(card.IsOn);
        Assert.Contains("Only the owner may do this.", card.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_first_read_says_why_in_place_of_hiding_the_card()
    {
        var card = await Read(RouteAnswer.Refused("Only the owner may do this."));

        Assert.True(card.IsAvailable);
        Assert.Contains("Only the owner may do this.", card.ErrorText, StringComparison.Ordinal);
        Assert.Empty(card.StatusLine);
    }

    [Fact]
    public async Task A_code_is_offered_only_while_the_port_is_open()
    {
        var open = await Read(Status());
        Assert.Equal("No device is paired. 'sindri remote pair' makes a code.", open.NoDevicesText);

        var closed = await Read(Status(listening: false, closedReason: "another program holds port 7411"));
        Assert.Equal("No device is paired. 'sindri remote pair' makes a code once remote access is on and the port is open.", closed.NoDevicesText);
    }

    [Fact]
    public async Task An_older_Sindri_has_no_card()
    {
        var card = await Read(new RouteAnswer(HttpStatusCode.NotFound, string.Empty));

        Assert.False(card.IsAvailable);
    }

    private async Task<RemoteAccessViewModel> Read(RouteAnswer answer)
    {
        _server.RemoteAnswer = answer;
        var card = new RemoteAccessViewModel(() => _url, _server, new FakeTimeProvider(DateTimeOffset.Parse("2026-01-02T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture)));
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
