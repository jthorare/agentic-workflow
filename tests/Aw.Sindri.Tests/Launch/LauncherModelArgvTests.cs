using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Workflow.Effects;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Launcher.Prepare forwards an attended launch's model into the process argv, and changes nothing when none is set (issue 5696).</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LauncherModelArgvTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("aw-lch-model-").FullName;
    private readonly FakeSessionHost _host = new();
    private TempGitRepo? _repo;

    public void Dispose()
    {
        Directory.Delete(_dir, recursive: true);
        _repo?.Dispose();
    }

    [Fact]
    public async Task Attended_launch_with_a_model_passes_it_to_the_agent_argv()
    {
        var argv = await Launch(AgentEntries.Codex, model: "gpt-5.4");

        var at = argv.ToList().IndexOf("-m");
        Assert.True(at >= 0 && at + 1 < argv.Count, string.Join(' ', argv));
        Assert.Equal("gpt-5.4", argv[at + 1]);
    }

    [Fact]
    public async Task Attended_launch_without_a_model_omits_the_model_flag()
    {
        var argv = await Launch(AgentEntries.Codex, model: null);

        Assert.DoesNotContain("-m", argv, StringComparer.Ordinal);
        Assert.DoesNotContain("-c", argv, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Attended_launch_with_an_effort_passes_it_to_the_agent_argv()
    {
        var argv = await Launch(AgentEntries.Codex, model: "gpt-5.4", effort: "high");

        var at = argv.ToList().IndexOf("-c");
        Assert.True(at >= 0 && at + 1 < argv.Count, string.Join(' ', argv));
        Assert.Equal("model_reasoning_effort=\"high\"", argv[at + 1]);
        Assert.DoesNotContain("--effort", argv, StringComparer.Ordinal);
    }

    private async Task<IReadOnlyList<string>> Launch(AgentEntry entry, string? model, string? effort = null)
    {
        _repo = await TempGitRepo.Create();
        _ = await _repo.Git("config", "core.hooksPath", Path.Combine(_repo.Path, ".git", "hooks"));
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([entry]), _ => _host, new FakeTerminalViewer(), new LauncherOptions(Path.Combine(_dir, "home")) { SindriHome = Path.Combine(_dir, "sindri") }, new FakeTimeProvider(KnownInstants.Epoch))
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            McpFor = static (_, _) => ValueTask.FromResult<McpTarget?>(null),
        });
        var request = A.LaunchRequest().WithAgent(entry.Id).InDirectory(_repo.Path).Build() with { Model = model, Effort = effort };
        var result = await launcher.Launch(request, TestContext.Current.CancellationToken);
        Assert.True(result is StartedLaunch, result.ToString());
        return [.. Assert.Single(_host.Started).Argv.SkipWhile(a => !string.Equals(a, entry.Bin, StringComparison.Ordinal))];
    }
}
