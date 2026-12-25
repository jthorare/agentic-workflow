using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Commands;

/// <summary>What 'sindri board layout' and 'sindri board settings' send, the two commands the command list names (issue 6105).</summary>
public sealed class CliBoardLayoutVerbTests : IDisposable
{
    private const string Layout = "/sindri/boards/brd_1/layout";
    private const string Settings = "/sindri/boards/brd_1/settings";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly string _updated = Encoding.UTF8.GetString(AwJson.Serialize(
        new BoardSettingsResponse(new BoardRow(BoardId.From("brd_1"), "Platform", ["To Do", "Active", "Done"], "acme/app", KnownInstants.Epoch), Sequence: 9),
        SliceHarness.Json));

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private async Task<int> Run(RoutedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new BoardVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(args, Token);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Layout_posts_the_name_icon_columns_and_renames()
    {
        var api = new RoutedApi().OnPostRaw(Layout, HttpStatusCode.OK, _updated);

        var code = await Run(api, "layout", "brd_1", "--name", "Platform", "--icon", "P", "--columns", "To Do,Active,Done", "--rename", "In Progress=Active");

        Assert.Equal(0, code);
        Assert.Contains("Platform", _out.ToString(), StringComparison.Ordinal);
        using var sent = JsonDocument.Parse(Assert.Single(api.Calls).Body!);
        var body = sent.RootElement;
        Assert.Equal(("Platform", "P", true), (body.GetProperty("name").GetString(), body.GetProperty("icon").GetString(), body.GetProperty("setIcon").GetBoolean()));
        Assert.Equal(["To Do", "Active", "Done"], [.. body.GetProperty("columns").EnumerateArray().Select(static c => c.GetString()!)], StringComparer.Ordinal);
        Assert.Equal("Active", body.GetProperty("renames").GetProperty("In Progress").GetString());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Settings_posts_auto_move()
    {
        var api = new RoutedApi().OnPostRaw(Settings, HttpStatusCode.OK, _updated);

        var code = await Run(api, "settings", "brd_1", "--auto-move", "on");

        Assert.Equal(0, code);
        using var sent = JsonDocument.Parse(Assert.Single(api.Calls).Body!);
        Assert.True(sent.RootElement.GetProperty("autoMove").GetBoolean());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("layout", "brd_1")]
    [InlineData("layout", "brd_1", "--name", "--json")]
    [InlineData("layout", "brd_1", "--rename", "Done=A", "--rename", "Done=B")]
    [InlineData("settings", "brd_1")]
    [InlineData("settings", "brd_1", "--auto-move", "yes")]
    public async Task A_command_that_says_nothing_usable_exits_two_and_sends_nothing(params string[] args)
    {
        var api = new RoutedApi();

        var code = await Run(api, args);

        Assert.Equal(2, code);
        Assert.Empty(api.Calls);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("layout", "--name", "x")]
    [InlineData("settings", "--auto-move", "on")]
    public async Task The_command_table_knows_the_verb(string verb, string flag, string value)
    {
        using var home = new TempHome();

        // exit 1 is "Sindri is not running", from the verb itself; a verb the table doesn't know exits 2
        var code = await CommandTable.Run(["board", verb, "brd_1", flag, value, "--no-start"], name => string.Equals(name, "AW_SINDRI_HOME", StringComparison.Ordinal) ? home.Path : null, TimeProvider.System);

        Assert.Equal(1, code);
    }
}
