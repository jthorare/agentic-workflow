using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Launch;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launching;

/// <summary>What a person finds after bringing a step's agent back: a terminal that answers and stays.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class ResumedStepTerminalTests : IDisposable
{
    private static readonly LaunchId _step = LaunchId.From("LCH-" + new string('0', 31) + "1");
    private static readonly LaunchId _resume = LaunchId.From("LCH-" + new string('0', 31) + "2");
    private static readonly SessionId _session = SessionId.From("0198f2a1-0000-7000-8000-000000000001");

    private readonly PrivateTmux _tmux = new();
    private readonly TempHome _home = new();
    private readonly LauncherRig _rig = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _tmux.Dispose();
        _home.Dispose();
    }

    [Fact]
    public async Task A_person_types_to_the_agent_gets_an_answer_and_the_idle_sweep_leaves_it()
    {
        var wrap = Path.Combine(_tmux.Scratch, "wrap.sh");   // stands in for 'sindri session wrap': runs what follows '--'
        _ = ExecutableScript.Write(wrap, "while [ \"$1\" != -- ]; do shift; done\nshift\nexec \"$@\"\n");
        var agent = Path.Combine(_tmux.Scratch, "claude");   // answers once and leaves when started with -p, else answers each typed line
        _ = ExecutableScript.Write(agent, "for a in \"$@\"; do case \"$a\" in -p|--print) exit 0 ;; esac; done\nwhile read -r line; do echo \"answer to $line\"; done\n");
        var options = new LauncherOptions(_home.Path) { SindriHome = _home.Path, SindriExecutable = wrap };
        _rig.Port = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode with { Bin = agent }]), _ => new TmuxSessionHost(_tmux.Options), new FakeTerminalViewer(), options, new FakeTimeProvider(KnownInstants.Epoch))
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
        });
        _rig.Steps.Folders = (_home.Path, _home.Path);
        await StepRan();

        using (_rig.Caller())
        {
            var asked = new ItemOpenRequested(_resume, A.FirstItemId, LaunchMode.Resume, AgentId.From("claude-code"), "default") { Resumes = _step };
            await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _resume.Value, A.FirstItemId);
            Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick(), p => p.Request.Launch == _resume)), string.Join(' ', _rig.Failures.Select(static f => f.Message)));
        }

        var name = Assert.Single(_rig.Recorded(EventTypes.LaunchStarted).Select(_rig.Payload<LaunchStarted>), s => s.Launch == _resume).Attach[^1].TrimStart('=');
        Assert.Contains("answer to first", await Type(name, "first"), StringComparison.Ordinal);

        // the idle sweep asks this before it reminds or ends a session: the person's session is left alone, the step's own is not
        var sweep = new StepTakeovers(new LaunchViews(_rig.H.Views), instances: null!);
        Assert.True(await sweep.Held(_resume, Token));
        Assert.False(await sweep.Held(_step, Token));
        Assert.Contains("answer to second", await Type(name, "second"), StringComparison.Ordinal);
    }

    private async Task<string> Type(string session, string line)
    {
        _ = _tmux.Run("send-keys", "-t", "=" + session + ":", "-l", line);
        _ = _tmux.Run("send-keys", "-t", "=" + session + ":", "Enter");
        for (var waited = 0; ; waited++)
        {
            var screen = _tmux.Run("capture-pane", "-p", "-t", "=" + session + ":") ?? string.Empty;
            if (screen.Contains("answer to " + line, StringComparison.Ordinal) || waited == 100)
            {
                return screen;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, Token);
        }
    }

    private async Task StepRan()
    {
        await _rig.Boot();
        await _rig.Item();
        _ = await _rig.Tick();
        var started = new LaunchStarted(
            _step, A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), _session, "sindri", new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null),
            ["tmux"], CatalogSource.Builtin, "sha256:a", Instance: null, State: "build")
        {
            Run = "dev@3:1",
            Node = "build",
        };
        await _rig.Append(EventTypes.LaunchStarted, started, "launch.outcome:" + _step.Value, A.FirstItemId);
        await _rig.Append(EventTypes.SessionEnded, new SessionEnded(_step, SessionEndReason.Exit, 0), "session.ended:" + _step.Value, A.FirstItemId);
    }
}
