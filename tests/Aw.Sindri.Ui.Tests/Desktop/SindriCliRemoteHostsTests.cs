using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>The desktop remote hosts adapter against a stand-in 'sindri' script that prints what the real commands print (Linux and macOS).</summary>
[Lane(TestLane.Integration)]
public sealed class SindriCliRemoteHostsTests : IDisposable
{
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(15);

    private readonly string _dir = Directory.CreateTempSubdirectory("sindri-ui-").FullName;
    private readonly List<RemoteHostRow> _lines = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Script(string body)
    {
        var path = Path.Combine(_dir, "sindri");
        File.WriteAllText(path, "#!/bin/sh\n" + body);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    private SindriCliRemoteHosts Adapter(string? executable)
    {
        var hosts = new SindriCliRemoteHosts(() => executable);
        hosts.Changed += (_, e) =>
        {
            lock (_lines)
            {
                _lines.Add(e.Row);
            }
        };
        return hosts;
    }

    private async Task<RemoteHostRow> Line(Func<RemoteHostRow, bool> match)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(_wait);
        while (true)
        {
            lock (_lines)
            {
                if (_lines.FirstOrDefault(match) is { } found)
                {
                    return found;
                }
            }

            await Task.Delay(10, timeout.Token);
        }
    }

    private const string Keeper = """
        case "$2" in
          connect)
            echo "{\"host\":\"$3\",\"phase\":\"connecting\",\"localPort\":null,\"code\":null,\"reason\":null}"
            echo "{\"host\":\"$3\",\"phase\":\"connected\",\"localPort\":50001,\"code\":null,\"reason\":null,\"later\":1}"
            cat > /dev/null
            exit 0 ;;
          list) echo '{"hosts":[{"host":"box","phase":"connected","target":"me@10.0.0.2","localPort":50001,"paired":true}],"suggestions":["work"]}' ;;
          disconnect) echo '{}' ;;
        esac
        """;

    [Fact]
    public async Task Connect_returns_the_first_state_after_connecting_and_each_line_is_reported()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var hosts = Adapter(Script(Keeper));

        var result = await hosts.Connect("box", Token);

        Assert.True(result.IsSuccess);
        Assert.Equal((RemoteHostPhase.Connected, 50001), (result.Value.Phase, result.Value.LocalPort));
        Assert.Equal(RemoteHostPhase.Connected, (await Line(r => r.Phase == RemoteHostPhase.Connected)).Phase);
        hosts.Dispose();
        Assert.Equal(RemoteHostPhase.Disconnected, (await Line(r => r.Phase == RemoteHostPhase.Disconnected)).Phase);   // closing its stdin ended the keeper
    }

    [Fact]
    public async Task A_second_Connect_for_a_running_keeper_does_not_start_another()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var hosts = Adapter(Script(Keeper));
        _ = await hosts.Connect("box", Token);

        var again = await hosts.Connect("box", Token);

        Assert.Equal(RemoteHostPhase.Connected, again.Value.Phase);
        Assert.Single(_lines, r => r.Phase == RemoteHostPhase.Connected);
    }

    [Fact]
    public async Task Disconnect_of_a_keeper_the_app_started_closes_its_stdin_and_the_row_ends()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var hosts = Adapter(Script(Keeper));
        _ = await hosts.Connect("box", Token);

        var stopped = await hosts.Disconnect("box", forget: false, Token);

        Assert.True(stopped.IsSuccess);
        Assert.Equal(RemoteHostPhase.Disconnected, (await Line(r => r.Phase == RemoteHostPhase.Disconnected)).Phase);
    }

    [Fact]
    public async Task List_reads_the_hosts_and_the_ssh_config_names()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var hosts = Adapter(Script(Keeper));

        var list = await hosts.List(Token);

        Assert.True(list.IsSuccess);
        Assert.Equal(["box"], list.Value.Hosts.Select(h => h.Host));
        Assert.Equal(["work"], list.Value.Suggestions);
        Assert.Equal("me@10.0.0.2", list.Value.Hosts[0].Target);
    }

    [Fact]
    public async Task A_refusal_before_any_state_line_is_the_connects_error_with_the_clis_code()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var hosts = Adapter(Script("echo \"SND-AUTH-002 a launched session can't connect\" >&2\nexit 2\n"));

        var result = await hosts.Connect("box", Token);

        Assert.True(result.IsError);
        Assert.Equal("SND-AUTH-002", result.Error.Code);
        Assert.Contains("can't connect", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_keeper_that_ends_needing_the_person_keeps_its_reason()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var hosts = Adapter(Script("echo '{\"host\":\"box\",\"phase\":\"needsYou\",\"localPort\":null,\"code\":\"SND-REMOTE-011\",\"reason\":\"run ssh box once\"}'\nexit 1\n"));

        var result = await hosts.Connect("box", Token);

        Assert.Equal((RemoteHostPhase.NeedsYou, "SND-REMOTE-011", "run ssh box once"), (result.Value.Phase, result.Value.Code, result.Value.Reason));
    }

    [Theory]
    [InlineData("-oProxyCommand=evil")]
    [InlineData("a b")]
    [InlineData("")]
    public async Task A_host_that_could_read_as_an_option_is_refused_before_anything_starts(string host)
    {
        var started = 0;
        using var hosts = new SindriCliRemoteHosts(() => "/does/not/matter", _ =>
        {
            started++;
            return null;
        });

        var connect = await hosts.Connect(host, Token);
        var disconnect = await hosts.Disconnect(host, forget: true, Token);

        Assert.Equal((0, "SND-CLI-003", "SND-CLI-003"), (started, connect.Error.Code, disconnect.Error.Code));
    }

    [Fact]
    public async Task Without_an_installed_sindri_Connect_and_List_say_so()
    {
        using var hosts = Adapter(executable: null);

        var connect = await hosts.Connect("box", Token);
        var list = await hosts.List(Token);

        Assert.Equal(("SND-CLI-002", "SND-CLI-002"), (connect.Error.Code, list.Error.Code));
    }
}
