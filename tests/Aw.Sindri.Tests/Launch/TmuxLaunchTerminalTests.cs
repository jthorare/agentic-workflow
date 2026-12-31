using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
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

    [Theory, Trait("Lane", "integration")]
    [InlineData(true, 2000)]   // the alternate screen keeps no history of its own, whatever the normal screen has behind it
    [InlineData(false, 0)]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_wrapped_secret_whose_start_left_a_screen_with_no_history_never_shows_its_tail(bool alternateScreen, int historyLimit)
    {
        using var tmux = new PrivateTmux();
        Assert.NotNull(tmux.Run("new-session", "-d", "-s", "spare", "sleep", "600"));
        Assert.NotNull(tmux.Run("set-option", "-g", "history-limit", historyLimit.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var host = new TmuxSessionHost(tmux.Options);
        var token = "ghp_" + new string('c', 36);
        var enter = alternateScreen ? "i=0; while [ $i -lt 30 ]; do echo before$i; i=$((i+1)); done; printf '\\033[?1049h\\033[H'; " : string.Empty;
        // 25 rows on a screen of 24: the first one, with the token's prefix, is gone.
        var script = $"{enter}printf '%070d{token}\\n' 0; i=0; while [ $i -lt 22 ]; do echo row$i; i=$((i+1)); done; printf END; sleep 30";
        var started = await host.Start(new HostSession(Name, Path.GetTempPath(), ["sh", "-c", script], new Dictionary<string, string>(StringComparer.Ordinal)) { Size = new HostSize(80, 24) },
            TimeSpan.FromSeconds(10), Token);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : null);
        var terminal = new TmuxLaunchTerminal(host);

        string? tail = null;
        for (var i = 0; i < 100 && tail?.EndsWith("END", StringComparison.Ordinal) != true; i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
            tail = await terminal.Tail(_launch, Token);
        }

        Assert.EndsWith("END", tail, StringComparison.Ordinal);
        Assert.DoesNotContain("cccccccccc", tail, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_cut_tail_with_only_blank_rows_below_it_is_not_shown()
    {
        var token = "ghp_" + new string('d', 36);
        var printed = Path.Combine(Path.GetTempPath(), "aw-tail-" + RealTime.NewGuid().ToString("N"));
        // One row scrolls off the alternate screen: what is left is the rest of the token's line, and nothing under it.
        var script = $"printf '\\033[?1049h\\033[H%070d{token}\\n' 0; i=0; while [ $i -lt 22 ]; do echo; i=$((i+1)); done; : > '{printed}'; sleep 30";
        var started = await _host.Start(new HostSession(Name, Path.GetTempPath(), ["sh", "-c", script], new Dictionary<string, string>(StringComparer.Ordinal)) { Size = new HostSize(80, 24) },
            TimeSpan.FromSeconds(10), Token);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : null);
        for (var i = 0; i < 100 && !File.Exists(printed); i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
        }

        Assert.True(File.Exists(printed));
        File.Delete(printed);
        await Task.Delay(TimeSpan.FromMilliseconds(500), Token);   // tmux reads the pane after the script wrote it

        var tail = await new TmuxLaunchTerminal(_host).Tail(_launch, Token);

        Assert.DoesNotContain("dddddddddd", tail ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_launch_with_no_session_has_no_tail() => Assert.Null(await new TmuxLaunchTerminal(_host).Tail(_launch, Token));
}
