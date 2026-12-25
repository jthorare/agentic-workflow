using System.Text.Json;
using Aw.Context.Core.Sources;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.LinearReads;

namespace Aw.Sindri.Tests.LinearIssues;

/// <summary>The issue facts hand every filter to Context (issue 5257), so the store narrows before it pages.</summary>
[Lane(TestLane.Unit)]
public sealed class ContextLinearIssueFilterTests
{
    private const string State = "00000000-0000-4000-8000-000000000053";
    private const string Label = "00000000-0000-4000-8000-0000000000d1";
    private const string Initiative = "00000000-0000-4000-8000-000000000071";

    private static readonly LinearIssueFactsFilter _everyTeam = new(Team: null, Assignee: null, StateTypes: null, Project: null, Cycle: null, Limit: 200);

    private readonly SliceHarness _slice = new();
    private readonly LinearEngineProxy _engine = LinearEngineProxy.Create();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<LinearIssueFactsPage> Ask(LinearIssueFactsFilter filter)
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")], Context: JsonDocument.Parse("{}").RootElement.Clone());
        _slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        var result = await new ContextLinearIssueFacts(new LinearScopes(_slice.Profiles, _slice.Callers), _engine.Proxy).Issues(filter, after: null, Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        return result.Value;
    }

    [Fact]
    public async Task State_priority_label_and_initiative_reach_contexts_filter()
    {
        _ = await Ask(_everyTeam with { State = State, Priority = 0, Label = Label, Initiative = Initiative });

        var asked = Assert.Single(_engine.AskedIssues);
        Expect.Equal((ExternalId.From(State), 0, ExternalId.From(Label), ExternalId.From(Initiative)), (asked.State!.Value, asked.Priority!.Value, asked.Label!.Value, asked.Initiative!.Value));
    }

    [Fact]
    public async Task Filters_nobody_set_stay_unset()
    {
        _ = await Ask(_everyTeam);

        var asked = Assert.Single(_engine.AskedIssues);
        Assert.Null(asked.State);
        Assert.Null(asked.Priority);
        Assert.Null(asked.Label);
        Assert.Null(asked.Initiative);
    }

    [Theory]
    [InlineData("state")]
    [InlineData("label")]
    [InlineData("initiative")]
    public async Task Text_that_cannot_be_an_id_matches_nothing(string filter)
    {
        const string NotAnId = "a\nb";

        var page = await Ask(filter switch
        {
            "state" => _everyTeam with { State = NotAnId },
            "label" => _everyTeam with { Label = NotAnId },
            _ => _everyTeam with { Initiative = NotAnId },
        });

        Assert.Empty(page.Issues);
        Assert.Empty(_engine.AskedIssues);
    }
}
