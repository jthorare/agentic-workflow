using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A tmux on a busy computer, which answers late. A script stands in for it, and the clock is made up, so nothing waits.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class TmuxSlowStartTests : IDisposable
{
    private readonly TempHome _temp = new();

    public void Dispose() => _temp.Dispose();

    // why: 4 s was the limit until a busy Mac took longer than that; the default is the one a launch uses
    [Theory]
    [InlineData("new-session", 4, false)]
    [InlineData("new-session", null, true)]
    [InlineData("-V", null, true)]
    public async Task A_tmux_that_answers_after_six_seconds_starts_the_session(string slow, int? seconds, bool starts)
    {
        var asked = Path.Combine(_temp.Path, "asked");
        var answer = Path.Combine(_temp.Path, "answer");
        var wait = $"{{ : > '{asked}'; while [ ! -f '{answer}' ]; do sleep 0.05; done; }}";
        var tmux = ExecutableScript.Write(Path.Combine(_temp.Path, "tmux"), string.Join(
            '\n',
            "case \"$*\" in",
            $"  -V) {(string.Equals(slow, "-V", StringComparison.Ordinal) ? wait + "; " : string.Empty)}echo 'tmux 3.4' ;;",
            $"  *new-session*) {(string.Equals(slow, "new-session", StringComparison.Ordinal) ? wait : ":")} ;;",
            "  *has-session*|*kill-session*) echo \"can't find session\" >&2; exit 1 ;;",
            "esac",
            string.Empty));
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var host = new TmuxSessionHost(new TmuxHostOptions(tmux, "slow", _temp.Path), clock);
        var session = new HostSession("snd-slow", _temp.Path, ["sleep", "1"], new Dictionary<string, string>(StringComparer.Ordinal));

        var starting = host.Start(session, seconds is { } set ? TimeSpan.FromSeconds(set) : new LauncherOptions(_temp.Path).HostDeadline, TestContext.Current.CancellationToken).AsTask();
        while (!File.Exists(asked) && !starting.IsCompleted)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, TestContext.Current.CancellationToken);
        }

        clock.Advance(TimeSpan.FromSeconds(6));
        await File.WriteAllTextAsync(answer, string.Empty, TestContext.Current.CancellationToken);
        var started = await starting;

        Assert.True(started.IsSuccess == starts, started.IsError ? started.Error.Message : "it started");
    }
}
