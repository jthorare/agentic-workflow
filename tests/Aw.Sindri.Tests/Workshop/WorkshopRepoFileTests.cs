using Aw.Kernel.Testing;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Tests.Library;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: the workshop file of this repo, started for real.</summary>
[Lane(TestLane.Integration)]
public sealed class WorkshopRepoFileTests
{
    [Fact]
    public async Task The_workshop_file_of_this_repo_starts_a_page()
    {
        var root = new FileWorkshopFiles().Normal(LibraryValidateTests.RepoRoot());
        var plan = (await new FileWorkshopFiles().Read(root, TestContext.Current.CancellationToken)).Value;
        var approved = ApprovedWorkshop.Of(new WorkshopTarget("demo", root, root), plan, new WorkshopOrigin(Commit: null, Doubt: null), new WorkshopApproval("demo", root, plan.Hash, DateTimeOffset.UnixEpoch, "human:cli")).Value;
        await using var rig = new RunnerRig();
        var runner = rig.Runner();

        var ready = await RunnerRig.Until(runner, runner.Start(approved).Value.Id, WorkshopRunState.Ready);

        using var client = new HttpClient();
        Assert.Contains("<title>How Sindri Works</title>", await client.GetStringAsync(new Uri(ready.Url!), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }
}
