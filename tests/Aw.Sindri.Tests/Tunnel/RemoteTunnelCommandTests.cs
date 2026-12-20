using System.Text.Json;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Scrub;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>'sindri remote connect|list|disconnect' as Program dispatches them, on the real container and a temp home: who may run them, and what they print with no host yet.</summary>
[Collection(ProcessEnvironment.Name)]
public sealed class RemoteTunnelCommandTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly TextWriter _consoleOut = Console.Out;
    private readonly TextWriter _consoleError = Console.Error;
    private string? _launch;

    public RemoteTunnelCommandTests()
    {
        Console.SetOut(_out);
        Console.SetError(_error);
        File.WriteAllText(Path.Combine(_home.Path, "ssh_config"), "Host box\n  HostName 192.0.2.1\nHost *.corp\n");
    }

    public void Dispose()
    {
        Console.SetOut(_consoleOut);
        Console.SetError(_consoleError);
        _home.Dispose();
    }

    private string? Environment(string name) => name switch
    {
        "AW_SINDRI_HOME" => _home.Path,
        "AW_SINDRI_SSH_CONFIG" => Path.Combine(_home.Path, "ssh_config"),
        "AW_SINDRI_LAUNCH" => _launch,
        _ => null,
    };

    private Task<int> Run(params string[] args) => CommandTable.Run(args, Environment, TimeProvider.System);

    [Theory, Trait("Lane", "integration")]
    [InlineData("connect")]
    [InlineData("disconnect")]
    public async Task A_session_sindri_launched_may_not_connect_or_disconnect(string verb)
    {
        _launch = "lch_1";

        var exit = await Run("remote", verb, "box");

        Assert.Equal(2, exit);
        Assert.Contains("SND-AUTH-002", _error.ToString(), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_home.Path, "remote", "hosts", "box")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task List_json_with_no_host_yet_offers_the_ssh_configs_names_and_needs_no_control_plane()
    {
        var exit = await Run("remote", "list", "--json");

        Assert.Equal(0, exit);
        using var listed = JsonDocument.Parse(_out.ToString());
        Assert.Equal(0, listed.RootElement.GetProperty("hosts").GetArrayLength());
        Assert.Equal(["box"], listed.RootElement.GetProperty("suggestions").EnumerateArray().Select(static s => s.GetString()));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_host_that_starts_with_a_dash_is_refused_before_ssh_runs()
    {
        var exit = await Run("remote", "connect", "-oProxyCommand=touch${IFS}x");

        Assert.Equal(2, exit);
        Assert.Contains("SND-CLI-003", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Disconnect_of_a_host_that_was_never_added_says_so()
    {
        var exit = await Run("remote", "disconnect", "box");

        Assert.Equal(2, exit);
        Assert.Contains("SND-REMOTE-020", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Two_hosts_in_one_connect_print_the_usage()
    {
        var exit = await Run("remote", "connect", "box", "other");

        Assert.Equal(2, exit);
        Assert.Contains("usage: sindri remote connect <ssh host>", _error.ToString(), StringComparison.Ordinal);
    }
}
