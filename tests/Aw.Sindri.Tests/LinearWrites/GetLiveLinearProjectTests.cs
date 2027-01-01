using System.Text.Json;
using Aw.Context.Testing.Linear;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;

namespace Aw.Sindri.Tests.LinearWrites;

/// <summary>GetLiveLinearProject (#5489): the owner or an agent session reads one project as Linear has it now, with Linear's own text; the route fences it for a session.</summary>
[Lane(TestLane.Unit)]
public sealed class GetLiveLinearProjectTests
{
    private const string ProjectId = LinearProjectWriteScenarios.ProjectId;
    private const string Raw = "Read [the plan](https://docs.example/plan) first. <!-- ask Sam -->";

    private readonly SliceHarness _slice = new();
    private readonly InMemoryProfiles _profiles = new();
    private readonly FakeContextLinearProjectWrites _writes = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private LinearScopes Scopes()
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")], Context: JsonDocument.Parse("{}").RootElement.Clone());
        _profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        _ = _profiles.Save(_profiles.Live.Value, Token).AsTask().GetAwaiter().GetResult();
        return new LinearScopes(_profiles, _slice.Callers);
    }

    private ValueTask<Result<LinearProjectWriteView>> Read(string project = ProjectId) =>
        new GetLiveLinearProjectService(_slice.Callers, Scopes(), _writes).Handle(new GetLiveLinearProjectRequest(project), Token);

    [Fact]
    public async Task The_owner_gets_the_project_as_Linear_has_it_now_with_Linears_own_text()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live() with { Description = Raw });
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());

        var result = await Read();

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var live = result.Value;
        Assert.Equal(("linear:project/" + ProjectId, "Sync worker", Raw, LinearProjectWriteScenarios.Joi), (live.Project, live.Name, live.Description, live.LeadId));
        Assert.Equal((new DateOnly(2026, 1, 5), new DateOnly(2026, 2, 27)), (live.StartDate, live.TargetDate));
        Assert.Equal("LiveProject", Assert.Single(_writes.Calls).Method);
    }

    [Fact]
    public async Task A_session_reads_it_too_with_hashes_in_place_of_the_text()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live());
        using var entered = _slice.Callers.Enter(A.Caller().Launched().InRepo("web").Build());

        var result = await Read();

        Assert.Equal((null, null, LinearProjectWriteView.Hash("Sync worker")), (result.Value.Name, result.Value.Description, result.Value.NameSha256));
    }

    [Fact]
    public async Task A_paired_device_reads_the_project_live_with_Linears_own_text()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live() with { Description = Raw });
        var device = DeviceId.From("dev_" + new string('3', 32));
        using var entered = _slice.Callers.Enter(CallerContext.Remote(device, _slice.Ids));

        var result = await Read();

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(("Sync worker", Raw), (result.Value.Name, result.Value.Description));
    }

    [Fact]
    public async Task A_call_with_no_caller_is_refused_before_anything_is_read()
    {
        _writes.SetLive(LinearProjectWriteScenarios.Live() with { Description = Raw });

        var result = await Read();

        Assert.Equal("SND-AUTH-002", result.Error.Code);
        Assert.Empty(_writes.Calls);
    }

    [Fact]
    public async Task A_project_Linear_has_not_in_the_teams_is_005()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());

        var result = await Read();

        Assert.Equal("SND-LINEAR-005", result.Error.Code);
    }
}
