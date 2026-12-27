using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A step's agent a person brings back starts with the step's settings, at a terminal the person can type in.</summary>
[Lane(TestLane.Integration)]
public sealed class LauncherStepSettingsTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly FakeSessionHost _host = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_step_agent_brought_back_by_a_person_has_its_rules_no_first_line_and_stays_open()
    {
        var policy = new StepPolicy(["Bash(git status:*)"], StepPermissionMode.Default, WritablePath: null) { DeniedTools = ["AskUserQuestion"], ResumeHook = true };
        var session = SessionId.From("5e55e55e-0000-4000-8000-000000000001");
        var request = A.LaunchRequest().InDirectory(_home.Path).InWorktree(_home.Path).Unattended(new StepArgs("opus", policy, new StepRef("build", "run_agent"))).Resuming(session).Build() with { ByPerson = true };

        var started = Assert.IsType<StartedLaunch>(await Launcher().Launch(request, Token));

        var argv = Assert.Single(_host.Started).Argv.ToList();
        Assert.Equal(_home.Path, started.Folder);
        Assert.Contains("opus", argv, StringComparer.Ordinal);
        Assert.DoesNotContain("-p", argv, StringComparer.Ordinal);
        Assert.DoesNotContain("--print", argv, StringComparer.Ordinal);
        Assert.DoesNotContain(argv, static a => a.Contains("run_agent", StringComparison.Ordinal));
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(argv[argv.IndexOf("--settings") + 1], Token));
        var permissions = document.RootElement.GetProperty("permissions");
        Assert.Contains("AskUserQuestion", permissions.GetProperty("deny").EnumerateArray().Select(static e => e.GetString()), StringComparer.Ordinal);
        Assert.Contains("Bash(git status:*)", permissions.GetProperty("allow").EnumerateArray().Select(static e => e.GetString()), StringComparer.Ordinal);
        Assert.Equal("resume", document.RootElement.GetProperty("hooks").GetProperty("SessionStart")[0].GetProperty("matcher").GetString());
    }

    [Fact]
    public async Task A_person_never_waits_for_memory()
    {
        var request = A.LaunchRequest().InDirectory(_home.Path).InWorktree(_home.Path).Unattended(new StepArgs(Model: null, Policy: null, new StepRef("build", "run_agent"))).Resuming(SessionId.From("5e55e55e-0000-4000-8000-000000000001")).Build() with { ByPerson = true };
        var full = Launcher(static (_, _) => ValueTask.FromResult<Aw.Kernel.Error?>(Aw.Sindri.Core.SindriErrors.LaunchSessionWait.With("no memory")));

        _ = Assert.IsType<StartedLaunch>(await full.Launch(request, Token));
    }

    private Launcher Launcher(Func<LaunchId, CancellationToken, ValueTask<Aw.Kernel.Error?>>? memory = null)
    {
        var options = new LauncherOptions(_home.Path) { SindriHome = _home.Path };
        return new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => _host, new FakeTerminalViewer(), options, new FakeTimeProvider(KnownInstants.Epoch))
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            MemoryWait = memory ?? (static (_, _) => ValueTask.FromResult<Aw.Kernel.Error?>(null)),
        });
    }
}
