using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Two Sindri homes on one computer never share a tmux server or a Mate (issues 5792 and 5954): the default home keeps today's names, any other home adds a hash of its path.</summary>
public sealed class HomeScopeTests
{
    private const string Default = "/Users/owner/.agentic-workflow/sindri-app";

    [Fact, Trait("Lane", "unit")]
    public void The_default_home_follows_the_state_directory_so_a_box_with_AW_STATE_DIR_keeps_its_names()
    {
        Assert.Equal("sindri-launch", TmuxHostOptions.ForHome("/data/aw/sindri-app", "/data/aw").Socket, StringComparer.Ordinal);
        Assert.Equal("sindri-launch", TmuxHostOptions.ForHome("/data/aw/sindri-app/", "/data/aw/").Socket, StringComparer.Ordinal);
        Assert.NotEqual("sindri-launch", TmuxHostOptions.ForHome("/data/aw/scratch", "/data/aw").Socket, StringComparer.Ordinal);
        Assert.Equal(string.Empty, HomeScope.Suffix("/data/aw/sindri-app", HomeScope.DefaultIn("/data/aw")), StringComparer.Ordinal);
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
