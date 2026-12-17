using Aw.Context.Core;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Features.GetLinearWorkspaceLookups;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.LinearReads;

/// <summary>GET /sindri/linear/lookups (issue 5257): the choices of every Linear filter at once, whatever issues are listed.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearWorkspaceLookupsServiceTests
{
    private readonly SliceHarness _slice = new();
    private readonly FakeLinearSideFacts _facts = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private GetLinearWorkspaceLookupsService Service() => new(_facts, _slice.Callers);

    [Fact]
    public async Task The_owner_gets_the_stored_choices_with_the_parts_that_failed()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        var stored = new LinearWorkspaceLookupsResponse(Connected: true, new LinearPerson("u1", "Joi Example"), new LinearWorkspaceRef("acme"), KnownInstants.Epoch,
            [], [new LinearProjectOption("p1", "Roadmap", ["t1"], LeadUuid: null, "started")], [], [new LinearPartFailure("projects", "SND-CONTEXT-010")]);
        _ = _facts.WithWorkspace(stored);

        var result = await Service().Handle(new GetLinearWorkspaceLookupsRequest(), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Expect.Equal(stored, result.Value);
    }

    [Fact]
    public async Task Contexts_refusal_of_a_session_comes_through_as_it_is()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Build());
        _ = _facts.Failing(ContextErrors.SessionsDisabled.With("the Linear filters' choices are the owner's"));

        var result = await Service().Handle(new GetLinearWorkspaceLookupsRequest(), Token);

        Expect.Equal(ContextErrors.SessionsDisabled.Code, result.Error.Code);
    }

    [Fact]
    public async Task Without_a_caller_nothing_is_read()
    {
        _ = _facts.WithWorkspace(new LinearWorkspaceLookupsResponse(Connected: true, Viewer: null, Workspace: null, SyncedAt: null, [], [], [], []));

        var result = await Service().Handle(new GetLinearWorkspaceLookupsRequest(), Token);

        Expect.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
    }
}
