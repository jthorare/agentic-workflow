using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Launch;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Two Sindri homes on one box, on a private tmux folder (issue 5792).</summary>
[Lane(TestLane.Integration)]
public sealed class LaunchSocketIsolationTests
{
    [Fact]
    public async Task Two_homes_cannot_see_or_stop_each_others_mate()
    {
        using var tmux = new PrivateTmux();
        var first = SocketOf(Path.Combine(tmux.Scratch, "a"), tmux.TmuxTmpDir);
        var second = SocketOf(Path.Combine(tmux.Scratch, "b"), tmux.TmuxTmpDir);
        Assert.NotNull(PrivateTmux.Tmux(tmux.TmuxTmpDir, first, "-f", "/dev/null", "new-session", "-d", "-s", "snd-mate", "sleep 60"));
        try
        {
            var other = new TmuxSessionHost(new TmuxHostOptions("tmux", second, tmux.TmuxTmpDir));
            var mate = new HostRef(HostKind.Tmux, "snd-mate");

            Assert.False(await other.Exists(mate, TestContext.Current.CancellationToken));
            _ = await other.Stop(mate, TestContext.Current.CancellationToken);

            Assert.NotNull(PrivateTmux.Tmux(tmux.TmuxTmpDir, first, "has-session", "-t", "=snd-mate"));
        }
        finally
        {
            _ = PrivateTmux.Tmux(tmux.TmuxTmpDir, first, "kill-server");
        }
    }

    private static string SocketOf(string home, string tmuxTmpDir)
    {
        using var services = new ServiceCollection()
            .AddSindriLauncher(key => key == "TMUX_TMPDIR" ? tmuxTmpDir : null, new SindriSettings(home, home + "/profile.yaml"))
            .BuildServiceProvider();
        return services.GetRequiredService<TmuxHostOptions>().Socket;
    }
}
