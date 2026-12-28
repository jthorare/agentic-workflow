using Aw.Context.Core.Engine;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Features.WriteLinear;

namespace Aw.Context.Tests.WriteLinear;

[Trait("Lane", "unit")]
public sealed class UnconfiguredContextLinearProjectWritesTests
{
    private static readonly ExternalId _project = ExternalId.From("project-1");
    private static readonly LinearClientId _clientId = LinearClientId.Parse("0f8fad5b-d9cb-469f-a165-70867728950e").Value;

    private static ContextScope Scope(ContextCallerKind kind) =>
        new(Settings: null, [], new ContextCaller(kind, kind == ContextCallerKind.Session ? ContextRepoName.From("split-panes") : null, ContextClient.Cli));

    [Theory]
    [InlineData(ContextCallerKind.Session, "SND-CONTEXT-020")]
    [InlineData(ContextCallerKind.Human, "SND-CONTEXT-004")]
    public async Task A_session_is_refused_and_a_human_is_told_no_write_client_is_wired(ContextCallerKind kind, string code)
    {
        var writes = new UnconfiguredContextLinearProjectWrites();
        var ct = TestContext.Current.CancellationToken;

        Assert.Equal(code, (await writes.LiveProject(_project, Scope(kind), ct)).Error.Code);
        Assert.Equal(code, (await writes.TeamProjects("ENG", Scope(kind), ct)).Error.Code);
        Assert.Equal(code, writes.AsStored(new LinearProjectView(_project, "Q3", Description: null, Url: null, State: null, LeadId: null, StartDate: null, TargetDate: null, [], default), Scope(kind)).Error.Code);
        Assert.Equal(code, (await writes.CreateProject(new LinearProjectDraft("Q3", [ExternalId.From("t")]), _clientId, Scope(kind), ct)).Error.Code);
        Assert.Equal(code, (await writes.ChangeProject(_project, new LinearProjectChange(Name: LinearFieldChange.Set("Q4")), Scope(kind), ct)).Error.Code);
        Assert.Equal(code, (await writes.PostProjectUpdate(_project, new LinearProjectUpdateDraft("onTrack", "Fine", _clientId), Scope(kind), ct)).Error.Code);
    }
}
