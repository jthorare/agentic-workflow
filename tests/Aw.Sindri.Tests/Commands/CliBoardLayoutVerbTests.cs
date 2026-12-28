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

/// <summary>What 'sindri board layout' sends (issue 6105).</summary>
public sealed class CliBoardLayoutVerbTests : IDisposable
{
    private const string Layout = "/sindri/boards/brd_1/layout";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly string _updated = Encoding.UTF8.GetString(AwJson.Serialize(
        new BoardSettingsResponse(new BoardRow(BoardId.From("brd_1"), "Platform", ["To Do", "Done"], "acme/app", KnownInstants.Epoch), Sequence: 9),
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
    public async Task Layout_posts_the_name_and_the_icon()
    {
        var api = new RoutedApi().OnPostRaw(Layout, HttpStatusCode.OK, _updated);

        var code = await Run(api, "layout", "brd_1", "--name", "Platform", "--icon", "P");

        Assert.Equal(0, code);
        Assert.Contains("Platform", _out.ToString(), StringComparison.Ordinal);
        using var sent = JsonDocument.Parse(Assert.Single(api.Calls).Body!);
        var body = sent.RootElement;
        Assert.Equal(("Platform", "P", true), (body.GetProperty("name").GetString(), body.GetProperty("icon").GetString(), body.GetProperty("setIcon").GetBoolean()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Layout_posts_the_column_to_rename()
    {
        var api = new RoutedApi().OnPostRaw(Layout, HttpStatusCode.OK, _updated);

        var code = await Run(api, "layout", "brd_1", "--rename-column", "To Do", "--to", "Next");

        Assert.Equal(0, code);
        using var sent = JsonDocument.Parse(Assert.Single(api.Calls).Body!);
        var column = sent.RootElement.GetProperty("column");
        Assert.Equal(("To Do", "Next"), (column.GetProperty("from").GetString(), column.GetProperty("to").GetString()));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("layout", "brd_1")]
    [InlineData("layout", "brd_1", "--name", "--json")]
    [InlineData("layout", "brd_1", "--icon", "P", "--clear-icon")]
    [InlineData("layout", "brd_1", "--name", "a", "--name", "b")]
    [InlineData("layout", "brd_1", "--rename-column", "To Do")]
    [InlineData("layout", "brd_1", "--to", "Next")]
    [InlineData("layout", "brd_1", "--name", "a", "--to", "Next")]
    [InlineData("layout", "brd_1", "--rename-column", "--to", "Next")]
    [InlineData("layout", "brd_1", "--rename-column", "a", "--rename-column", "b", "--to", "Next")]
    [InlineData("layout", "brd_1", "--rename-column", "a", "--to", "b", "--to", "c")]
    public async Task A_command_that_says_nothing_usable_exits_two_and_sends_nothing(params string[] args)
    {
        var api = new RoutedApi();

        var code = await Run(api, args);

        Assert.Equal(2, code);
        Assert.Contains("usage: sindri board layout <board>", _error.ToString(), StringComparison.Ordinal);
        Assert.Empty(api.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_command_table_knows_the_verb()
    {
        using var home = new TempHome();

        // exit 1 is "Sindri is not running", from the verb itself; a verb the table doesn't know exits 2
        var code = await CommandTable.Run(["board", "layout", "brd_1", "--name", "x", "--no-start"], name => string.Equals(name, "AW_SINDRI_HOME", StringComparison.Ordinal) ? home.Path : null, TimeProvider.System);

        Assert.Equal(1, code);
    }
}
