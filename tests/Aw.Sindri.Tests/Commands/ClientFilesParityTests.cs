using Aw.Kernel.Testing;
using Aw.Sindri.Cli.Adapters;
using Aw.Sindri.Cli.Text;
using Aw.Sindri.Client.Adapters;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Commands;

/// <summary>The command line may not reference the server, so it repeats a few of its facts. These hold the two together.</summary>
public sealed class ClientFilesParityTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData(null, null, null)]
    [InlineData("/state", null, null)]
    [InlineData("/state", "/home", null)]
    [InlineData("/state", "", "/p.yaml")]
    [InlineData(null, "relative/home", "relative.yaml")]
    public void The_paths_are_the_servers(string? state, string? home, string? profile)
    {
        string? Environment(string name) => name switch { "AW_STATE_DIR" => state, "AW_SINDRI_HOME" => home, "AW_SINDRI_PROFILE" => profile, _ => null };
        var server = SettingsFromEnvironment.Read(Environment);

        var client = ClientPaths.From(Environment);

        Assert.Equal((server.Home, server.ProfilePath, server.StateDirectory, server.EndpointPath, server.TokenPath),
            (client.Home, client.Profile, client.StateRoot, client.Endpoint, client.Token));
    }

    [Fact, Trait("Lane", "integration")]
    public void A_switch_asked_by_the_command_line_is_the_one_the_server_reads()
    {
        using var home = new TempHome();
        var server = new LaunchFileStore(new LauncherOptions(home.Path));
        var cli = new LaunchMarkers(home.Path);
        var launch = LaunchId.From("LCH-0123456789abcdef0123456789abcdef");

        Assert.False(cli.IsOpen(launch));
        Assert.False(cli.RequestSwitch(launch));
        LaunchSecrets.Write(Path.Combine(home.Path, "launch", "secrets"), launch, "a-secret");

        Assert.Equal((server.IsOpen(launch), true), (cli.IsOpen(launch), cli.RequestSwitch(launch)));
        Assert.True(server.SwitchRequested(launch));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_context_words_and_the_backtest_floor_are_the_engines()
    {
        Assert.Equal(Context.Core.ContextErrors.All.Select(static e => (e.Code, e.Title)).Order(), ContextReasons.ByCode.Select(static e => (e.Key, e.Value)).Order());
        Assert.Equal(Context.Core.ContextErrors.SyncCapped, ContextApiErrors.SyncCapped);
        Assert.Equal(Context.Core.Eval.Backtest.BacktestScoring.MinPinAnchored, BacktestJobText.MinPinAnchored);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_shared_handler_follows_no_redirect_and_uses_no_proxy_or_cookie()
    {
        using var handler = ControlPlaneHandler.Create();

        Assert.Equal((false, false, false), (handler.AllowAutoRedirect, handler.UseProxy, handler.UseCookies));
    }
}
