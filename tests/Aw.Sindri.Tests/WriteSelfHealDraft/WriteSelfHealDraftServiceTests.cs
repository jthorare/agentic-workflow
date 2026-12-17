using Aw.Redaction;
using Aw.Sindri.Core.Health;
using Aw.Sindri.Features.WriteSelfHealDraft;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Scrub;

namespace Aw.Sindri.Tests.WriteSelfHealDraft;

/// <summary>Tier-2 self-heal drafts (Boards spec PR 9 item 3, TP-24): scrubbed through Aw.Redaction, one file per failure, none for an expected refusal.</summary>
public sealed class WriteSelfHealDraftServiceTests
{
    private readonly FakeSelfHealDrafts _drafts = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Refusals => [.. SelfHealDraft.ExpectedRefusals];

    private WriteSelfHealDraftService Service() => new(new RedactingScrubber(Redactor.Default), _drafts);

    [Fact, Trait("Lane", "unit")]
    public async Task A_token_in_the_failure_is_gone_from_the_draft()
    {
        var done = await Service().Handle(new WriteSelfHealDraftRequest($"views rebuild failed 3 times\nAWS_KEY={ScrubFixtures.Secret}\n"), Token);

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
        var body = Assert.Single(_drafts.Drafts).Value;
        Assert.DoesNotContain(ScrubFixtures.Secret, body, StringComparison.Ordinal);
        Assert.Contains("[REDACTED:", body, StringComparison.Ordinal);
        Assert.Contains("views rebuild failed 3 times", body, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_same_failure_twice_gives_one_draft()
    {
        var first = await Service().Handle(new WriteSelfHealDraftRequest("SND-VIEW-001 views stalled at 7\n"), Token);
        var second = await Service().Handle(new WriteSelfHealDraftRequest("SND-VIEW-001 views stalled at 7\r\n"), Token);

        Assert.True(first.Value.Created);
        Assert.False(second.Value.Created);
        Assert.Equal(first.Value.Path, second.Value.Path);
        _ = Assert.Single(_drafts.Drafts);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_different_failures_give_two_drafts()
    {
        _ = await Service().Handle(new WriteSelfHealDraftRequest("SND-VIEW-001 views stalled at 7"), Token);
        _ = await Service().Handle(new WriteSelfHealDraftRequest("SND-SCHED-001 service heartbeat failed"), Token);

        Assert.Equal(2, _drafts.Drafts.Count);
    }

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(Refusals))]
    public async Task An_expected_refusal_gets_no_draft(string code)
    {
        var done = await Service().Handle(new WriteSelfHealDraftRequest($"sindri --headless exited 2\n{code} refused: not for you\n"), Token);

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
        Assert.Equal(new WriteSelfHealDraftResponse(Path: null, Created: false, Refusal: code), done.Value);
        Assert.Empty(_drafts.Drafts);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_code_that_only_starts_like_a_refusal_still_gets_a_draft()
    {
        var done = await Service().Handle(new WriteSelfHealDraftRequest("SND-AUTH-0021 is not a refusal code"), Token);

        Assert.Null(done.Value.Refusal);
        _ = Assert.Single(_drafts.Drafts);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_draft_is_named_by_the_hash_of_the_scrubbed_text_in_the_drafts_folder()
    {
        var done = await Service().Handle(new WriteSelfHealDraftRequest("SND-VIEW-001 views stalled at 7"), Token);

        var name = SelfHealDraft.Name("SND-VIEW-001 views stalled at 7");
        Assert.Matches("^[0-9a-f]{64}\\.md\\z", name);
        Assert.Equal(FakeSelfHealDrafts.Folder + "/" + name, done.Value.Path);
        Assert.Equal(SelfHealDraft.Body("SND-VIEW-001 views stalled at 7"), _drafts.Drafts[name]);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData(" \n\t\n")]
    public async Task An_empty_failure_is_SND_CLI_003_and_writes_nothing(string failure)
    {
        var done = await Service().Handle(new WriteSelfHealDraftRequest(failure), Token);

        Assert.Equal("SND-CLI-003", done.Error.Code);
        Assert.Empty(_drafts.Drafts);
    }
}
