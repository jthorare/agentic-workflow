using System.Runtime.Versioning;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: a path that leads out of the repo is refused.</summary>
[Lane(TestLane.Integration), UnsupportedOSPlatform("windows")]
public sealed class WorkshopPathTests : IDisposable
{
    private readonly TempHome _repo = new();
    private readonly TempHome _other = new();

    public void Dispose()
    {
        _repo.Dispose();
        _other.Dispose();
    }

    [Theory]
    [InlineData("dir")]
    [InlineData("settings")]
    public async Task A_step_whose_path_leads_out_of_the_repo_is_refused(string field)
    {
        var inside = Path.Combine(_repo.Path, "inside");
        if (string.Equals(field, "dir", StringComparison.Ordinal))
        {
            _ = Directory.CreateDirectory(inside);
        }
        else
        {
            await File.WriteAllTextAsync(inside, "MODE=x", TestContext.Current.CancellationToken);
        }

        WorkshopRig.Write(_repo.Path, $$"""{ "version": 1, "steps": [ { "name": "api", "kind": "server", "run": ["serve"], "ready": "/", "{{field}}": "place" } ] }""");
        var place = Path.Combine(_repo.Path, "place");

        Assert.False((await Read()).IsError);

        _ = File.CreateSymbolicLink(place, "inside");
        Assert.False((await Read()).IsError);

        File.Delete(place);
        _ = File.CreateSymbolicLink(place, _other.Path);
        var refused = (await Read()).Error;
        Assert.Equal(SindriErrors.WorkshopFileInvalid.Code, refused.Code);
        Assert.Contains("leads out of the repo", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_workshop_file_that_leads_out_of_the_repo_is_refused()
    {
        WorkshopRig.Write(_other.Path, WorkshopRig.File);
        _ = Directory.CreateDirectory(Path.Combine(_repo.Path, ".agentic-workflow"));
        _ = File.CreateSymbolicLink(Path.Combine(_repo.Path, WorkshopPlan.RelativePath), Path.Combine(_other.Path, WorkshopPlan.RelativePath));

        Assert.Equal(SindriErrors.WorkshopFileInvalid.Code, (await Read()).Error.Code);
    }

    [Fact]
    public async Task Only_a_plain_file_is_read()
    {
        _ = Directory.CreateDirectory(Path.Combine(_repo.Path, ".agentic-workflow"));
        using var made = System.Diagnostics.Process.Start("mkfifo", [Path.Combine(_repo.Path, WorkshopPlan.RelativePath)]);
        await made.WaitForExitAsync(TestContext.Current.CancellationToken);

        // why: on a thread of its own, so a read that waits fails the test and doesn't hold it
        var read = await Task.Run(Read, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.WorkshopFileInvalid.Code, read.Error.Code);
    }

    [Fact]
    public void A_path_is_followed_in_the_order_the_system_follows_it()
    {
        var root = RealPath.Normal(_repo.Path);
        var other = RealPath.Normal(_other.Path);
        _ = Directory.CreateDirectory(Path.Combine(other, "deep"));
        _ = File.CreateSymbolicLink(Path.Combine(root, "a"), Path.Combine(other, "deep"));
        _ = File.CreateSymbolicLink(Path.Combine(root, "b"), "a/../c");

        Assert.Equal(Path.Combine(other, "c"), RealPath.Of(Path.Combine(root, "b")));
    }

    [Fact]
    public void A_ring_of_paths_has_no_place()
    {
        _ = File.CreateSymbolicLink(Path.Combine(_repo.Path, "a"), "b");
        _ = File.CreateSymbolicLink(Path.Combine(_repo.Path, "b"), "a");

        Assert.Null(RealPath.Of(Path.Combine(_repo.Path, "a")));
    }

    private async Task<Result<WorkshopPlan>> Read() => await new FileWorkshopFiles().Read(_repo.Path, TestContext.Current.CancellationToken);
}
