using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Launch;

internal static partial class LauncherServiceCollectionExtensions
{
    /// <summary>The tmux host, the terminal WebSocket's pane locator and pane source (A8, agents spec §15.7), all on the one socket of this run.</summary>
    private static IServiceCollection AddTmux(IServiceCollection services, Func<string, string?> environment, SindriSettings settings) => services
        .AddSingleton(sp => ChooseSocket(sp, environment, settings))
        .AddSingleton(static sp => new TmuxHostOptions(Socket: sp.GetRequiredService<LaunchSocketChoice>().Used))
        .AddSingleton(static sp => new TmuxSessionHost(sp.GetRequiredService<TmuxHostOptions>()))
        .AddSingleton<ITerminalPaneLocator>(static sp => new SnapshotTerminalPaneLocator(sp.GetRequiredService<ISessionSnapshot>(), sp.GetRequiredService<TmuxHostOptions>(), sp.GetRequiredService<IMateRexHost>()))
        .AddSingleton(static sp => new TmuxTerminalPaneSource(sp.GetRequiredService<TmuxHostOptions>(), sp.GetRequiredService<ITerminalPaneLocator>()))
        .AddSingleton<IDoctorChecks>(sp => new LaunchSocketDoctorChecks(sp.GetRequiredService<LaunchSocketChoice>(), settings.Home, () => OldSocket.Sessions(environment("TMUX_TMPDIR"))));

    private static LaunchSocketChoice ChooseSocket(IServiceProvider sp, Func<string, string?> environment, SindriSettings settings)
    {
        var own = LaunchSocket.Name(settings.Home, AccountHome.Read());

        // why: a home with no launch secrets folder has no open launch, so it never touches the old socket
        var launched = Directory.Exists(sp.GetRequiredService<LauncherOptions>().SecretsDirectory);
        var used = launched
            ? LaunchSocket.Choose(own, () => OldSocket.Sessions(environment("TMUX_TMPDIR")), sp.GetRequiredService<ILaunchFiles>().IsOpen)
            : own;
        return new LaunchSocketChoice(own, used);
    }
}
