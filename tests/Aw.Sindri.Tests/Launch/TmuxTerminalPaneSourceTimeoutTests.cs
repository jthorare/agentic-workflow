using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A tmux that takes longer than the call budget says nothing about the pane, so the answer is SND-AGENT-020 and not "gone" (#6261).</summary>
public sealed class TmuxTerminalPaneSourceTimeoutTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("aw-slow-tmux").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact, Trait("Lane", "integration")]
    public async Task A_tmux_call_that_takes_too_long_does_not_say_the_session_is_gone()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the stand-in for tmux is a shell script");
        var slow = Path.Combine(_directory, "tmux");
        await File.WriteAllTextAsync(slow, "#!/bin/sh\nexec sleep 30\n", TestContext.Current.CancellationToken);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(slow, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        using var source = new TmuxTerminalPaneSource(new TmuxHostOptions(slow), new Target(), clients: 0);

        var opened = await source.Open(new SessionRef(AgentId.From("claude-code"), SessionId.From("work")), size: null, TestContext.Current.CancellationToken);

        Assert.Equal("SND-AGENT-020", opened.Match(static _ => string.Empty, static error => error.Code));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_tmux_that_could_not_be_started_does_not_say_the_session_is_gone()
    {
        using var source = new TmuxTerminalPaneSource(new TmuxHostOptions(Path.Combine(_directory, "no-such-tmux")), new Target(), clients: 0);

        var opened = await source.Open(new SessionRef(AgentId.From("claude-code"), SessionId.From("work")), size: null, TestContext.Current.CancellationToken);

        Assert.Equal("SND-AGENT-020", opened.Match(static _ => string.Empty, static error => error.Code));
    }

    private sealed class Target : ITerminalPaneLocator
    {
        public ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<TerminalTarget>>(new TerminalTarget("sindri-launch", SocketIsPath: false, "work", "work", Foreign: false));
    }
}
