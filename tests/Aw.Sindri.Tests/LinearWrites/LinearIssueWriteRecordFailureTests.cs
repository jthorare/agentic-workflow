using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Linear;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.LinearReads;
using static Aw.Sindri.Tests.LinearIssues.LinearIssueRows;

namespace Aw.Sindri.Tests.LinearWrites;

/// <summary>
/// A comment or a new issue Linear took is 'applied' even when only Sindri's event record failed (#5485): the answer carries the record's error code as its warning, so the caller doesn't send it again and Linear doesn't get it twice.
/// The record runs on a token the caller can't cancel. The edit's rows are in ChangeLinearIssueTests, the three project writes' in <see cref="LinearProjectWritesTests"/>.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinearIssueWriteRecordFailureTests
{
    private const string ClientId = "5d0a4f6e-3b1c-4c0e-9a57-2f1d8c9b7e01";

    private readonly SliceHarness _slice = new();
    private readonly InMemoryProfiles _profiles = new();
    private readonly FakeContextLinearWrites _writes = new();
    private readonly FakeLinearWriteGate _gate = new();
    private readonly FakeLinearWriteRecorder _recorder = new();
    private readonly FakeLinearSideFacts _side = new FakeLinearSideFacts().WithTeam(new LinearLookupsResponse(new LinearTeamRef(EngId, "ENG", "Engineering"), SyncedAt: null, [], [], [], []));
    private readonly FakeLinearIssueFacts _facts = new FakeLinearIssueFacts().WithSource(Connected(Viewer)).WithDetails(new LinearIssueDetailFacts(Row("ENG-12", Viewer), "d", Removed: false, []));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private LinearScopes Scopes()
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")], Context: JsonDocument.Parse("{}").RootElement.Clone());
        _profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        _ = _profiles.Save(_profiles.Live.Value, Token).AsTask().GetAwaiter().GetResult();
        return new LinearScopes(_profiles, _slice.Callers);
    }

    private CommentLinearIssueService Comments() => new(Scopes(), _writes, new LinearTeamGate(_side), new GetLinearIssueService(_facts, new FakeLinearItemLinks(), _gate), _slice.Clock, _recorder);

    private CreateLinearIssueService Creates() => new(Scopes(), _writes, new LinearTeamGate(_side), _facts, new GetLinearIssueService(_facts, new FakeLinearItemLinks(), _gate), _recorder);

    [Fact]
    public async Task A_comment_linear_took_is_applied_with_the_records_error_code_as_its_warning()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        _writes.Next(new LinearWriteApplied(LiveIssue()));
        _recorder.Failing = SindriErrors.NotRunning.With("the control plane doesn't hold the lease");

        var result = await Comments().Handle(new CommentLinearIssueRequest("ENG-12", ClientId, "On it."), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Expect.Equal(("applied", ClientId, "On it.", "SND-API-001"), (result.Value.Outcome, result.Value.ClientId, result.Value.Comment.Body, result.Value.Warning));
        Assert.False(Expect.Only(_recorder.Cancellable));   // why: a caller that hangs up must not cancel the record of a comment Linear has
    }

    [Fact]
    public async Task A_comment_that_was_not_stored_keeps_the_late_store_warning_when_the_record_fails_too()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        _writes.Next(new LinearWriteAppliedNotStored(LiveIssue()));
        _recorder.Failing = SindriErrors.NotRunning.With("the control plane doesn't hold the lease");

        var result = await Comments().Handle(new CommentLinearIssueRequest("ENG-12", ClientId, "On it."), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Expect.Equal(("applied", "SND-LINEAR-013"), (result.Value.Outcome, result.Value.Warning));
    }

    [Fact]
    public async Task A_comment_nobody_confirmed_is_still_the_error_and_records_nothing()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        _writes.Next(new LinearWriteUnknown());
        _recorder.Failing = SindriErrors.NotRunning.With("the control plane doesn't hold the lease");

        var result = await Comments().Handle(new CommentLinearIssueRequest("ENG-12", ClientId, "On it."), Token);

        Expect.Equal("SND-LINEAR-011", result.Error.Code);
        Assert.Empty(_recorder.Cancellable);
    }

    [Fact]
    public async Task A_new_issue_linear_took_is_applied_with_the_records_error_code_as_its_warning()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        _writes.Next(new LinearWriteApplied(LiveIssue()));
        _recorder.Failing = SindriErrors.NotRunning.With("the control plane doesn't hold the lease");

        var result = await Creates().Handle(new CreateLinearIssueRequest(ClientId, "ENG", "Document the retry budget"), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Expect.Equal(("applied", ClientId, "ENG-12", "SND-API-001"), (result.Value.Outcome, result.Value.ClientId, result.Value.Issue.Key, result.Value.Warning));
        Assert.False(Expect.Only(_recorder.Cancellable));
    }

    private static LinearIssueView LiveIssue() => new(
        ExternalId.From("00000000-0000-4000-8000-00000000010c"), LinearIssueKey.Parse("ENG-12").Value, "ENG", "Title", Description: null, ExternalId.From("00000000-0000-4000-8000-000000000051"), "Todo",
        AssigneeId: null, Priority: 0, Estimate: null, CycleId: null, ProjectId: null, ParentId: null, [], KnownInstants.Epoch);
}
