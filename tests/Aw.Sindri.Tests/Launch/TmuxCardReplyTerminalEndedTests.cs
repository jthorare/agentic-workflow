using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// A card message is not typed into the session of an agent that has ended (issue 6675): its wrap, and so its pane, stays alive until the exit is reported to the next start, against a
/// made-up `tmux` that takes every input.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class TmuxCardReplyTerminalEndedTests : IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Log => Path.Combine(_home.Path, "calls");

    private TmuxCardReplyTerminal Terminal()
    {
        var script = Path.Combine(_home.Path, "fake-tmux");
        string[] lines =
        [
            $"""printf '%s\n' "$*" >> '{Log}'""",
            """case " $* " in""",
            """  *" display-message "*) echo '0 0';;""",
            "esac",
            "",
        ];
        _ = ExecutableScript.Write(script, string.Join('\n', lines));
        return new TmuxCardReplyTerminal(new TmuxSessionHost(new TmuxHostOptions(script, "sindri-launch")), _home.Path);
    }

    private void WriteEnd()
    {
        var file = LaunchEndFile.PathFor(_home.Path, A.FirstLaunchId);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, LaunchEndFile.Exited);
    }

    [Fact]
    public async Task A_session_whose_agent_has_ended_is_not_ready_and_gets_no_text()
    {
        var terminal = Terminal();
        WriteEnd();

        var ready = await terminal.Ready(A.FirstLaunchId, Token);
        var sent = await terminal.Send(A.FirstLaunchId, "a card's message", Token);

        Assert.False(ready);
        Assert.Equal(CardReplySend.Refused, sent);   // refused means that nothing was typed, so the message stays waiting
        Assert.False(File.Exists(Log));   // tmux was not even asked
    }

    [Fact]
    public async Task A_session_with_no_end_written_down_is_asked_as_before()
    {
        var terminal = Terminal();

        Assert.True(await terminal.Ready(A.FirstLaunchId, Token));
        Assert.Contains("display-message", await File.ReadAllTextAsync(Log, Token), StringComparison.Ordinal);
    }
}
