using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The terminal of a failed launch on a real tmux server of its own: what it shows comes back as plain, scrubbed lines (issue 6168).</summary>
public sealed class TmuxLaunchTerminalTests : IAsyncDisposable
{
    private readonly TmuxSessionHost _host = new(new TmuxHostOptions(Socket: "aw-test-tail-" + RealTime.NewGuid().ToString("N")[..8]));
    private readonly LaunchId _launch = LaunchId.From("LCH-" + new string('a', 32));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Name => LaunchSessionName.For(_launch);

    public async ValueTask DisposeAsync() => _ = await _host.Stop(new HostRef(HostKind.Tmux, Name), CancellationToken.None);

    [Fact, Trait("Lane", "integration")]
    public async Task The_tail_is_plain_text_with_the_secret_scrubbed()
    {
        var token = "ghp_" + new string('a', 36);
        var script = $"printf '\\033[31merror: bad key {token}\\033[0m\\n'; sleep 30";
        var started = await _host.Start(new HostSession(Name, Path.GetTempPath(), ["sh", "-c", script], new Dictionary<string, string>(StringComparer.Ordinal)), TimeSpan.FromSeconds(10), Token);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : null);
        var terminal = new TmuxLaunchTerminal(_host);

        string? tail = null;
        for (var i = 0; i < 100 && tail is null; i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
            tail = await terminal.Tail(_launch, Token);
        }

        Assert.NotNull(tail);
        Assert.StartsWith("error: bad key ", tail, StringComparison.Ordinal);
        Assert.DoesNotContain(token, tail, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', tail);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_secret_wrapped_across_the_edge_of_what_is_read_never_shows_its_tail()
    {
        // At 80 by 24, a capture of the last 40 rows of history starts at the second row of the first line: inside the token, past the prefix the redactor knows it by.
        var token = "ghp_" + new string('b', 36);
        var script = $"printf '%070d{token}\\n' 0; i=0; while [ $i -lt 20 ]; do printf '%0200d\\n' $i; i=$((i+1)); done; printf 'one\\nEND\\n'; sleep 30";
        var started = await _host.Start(new HostSession(Name, Path.GetTempPath(), ["sh", "-c", script], new Dictionary<string, string>(StringComparer.Ordinal)) { Size = new HostSize(80, 24) },
            TimeSpan.FromSeconds(10), Token);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : null);
        var terminal = new TmuxLaunchTerminal(_host);

        string? tail = null;
        for (var i = 0; i < 100 && tail?.EndsWith("END", StringComparison.Ordinal) != true; i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
            tail = await terminal.Tail(_launch, Token);
        }

        Assert.EndsWith("END", tail, StringComparison.Ordinal);
        Assert.DoesNotContain("bbbbbbbbbb", tail, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_launch_with_no_session_has_no_tail() => Assert.Null(await new TmuxLaunchTerminal(_host).Tail(_launch, Token));
}
