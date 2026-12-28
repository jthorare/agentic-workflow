using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.Sandbox.Egress;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Two Sindri homes on one computer never share a tmux server or a Mate (issues 5792 and 5954): the default home keeps today's names, any other home adds a hash of its path.</summary>
public sealed class HomeScopeTests
{
    private const string NoInstall = "/nonexistent-account-home";

    private const string Default = "/Users/owner/.agentic-workflow/sindri-app";

    private static string Socket(string home, string stateDirectory, string accountHome) => TmuxHostOptions.ForHome(home, stateDirectory, accountHome).Socket;

    [Fact, Trait("Lane", "unit")]
    public void The_default_home_follows_the_state_directory_so_a_box_with_AW_STATE_DIR_keeps_its_names()
    {
        Assert.Equal("sindri-launch", Socket("/data/aw/sindri-app", "/data/aw", NoInstall), StringComparer.Ordinal);
        Assert.Equal("sindri-launch", Socket("/data/aw/sindri-app/", "/data/aw/", NoInstall), StringComparer.Ordinal);
        Assert.NotEqual("sindri-launch", Socket("/data/aw/scratch", "/data/aw", NoInstall), StringComparer.Ordinal);
        Assert.Equal(string.Empty, HomeScope.Suffix("/data/aw/sindri-app", HomeScope.DefaultIn("/data/aw", accountHome: null)), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public void A_scratch_Sindri_with_its_own_HOME_or_state_directory_never_takes_the_installed_ones_server()
    {
        using var temp = new TempDirectory();
        var account = Path.Combine(temp.Path, "account");
        var state = Path.Combine(account, ".agentic-workflow");
        var installed = Directory.CreateDirectory(Path.Combine(state, "sindri-app")).FullName;
        var scratch = Path.Combine(temp.Path, "scratch", ".agentic-workflow");   // HOME=<scratch>: its state directory and its default home follow

        Assert.Matches(@"\Asindri-launch-[0-9a-f]{8}\z", Socket(Path.Combine(scratch, "sindri-app"), scratch, account));
        Assert.Equal("sindri-launch", Socket(installed, state, account), StringComparer.Ordinal);

        // the installed one reached through a linked home folder is still the installed one
        var linked = Path.Combine(temp.Path, "linked");
        _ = Directory.CreateSymbolicLink(linked, account);
        var linkedState = Path.Combine(linked, ".agentic-workflow");
        Assert.Equal("sindri-launch", Socket(Path.Combine(linkedState, "sindri-app"), linkedState, account), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_accounts_home_is_read_from_the_account_and_not_from_HOME()
    {
        const string Passwd = "root:x:0:0:root:/root:/bin/bash\nbroken\nann:x:1000:1000:Ann:/home/ann:/bin/bash\n";

        Assert.Equal("/home/ann", AccountHome.InPasswd(Passwd.Split('\n'), 1000), StringComparer.Ordinal);
        Assert.Null(AccountHome.InPasswd(Passwd.Split('\n'), 1001));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_default_home_keeps_the_names_that_ran_before()
    {
        Assert.Equal(string.Empty, HomeScope.Suffix(Default, Default), StringComparer.Ordinal);
        Assert.Equal(string.Empty, HomeScope.Suffix(Default + "/", Default), StringComparer.Ordinal);
        Assert.Equal("sindri-launch", TmuxHostOptions.ForHome(HomeScope.DefaultHome).Socket, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Another_home_gets_a_suffix_of_eight_hex_digits_that_is_the_same_every_time()
    {
        var first = HomeScope.Suffix("/tmp/sindri-proof/home", Default);
        var again = HomeScope.Suffix("/tmp/sindri-proof/home/", Default);
        var other = HomeScope.Suffix("/tmp/sindri-proof/home2", Default);

        Assert.Matches("^-[0-9a-f]{8}$", first);
        Assert.Equal(first, again, StringComparer.Ordinal);
        Assert.NotEqual(first, other, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_test_home_runs_on_a_tmux_server_of_its_own()
    {
        var socket = TmuxHostOptions.ForHome("/tmp/sindri-proof/home").Socket;

        Assert.StartsWith("sindri-launch-", socket, StringComparison.Ordinal);
        Assert.Equal("sindri", HostRules.SocketKind("/tmp/tmux-501/" + socket, "snd-mate", []));   // still a Sindri launcher socket, not 'other'
        Assert.Equal("other", HostRules.SocketKind("/tmp/tmux-501/sindri-launch-notahash", "snd-mate", []));
    }
}
