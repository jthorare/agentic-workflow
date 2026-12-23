using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

[Lane(TestLane.Unit)]
public sealed class LaunchSocketTests
{
    private const string Account = "/nonexistent-home/owner";

    private static readonly LaunchId _launch = LaunchId.From("LCH-" + new string('a', 32));

    [Theory]
    [InlineData(Account + "/.agentic-workflow/sindri-app")]
    [InlineData(Account + "/.agentic-workflow/sindri-app/")]
    public void The_default_home_keeps_the_old_name(string home) => Assert.Equal("sindri-launch", LaunchSocket.Name(home, Account));

    [Fact]
    public void A_scratch_home_and_a_scratch_state_dir_each_get_their_own_name()
    {
        var scratchHome = LaunchSocket.Name("/tmp/x/.agentic-workflow/sindri-app", Account);
        var scratchState = LaunchSocket.Name("/tmp/state/sindri-app", Account);

        Assert.Matches("^sindri-launch-[0-9a-f]{8}$", scratchHome);
        Assert.Matches("^sindri-launch-[0-9a-f]{8}$", scratchState);
        Assert.NotEqual(scratchHome, scratchState);
    }

    [Fact]
    public void An_unreadable_account_home_never_means_the_default() =>
        Assert.Matches("^sindri-launch-[0-9a-f]{8}$", LaunchSocket.Name(Account + "/.agentic-workflow/sindri-app", accountHome: null));

    [Fact]
    public void A_linked_path_and_its_target_are_one_home()
    {
        var root = Directory.CreateTempSubdirectory("aw-sock-").FullName;
        try
        {
            var real = Directory.CreateDirectory(Path.Combine(root, "real", "sindri-app")).FullName;
            _ = Directory.CreateSymbolicLink(Path.Combine(root, "link"), Path.Combine(root, "real"));

            Assert.Equal(LaunchSocket.Name(real, Account), LaunchSocket.Name(Path.Combine(root, "link", "sindri-app") + "/", Account));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void An_open_launch_of_this_home_on_the_old_socket_stays_reachable() =>
        Assert.Equal("sindri-launch", LaunchSocket.Choose("sindri-launch-0a1b2c3d", () => ["snd-mate", "snd-" + _launch.Value], id => id == _launch));

    [Fact]
    public void Another_homes_sessions_on_the_old_socket_do_not_hold_this_home_there()
    {
        var chosen = LaunchSocket.Choose("sindri-launch-0a1b2c3d", () => ["snd-mate", "sindri-0123abcd", "snd-" + _launch.Value], static _ => false);

        Assert.Equal("sindri-launch-0a1b2c3d", chosen);
    }

    [Fact]
    public void The_default_home_never_lists_the_old_socket() =>
        Assert.Equal("sindri-launch", LaunchSocket.Choose("sindri-launch", static () => throw new InvalidOperationException("listed"), static _ => false));

    [Theory]
    [InlineData("/tmp/tmux-1/sindri-launch-0a1b2c3d", "sindri")]
    [InlineData("/tmp/tmux-1/sindri-launch", "sindri")]
    [InlineData("/tmp/tmux-1/sindri-launch-nothexxx", "other")]
    public void A_homes_own_socket_counts_as_sindris(string socket, string kind) => Assert.Equal(kind, HostRules.SocketKind(socket, session: null, []));
}
