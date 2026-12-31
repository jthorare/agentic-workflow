using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.SubmitPullReview;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.ReviewFinding;

namespace Aw.Sindri.Tests.SubmitPullReview;

/// <summary>Native PR review submission (POST /sindri/reviews/{owner}/{repo}/{number}/submit, owner decision D4).</summary>
[Lane(TestLane.Unit)]
public sealed class SubmitPullReviewServiceTests
{
    private static readonly string _head = ReviewTestFixtures.DefaultHead;
    private readonly SliceHarness _h = new();
    private readonly FakePullRequests _forge = new(["github.com"]) { SelfLogin = "sindri-bot" };
    private readonly FakePull _pull;

    public SubmitPullReviewServiceTests()
    {
        _pull = _forge.Add(new PullRepo("github.com", "acme", "api"), 1, "feat/retry", _head);
        _pull.Author = "someone-else";
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SubmitPullReview_enforces_ReviewPullLinks_Terminal_refusal_head_format_lease_and_audit_event()
    {
        Assert.Equal(SindriErrors.NotRunning.Code, (await Submit()).Error.Code);
        Assert.Empty(_forge.Calls);

        _ = await _h.HoldLease();
        Assert.Equal(SindriErrors.ReviewNotSynced.Code, (await Submit(owner: "other", repo: "unsynced")).Error.Code);
        await AssertRefusedCallers();
        await AssertInvalidInputs();
        Assert.Empty(_forge.Calls);

        var device = DeviceId.From("dev_" + new string('9', 32));
        var approved = await Submit(context: CallerContext.Remote(device, _h.Ids), verdict: "approve", body: "");

        Assert.True(approved.IsSuccess, approved.IsError ? approved.Error.ToString() : null);
        Assert.False(approved.Value.Already);
        var review = Assert.Single(_pull.Reviews.Values);
        Assert.Equal((_head, PullReviewVerdict.Approve, string.Empty), (review.ExpectedHead, review.Verdict, review.Body));

        var recorded = Assert.Single(_h.Store.Events);
        Assert.Equal((EventTypes.ReviewSubmitted, "remote:" + device.Value), (recorded.Envelope.Type, recorded.Envelope.Actor));
        var payload = _h.Events.Payload<ReviewSubmitted>(recorded).Value;
        Assert.Equal(("remote:" + device.Value, "acme/api#1", "approve", _head, "posted"), (payload.Actor, payload.Pull, payload.Verdict, payload.HeadSha, payload.Outcome));
    }

    [Fact]
    public async Task SubmitPullReview_handles_verdicts_distinct_markers_HeadMoved_Rejected_Auth_RateLimit_and_secrets()
    {
        _ = await _h.HoldLease();

        var commented = await Submit(verdict: "comment", body: "Looks clean.", clientRequestId: "tap-1");
        var approved = await Submit(verdict: "approve", body: "Looks clean.", clientRequestId: "tap-1");
        var repeatApprove = await Submit(verdict: "approve", body: "Looks clean.", clientRequestId: "tap-1");

        Assert.False(commented.Value.Already);
        Assert.False(approved.Value.Already);
        Assert.True(repeatApprove.Value.Already);
        Assert.Equal(2, _pull.Reviews.Count);

        var secret = "ghp_" + new string('a', 36);
        Assert.Equal(SindriErrors.ReviewSecretRefused.Code, (await Submit(verdict: "comment", body: $"Token {secret} leaked.")).Error.Code);

        _pull.HeadSha = new string('b', 40);
        Assert.Equal(SindriErrors.ReviewHeadMoved.Code, (await Submit(verdict: "request_changes", body: "Please fix.", clientRequestId: "tap-moved")).Error.Code);

        _pull.HeadSha = _head;
        _forge.ReviewFailure = SindriErrors.ForgeRefused.With("AW-FORGE-007: 422: Can not approve your own pull request");
        Assert.Equal(SindriErrors.ReviewRejected.Code, (await Submit(verdict: "approve", body: "", clientRequestId: "tap-422")).Error.Code);

        _forge.ReviewFailure = SindriErrors.ForgeRefused.With("AW-FORGE-003: 401: Bad credentials");
        Assert.Equal(SindriErrors.ForgeRefused.Code, (await Submit(verdict: "approve", body: "", clientRequestId: "tap-401")).Error.Code);

        var beforeRateLimit = _h.Store.Events.Count;
        _forge.ReviewFailure = SindriErrors.ForgeUnavailable.With("AW-FORGE-006: 429: Rate limit exceeded");
        var rateLimited = await Submit(verdict: "approve", body: "", clientRequestId: "tap-429");
        Assert.Equal(SindriErrors.ForgeUnavailable.Code, rateLimited.Error.Code);
        Assert.Equal(beforeRateLimit, _h.Store.Events.Count);
    }

    [Fact]
    public async Task SubmitPullReview_retry_after_unsure_records_both_unsure_and_confirmed_audit_events()
    {
        _ = await _h.HoldLease();

        _forge.ReviewAnswerLost = SindriErrors.ForgeUnavailable.With("AW-FORGE-005: GitHub did not answer");
        var unavailable = await Submit(verdict: "request_changes", body: "Needs tests.", clientRequestId: "tap-lost");
        Assert.Equal(SindriErrors.ReviewSubmitUnavailable.Code, unavailable.Error.Code);
        Assert.NotNull(unavailable.Error.Extensions);
        var unsure = Assert.Single(unavailable.Error.Extensions, static m => m.Key == "unsure");
        Assert.True(unsure.Value.GetBoolean());

        _forge.ReviewAnswerLost = null;
        var retried = await Submit(verdict: "request_changes", body: "Needs tests.", clientRequestId: "tap-lost");
        Assert.True(retried.IsSuccess, retried.IsError ? retried.Error.ToString() : null);
        Assert.True(retried.Value.Already);

        var outcomes = _h.Store.Events.Select(e => _h.Events.Payload<ReviewSubmitted>(e).Value.Outcome).ToArray();
        Assert.Equal(["unsure", "already-delivered"], outcomes, StringComparer.Ordinal);
    }

    private async Task AssertRefusedCallers()
    {
        CallerContext[] refusedCallers =
        [
            ReviewTestFixtures.Caller(_h.Ids, CallerClass.Human) with { Terminal = true },
            ReviewTestFixtures.Caller(_h.Ids, CallerClass.Session),
            ReviewTestFixtures.Caller(_h.Ids, CallerClass.Human) with { IsMate = true },
            CallerContext.Remote(device: null, _h.Ids),
        ];
        foreach (var caller in refusedCallers)
        {
            Assert.Equal(SindriErrors.AuthRefused.Code, (await Submit(context: caller)).Error.Code);
        }
    }

    private async Task AssertInvalidInputs()
    {
        foreach (var badHead in (string[])["short", new string('A', 40), new string('g', 40), string.Empty])
        {
            Assert.Equal(SindriErrors.ReviewSubmitInvalid.Code, (await Submit(head: badHead)).Error.Code);
        }

        Assert.Equal(SindriErrors.ReviewSubmitInvalid.Code, (await Submit(verdict: "ship-it")).Error.Code);
        Assert.Equal(SindriErrors.ReviewSubmitInvalid.Code, (await Submit(verdict: "request_changes", body: "   ")).Error.Code);
        Assert.Equal(SindriErrors.ReviewSubmitInvalid.Code, (await Submit(verdict: "comment", body: "")).Error.Code);
    }

    private async Task<Result<SubmitPullReviewResponse>> Submit(
        CallerContext? context = null,
        string owner = "acme",
        string repo = "api",
        string? head = null,
        string verdict = "approve",
        string body = "",
        string? clientRequestId = null)
    {
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Review: new PrReviewSettings("joi-example"))).Value;
        _ = await _h.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
        using var entered = _h.Callers.Enter(context ?? ReviewTestFixtures.Caller(_h.Ids, CallerClass.Human));
        var facts = new FakeReviewFacts().With(new ReviewFactsSnapshot([ReviewTestFixtures.Pull(_head)], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, [])));
        var recorder = new ReviewSubmittedRecorder(_h.Held, _h.Store, _h.Events);
        var service = new SubmitPullReviewService(_h.Callers, new ReviewPullLinks(_h.Profiles, new ReviewTestFixtures.SyncedRepos(), facts), _forge, new RedactingScrubber(Redactor.Default), recorder);
        return await service.Handle(new SubmitPullReviewRequest(owner, repo, 1, head ?? _head, verdict, body, clientRequestId), Token);
    }
}
