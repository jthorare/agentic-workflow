using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>What the git of a detached add, and so a hook it runs, gets from Sindri: an input that has ended, and no TMUX of whoever started Sindri.</summary>
[Collection(ProcessEnvironment.Name)]
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class WorktreeAddEnvironmentTests : IDisposable
{
    private readonly TempHome _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task A_detached_add_gets_an_ended_input_and_no_TMUX()
    {
        _ = Directory.CreateDirectory(_temp.Path);
        var seen = Path.Combine(_temp.Path, "seen");
        var git = ExecutableScript.Write(Path.Combine(_temp.Path, "git"), $"input=inherited\n[ -p /dev/stdin ] && cat > /dev/null && input=ended\nprintf '%s %s' \"$input\" \"${{TMUX-none}}\" > '{seen}'\n");
        var before = Environment.GetEnvironmentVariable("TMUX");
        Environment.SetEnvironmentVariable("TMUX", "/tmp/tmux-1000/leaked,1,0");
        try
        {
            _ = await WorktreeAdd.Detached(git, _temp.Path, Path.Combine(_temp.Path, "tree"), start: null, TestContext.Current.CancellationToken);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TMUX", before);
        }

        Assert.Equal("ended none", await File.ReadAllTextAsync(seen, TestContext.Current.CancellationToken));
    }
}
