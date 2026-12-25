using Aw.Context.Core.Engine;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Testing.Engine;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.LinearIssues;

/// <summary>A board's sub-issues are read as the caller sees them, dated by the last sync that did not fail (#6090).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardSubtaskReaderTests
{
    private static readonly LinearSubtask _child = new("ENG-1", "ENG-2", "Refund button", "completed", "Done");

    private readonly SliceHarness _slice = new();
    private readonly InMemoryProfiles _profiles = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_session_reads_under_its_own_repo_and_the_time_is_the_last_good_sync()
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")]);
        _profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        _ = await _profiles.Save(_profiles.Live.Value, Token);
        using var entered = _slice.Callers.Enter(A.Caller().InRepo("web").Build());
        ContextCaller? asked = null;
        var lastGood = KnownInstants.Epoch.AddHours(-5);
        var feed = new SourceProgress(SourceId.From("linear"), Phase: null, KnownInstants.Epoch, "SND-INDEX-401", Usable: true, Complete: true, LastCommit: lastGood);
        var engine = FakeContextEngine.WithSubtasks(
            (_, scope) =>
            {
                asked = scope.Caller;
                return Results.Success<IReadOnlyList<LinearSubtask>>([_child]);
            },
            feed);

        var read = await new ContextBoardSubtaskReader(new LinearScopes(_profiles, _slice.Callers), engine).Read(["ENG-1"], Token);

        Assert.True(read.IsSuccess);
        Assert.Equal((ContextCallerKind.Session, "web"), (asked!.Kind, asked.Repo?.Value));
        Assert.Equal((lastGood, "ENG-2"), (read.Value.ReadAt, Assert.Single(read.Value.Subtasks).IssueKey));
    }
}
