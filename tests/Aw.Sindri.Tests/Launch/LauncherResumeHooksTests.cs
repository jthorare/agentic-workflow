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

/// <summary>A resumed session is a person's own, and reports its turns so that a waiting message can wait for one to end (issue 6682).</summary>
[Lane(TestLane.Integration)]
public sealed class LauncherResumeHooksTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly FakeSessionHost _host = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_resumed_session_gets_the_turn_hooks_and_no_permission_rules()
    {
        var (launcher, files) = Start();

        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(A.LaunchRequest().InDirectory(_home.Path).Build() with { Mode = LaunchMode.Resume, Resume = SessionId.From("5e55e55e-0000-4000-8000-000000000001") }, Token));

        var argv = Assert.Single(_host.Started).Argv.ToList();
        var settings = argv.IndexOf("--settings");
        Assert.True(settings >= 0);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(argv[settings + 1], Token));
        Assert.False(document.RootElement.TryGetProperty("permissions", out _));
        var hooks = document.RootElement.GetProperty("hooks");
        Assert.Equal("resume", hooks.GetProperty("SessionStart")[0].GetProperty("matcher").GetString());
        Assert.True(hooks.TryGetProperty("Stop", out _));
        Assert.True(files.ReportsTurnEnds(A.FirstLaunchId));
        var onAnyStart = hooks.GetProperty("SessionStart").EnumerateArray().Where(static g => !g.TryGetProperty("matcher", out _)).ToList();
        Assert.Contains(".started", Assert.Single(onAnyStart).GetProperty("hooks")[0].GetProperty("command").GetString(), StringComparison.Ordinal);
    }

    // why: the one hook lets Sindri hear that the session started; it reports no turns
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_session_a_person_opens_fresh_gets_only_the_start_hook()
    {
        var (launcher, files) = Start();

        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(A.LaunchRequest().InDirectory(_home.Path).Build(), Token));

        var argv = Assert.Single(_host.Started).Argv.ToList();
        var settings = argv.IndexOf("--settings");
        Assert.True(settings >= 0);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(argv[settings + 1], Token));
        var hooks = Assert.Single(document.RootElement.GetProperty("hooks").EnumerateObject().ToList());
        Assert.Equal("SessionStart", hooks.Name);
        Assert.Contains(".started", hooks.Value[0].GetProperty("hooks")[0].GetProperty("command").GetString(), StringComparison.Ordinal);
        Assert.False(files.Started(A.FirstLaunchId));   // nothing is typed into it until that hook ran
        Assert.False(files.ReportsTurnEnds(A.FirstLaunchId));
    }

    [Fact]
    public async Task A_session_whose_start_hook_cannot_be_written_starts_and_is_still_waited_for()
    {
        var (launcher, files) = Start();
        // why: a directory where the settings file goes, so the write fails
        _ = Directory.CreateDirectory(Path.Combine(new LauncherOptions(_home.Path).PolicyDirectory, A.FirstLaunchId.Value + ".start.json"));

        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(A.LaunchRequest().InDirectory(_home.Path).Build(), Token));

        Assert.DoesNotContain("--settings", Assert.Single(_host.Started).Argv, StringComparer.Ordinal);
        Assert.False(files.Started(A.FirstLaunchId));
    }

    private (Launcher Launcher, LaunchFileStore Files) Start()
    {
        var options = new LauncherOptions(_home.Path);
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => _host, new FakeTerminalViewer(), options, new FakeTimeProvider(KnownInstants.Epoch))
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
        });
        return (launcher, new LaunchFileStore(options));
    }
}
