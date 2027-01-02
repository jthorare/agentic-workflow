using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>The argument checks of 'sindri board' and 'sindri linear' (boards spec D5, D14): a bad shape is SND-API-INVALID before any call, and nothing reaches the control plane.</summary>
public sealed class CliBoardLinearVerbsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(int Code, string Err)> Run(Func<ControlPlaneClient, Output, Task<int>> verb)
    {
        using var err = new StringWriter();
        using var client = new ControlPlaneClient(FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3)), SliceHarness.Json);
        var code = await verb(client, new Output(new StringWriter(), err, SliceHarness.Json));
        return (code, err.ToString());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("show")]
    [InlineData("comment", "ENG-1")]
    [InlineData("edit", "ENG-1")]
    [InlineData("edit", "ENG-1", "--bogus", "x")]
    [InlineData("wave", "ENG-1")]
    public async Task A_bad_linear_shape_is_refused_with_the_usage_line(params string[] args)
    {
        var (code, err) = await Run((c, o) => new LinearVerbs(c, o).Run(args, Token));

        Assert.NotEqual(0, code);
        Assert.Contains("usage: sindri linear", err, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("show")]
    [InlineData("list", "extra")]
    [InlineData("show", "a", "b")]
    [InlineData("create")]
    [InlineData("create", "a", "b")]
    [InlineData("create", "a", "--repo")]
    [InlineData("create", "a", "--repo", "--json")]
    [InlineData("create", "a", "--bogus")]
    [InlineData("create", "a", "--json", "--json")]
    [InlineData("create", "--repo", "web")]
    public async Task A_bad_board_shape_is_refused_with_the_usage_line(params string[] args)
    {
        var (code, err) = await Run((c, o) => new BoardVerbs(c, o).Run(args, Token));

        Assert.NotEqual(0, code);
        Assert.Contains("usage: sindri board", err, StringComparison.Ordinal);
    }
}
