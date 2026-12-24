using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Meta;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.HomeLanes;

/// <summary>
/// Filesystem-touching paths of <see cref="AwMetaGateRunner"/>: tilde and symlink repo canonicalization via RealPath.Normal,
/// and the Directory.Exists diagnostic when the profile's repo directory is absent. Kept in the integration lane (no disk I/O in unit).
/// </summary>
[Lane(TestLane.Integration)]
public sealed class MetaGateRunBridgeFileSystemTests
{
    private const string GatePass = """
        {"gate":{"pr":42,"head":"abc1234","main":"def5678","scopes":[],"steps":[{"name":"build","verdict":"Pass","log":"/logs/build.log","reruns":[]}],"verdict":"Pass","at":"2026-12-16T09:00:00Z","run":3,"tree":null,"stack":[]}}
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static MetaGateAsk Ask(MetaGateAction action) => new(WorkflowRunId.From("wf@1:1"), "web", 42, action, Team: null);

    private static string Teams(string name, string repo) => new JsonObject
    {
        ["teams"] = new JsonArray(new JsonObject
        {
            ["name"] = name,
            ["layout"] = "named",
            ["repo"] = repo,
            ["lanes"] = new JsonArray("boards"),
            ["metaSession"] = null,
            ["live"] = true,
            ["selected"] = false,
        }),
    }.ToJsonString();

    [Fact]
    public async Task Tilde_and_symlinked_repo_paths_match_team_list_through_RealPath()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var tildeProfiles = new InMemoryProfiles
        {
            Live = new LoadedProfile(new SindriProfile(1, "owner", Repos: [new RepoEntry("web", "~/repos/web")]), ProfileHash.From(new string('a', 64)), "/p.yaml"),
        };
        var tildeTeams = Teams("aw-tilde", Path.Combine(home, "repos", "web"));
        var tildeTool = new FakeToolRunner((_, args) => new ToolRun(ToolOutcome.Exited, 0, args[0] == "team-list" ? tildeTeams : GatePass));

        var tildeVerdict = (await new AwMetaGateRunner(tildeTool, tildeProfiles, static _ => null).Run(Ask(MetaGateAction.Gate), Token)).Value;

        Assert.Equal(MetaGateOutcome.Passed, tildeVerdict.Outcome);
        Assert.Equal("aw-tilde", tildeVerdict.Team);

        var root = Path.Combine(Path.GetTempPath(), "aw-meta-symlink-" + RealTime.NewGuid().ToString("N"));
        var realDir = Path.Combine(root, "real-web");
        var linkDir = Path.Combine(root, "link-web");
        Directory.CreateDirectory(realDir);
        try
        {
            _ = Directory.CreateSymbolicLink(linkDir, realDir);
            var linkProfiles = new InMemoryProfiles
            {
                Live = new LoadedProfile(new SindriProfile(1, "owner", Repos: [new RepoEntry("web", realDir)]), ProfileHash.From(new string('a', 64)), "/p.yaml"),
            };
            var linkTeams = Teams("aw-link", linkDir);
            var linkTool = new FakeToolRunner((_, args) => new ToolRun(ToolOutcome.Exited, 0, args[0] == "team-list" ? linkTeams : GatePass));

            var linkVerdict = (await new AwMetaGateRunner(linkTool, linkProfiles, static _ => null).Run(Ask(MetaGateAction.Gate), Token)).Value;

            Assert.Equal(MetaGateOutcome.Passed, linkVerdict.Outcome);
            Assert.Equal("aw-link", linkVerdict.Team);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_repo_directory_names_the_folder_instead_of_claiming_aw_meta_went_missing()
    {
        var missing = Path.Combine(Path.GetTempPath(), "aw-meta-missing-" + RealTime.NewGuid().ToString("N"));
        var profiles = new InMemoryProfiles
        {
            Live = new LoadedProfile(new SindriProfile(1, "owner", Repos: [new RepoEntry("web", missing)]), ProfileHash.From(new string('a', 64)), "/p.yaml"),
        };
        var teams = Teams("aw-dec16", missing);
        var tool = new FakeToolRunner((_, args) => args[0] == "team-list" ? new ToolRun(ToolOutcome.Exited, 0, teams) : ToolRun.Missing);

        var result = await new AwMetaGateRunner(tool, profiles, static _ => null).Run(Ask(MetaGateAction.Gate), Token);

        Assert.True(result.IsError);
        Assert.Contains("does not exist", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(missing, result.Error.Message, StringComparison.Ordinal);
    }
}
