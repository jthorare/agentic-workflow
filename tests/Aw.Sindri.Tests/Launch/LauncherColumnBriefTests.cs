using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A new agent's brief is there before its process starts, for exactly its first message (issue 6858).</summary>
[Lane(TestLane.Integration)]
public sealed class LauncherColumnBriefTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly FakeSessionHost _host = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string BriefFile => Path.Combine(new LauncherOptions(_home.Path).LaunchesDirectory, A.FirstLaunchId.Value + LaunchFiles.BriefSuffix);

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task The_brief_exists_when_the_process_starts_and_names_the_first_message()
    {
        string? atStart = null;
        _host.Starting = _ => atStart = File.Exists(BriefFile) ? File.ReadAllText(BriefFile) : null;

        _ = Assert.IsType<StartedLaunch>(await Start().Launch(Request() with { ColumnBrief = "the brief" }, Token));

        using var written = JsonDocument.Parse(Assert.IsType<string>(atStart));
        var prompt = written.RootElement.GetProperty("prompt").GetString()!;
        Assert.Contains("Fix the \"login\" page", prompt, StringComparison.Ordinal);
        Assert.Contains(prompt, Assert.Single(_host.Started).Argv, StringComparer.Ordinal);
        Assert.Equal("the brief", written.RootElement.GetProperty("context").GetString());
    }

    [Fact]
    public async Task A_start_without_a_brief_takes_an_old_one_away()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(BriefFile)!);
        await File.WriteAllTextAsync(BriefFile, "{}", Token);

        _ = Assert.IsType<StartedLaunch>(await Start().Launch(Request(), Token));

        Assert.False(File.Exists(BriefFile));
    }

    [Fact]
    public async Task A_brief_that_cannot_be_written_leaves_the_agent_starting()
    {
        // why: a folder where the file goes, so the write fails
        _ = Directory.CreateDirectory(Path.Combine(BriefFile, "full"));

        _ = Assert.IsType<StartedLaunch>(await Start().Launch(Request() with { ColumnBrief = "the brief" }, Token));
    }

    private LaunchRequest Request() => A.LaunchRequest().InDirectory(_home.Path).Build() with { Opening = "Fix the \"login\" page" };

    private Launcher Start() => new(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => _host, new FakeTerminalViewer(), new LauncherOptions(_home.Path), new FakeTimeProvider(KnownInstants.Epoch))
    {
        ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
    });
}
