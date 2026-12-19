using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>Switching the host changes what the endpoint and the token read, with no other change, and a host never reads as this computer by mistake.</summary>
[Lane(TestLane.Integration)]
public sealed class SwitchableSourcesTests : IDisposable
{
    private const string Local = """{"url":"http://127.0.0.1:7410/","pid":1,"epoch":2}""";
    private const string Remote = """{"url":"http://127.0.0.1:50001/","pid":7,"epoch":9}""";

    private readonly string _home = Directory.CreateTempSubdirectory("sindri-ui-").FullName;
    private readonly CurrentHostSelection _selection = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private SwitchableEndpointRecords Records() => new(new FileEndpointRecords(Path.Combine(_home, "control.json")), new RemoteHostFiles(_home), _selection);

    private SwitchableHumanToken Tokens() => new(new FileHumanToken(Path.Combine(_home, "auth", "human.token")), new RemoteHostFiles(_home), _selection);

    private void Put(string relative, string text)
    {
        var path = Path.Combine(_home, relative);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!); // why: every caller passes a path with a directory
        File.WriteAllText(path, text);
    }

    [Fact]
    public async Task Picking_a_host_moves_the_endpoint_record_to_that_hosts_file_and_picking_none_moves_it_back()
    {
        Put("control.json", Local);
        Put("remote/hosts/box/control.json", Remote);
        var records = Records();

        Assert.Equal(Local, System.Text.Encoding.UTF8.GetString((await records.Read(Token)).Bytes!));
        _selection.Set("box");
        Assert.Equal(Remote, System.Text.Encoding.UTF8.GetString((await records.Read(Token)).Bytes!));
        Assert.EndsWith(Path.Combine("hosts", "box", "control.json"), records.Location, StringComparison.Ordinal);
        _selection.Set(null);
        Assert.Equal(Local, System.Text.Encoding.UTF8.GetString((await records.Read(Token)).Bytes!));
    }

    [Fact]
    public async Task Picking_a_host_moves_the_token_to_that_hosts_device_token_and_picking_none_moves_it_back()
    {
        Put("auth/human.token", "local-token\n");
        Put("remote/hosts/box/device.token", "device-token\n");
        var token = Tokens();

        Assert.Equal("local-token", await token.Read(Token));
        _selection.Set("box");
        Assert.Equal("device-token", await token.Read(Token));
        _selection.Set(null);
        Assert.Equal("local-token", await token.Read(Token));
    }

    [Fact]
    public async Task A_host_whose_tunnel_is_down_has_no_record_and_never_shows_this_computers()
    {
        Put("control.json", Local);
        Put("auth/human.token", "local-token\n");
        _selection.Set("box");

        Assert.Null((await Records().Read(Token)).Bytes);
        Assert.Null(await Tokens().Read(Token));
    }

    [Theory]
    [InlineData("../..")]
    [InlineData("a/b")]
    [InlineData("-x")]
    public async Task A_stored_name_that_cant_be_a_host_never_walks_out_of_the_hosts_folder(string name)
    {
        Put("control.json", Local);
        Put("auth/human.token", "local-token\n");
        _selection.Set(name);

        Assert.Equal((null, null), ((await Records().Read(Token)).Bytes, await Tokens().Read(Token)));
    }
}
