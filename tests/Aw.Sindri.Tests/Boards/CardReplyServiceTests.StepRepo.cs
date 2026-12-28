using System.Text.Json.Nodes;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Boards;

// why: a board workflow writes a step's repo as a reference, and the card named the reference instead of the repo (issue 7132)
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData("""{"repo":"app","prompt":"go"}""", null)]
    [InlineData("""{"repo":"nowhere","prompt":"go"}""", "'nowhere' isn't in Sindri's settings")]
    [InlineData("""{"repo":"app","readOnlyRepos":["nowhere"],"prompt":"go"}""", "'nowhere' isn't in Sindri's settings")]
    [InlineData("""{"repo":"web","prompt":"go"}""", "The folder /work/web is missing")]
    [InlineData("""{"truncated":true,"bytes":70000,"head":"{"}""", null)]   // an input over 64 KB: the launch still reads the repo
    [InlineData("\"[blocked by the redactor]\"", null)]
    [InlineData(null, null)]
    public async Task A_steps_repo_from_an_earlier_step_is_read_as_the_run_filled_it_in(string? input, string? says)
    {
        var told = await Gate(new JsonObject { ["repo"] = "{{route.result.repo}}", ["readOnlyRepos"] = new JsonArray("{{route.result.reads}}"), ["prompt"] = "go" }, (0, input));

        Assert.DoesNotContain("{{", told ?? string.Empty, StringComparison.Ordinal);
        if (says is null)
        {
            Assert.Null(told);
        }
        else
        {
            Assert.Contains(says, told, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_loops_step_is_held_for_the_repo_of_its_own_item()
    {
        var told = await Gate(new JsonObject { ["repo"] = "{{item}}", ["prompt"] = "go" }, (1, """{"repo":"app","prompt":"go"}"""), (2, """{"repo":"nowhere","prompt":"go"}"""));

        Assert.Contains("'nowhere' isn't in Sindri's settings", told, StringComparison.Ordinal);
    }

    // what the card says holds back the step's agent, whose launch was for the last of the items; null when nothing does
    private async Task<string?> Gate(JsonObject written, params (int Item, string? Input)[] recorded)
    {
        var slice = (await World.Start(_home.Path)).Slice;
        var workflows = new InMemoryWorkflowStore(slice.Clock);
        var runs = new InMemoryWorkflowRunStore(slice.Clock);
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("app", "/work/app"), new RepoEntry("web", "/work/web")]);
        _ = await slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
        await Recorded(workflows, runs, written);
        foreach (var (item, input) in recorded)
        {
            _ = (await runs.RecordNodeRun(new NodeRun(WorkflowRunId.From("dev@3:1"), NodeId.From("build"), item, NodeRunStatus.Succeeded, input, Output: "{}", Truncated: false, Error: null, Usage: null), Token)).Value;
        }

        var row = Ended(SessionEndReason.Exit) with { Step = new LaunchStep(Instance: null, State: null, Attempt: null, "dev@3:1", "build") { LoopItem = recorded[^1].Item } };
        var views = new Launches();
        views.Rows.Add(row);

        var told = await new CardResumeGate(views, slice.Profiles, runs, workflows, Checkouts("folderGone")).Blocks(row, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        return told.Value?.Note;
    }
}
