using Aw.Kernel.Testing;
using Aw.Sindri.Features.Missions;
using Aw.Sindri.Host.Missions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Missions;

[Lane(TestLane.Integration)]
public sealed class MissionExampleTests
{
    [Fact]
    public async System.Threading.Tasks.Task Example_packet_imports()
    {
        var root = Path.Combine(RepoRoot(), "tests", "fixtures", "missions", "example");
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(root, f).Replace('\\', '/'), File.ReadAllText, StringComparer.Ordinal);

        var result = await new ImportMissionService(new MissionPlanReader(), new FakeMissionStore())
            .Handle(new("owner/repo", files, MissionPacketFixture.RepoFiles, []), TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
    }

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "AgenticWorkflow.slnx")))
        {
            folder = folder.Parent!;
        }

        return folder.FullName;
    }
}
