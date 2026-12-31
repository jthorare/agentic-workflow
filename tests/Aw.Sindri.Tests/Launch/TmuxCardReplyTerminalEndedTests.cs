using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.TerminalDelivery;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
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

    private TmuxCardReplyTerminal Terminal(string answer = "0 0", string exit = "0")
    {
        var script = Path.Combine(_home.Path, "fake-tmux");
        string[] lines =
        [
            $"""printf '%s\n' "$*" >> '{Log}'""",
            """case " $* " in""",
            $"""  *" display-message "*) echo '{answer}' >&{(string.Equals(exit, "0", StringComparison.Ordinal) ? "1" : "2")}; exit {exit};;""",
            "esac",
            "",
        ];
        _ = ExecutableScript.Write(script, string.Join('\n', lines));
        return new TmuxCardReplyTerminal(new TmuxSessionHost(new TmuxHostOptions(script, "sindri-launch")), _home.Path, new FakeLaunchFiles());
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

        var input = await terminal.Input(A.FirstLaunchId, Token);
        var sent = await terminal.Send(A.FirstLaunchId, "a card's message", Token);

        Assert.False(await terminal.HasIdlePrompt(A.FirstLaunchId, AgentId.From("codex"), Token));
        Assert.Equal(TerminalInput.Ended, input);
        Assert.Equal(CardReplySend.Refused, sent);   // refused means that nothing was typed, so the message stays waiting
        Assert.False(File.Exists(Log));   // tmux was not even asked
    }

    [Fact]
    public async Task A_session_with_no_end_written_down_is_asked_as_before()
    {
        var terminal = Terminal();

        Assert.Equal(TerminalInput.Ready, await terminal.Input(A.FirstLaunchId, Token));
        Assert.Contains("display-message", await File.ReadAllTextAsync(Log, Token), StringComparison.Ordinal);
    }

    // the answers of tmux 3.4: fields are empty, with exit code 0, when the session does not exist; with no server at all it complains and exits with 1
    [Theory]
    [InlineData("1 0", "0", TerminalInput.Scrolled)]
    [InlineData("0 1", "0", TerminalInput.Ended)]
    [InlineData("1 1", "0", TerminalInput.Ended)]
    [InlineData(" ", "0", TerminalInput.Missing)]
    [InlineData("no server running on /tmp/tmux-1000/sindri-launch", "1", TerminalInput.Missing)]
    [InlineData("error connecting to /tmp/tmux-1000/sindri-launch (No such file or directory)", "1", TerminalInput.Missing)]
    [InlineData("error connecting to /tmp/tmux-1000/sindri-launch (Permission denied)", "1", TerminalInput.Unknown)]
    [InlineData("server exited unexpectedly", "1", TerminalInput.Unknown)]
    public async Task A_terminal_that_takes_no_line_says_why(string answer, string exit, TerminalInput expected) =>
        Assert.Equal(expected, await Terminal(answer, exit).Input(A.FirstLaunchId, Token));
}
