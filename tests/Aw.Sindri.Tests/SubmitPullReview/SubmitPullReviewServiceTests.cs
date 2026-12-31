using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.SubmitPullReview;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.SubmitPullReview;

/// <summary>Native PR review submission (POST /sindri/reviews/{owner}/{repo}/{number}/submit, owner decision D4).</summary>
[Lane(TestLane.Unit)]
public sealed class SubmitPullReviewServiceTests
{
    private static readonly string _head = new('a', 40);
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
    public async Task SubmitPullReview_enforces_ReviewPullLinks_Terminal_refusal_head_format_and_audit_event()
    {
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

    private async Task AssertRefusedCallers()
    {
        CallerContext[] refusedCallers =
        [
            Caller(CallerClass.Human) with { Terminal = true },
            Caller(CallerClass.Session),
            Caller(CallerClass.Human) with { IsMate = true },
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

    [Fact]
    public async Task SubmitPullReview_handles_verdicts_distinct_markers_HeadMoved_Rejected_Unavailable_and_secrets()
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
        var secretRefused = await Submit(verdict: "comment", body: $"Token {secret} leaked.");
        Assert.Equal(SindriErrors.ReviewSecretRefused.Code, secretRefused.Error.Code);

        _pull.HeadSha = new string('b', 40);
        var headMoved = await Submit(verdict: "request_changes", body: "Please fix.", clientRequestId: "tap-moved");
        Assert.Equal(SindriErrors.ReviewHeadMoved.Code, headMoved.Error.Code);

        _pull.HeadSha = _head;
        _forge.ReviewFailure = SindriErrors.ForgeRefused.With("AW-FORGE-006: 422: Can not approve your own pull request");
        var rejected = await Submit(verdict: "approve", body: "", clientRequestId: "tap-422");
        Assert.Equal(SindriErrors.ReviewRejected.Code, rejected.Error.Code);

        _forge.ReviewFailure = null;
        _forge.ReviewAnswerLost = SindriErrors.ForgeUnavailable.With("GitHub did not answer");
        var unavailable = await Submit(verdict: "request_changes", body: "Needs tests.", clientRequestId: "tap-lost");
        Assert.Equal(SindriErrors.ReviewSubmitUnavailable.Code, unavailable.Error.Code);
        Assert.NotNull(unavailable.Error.Extensions);
        var unsure = Assert.Single(unavailable.Error.Extensions, static m => m.Key == "unsure");
        Assert.True(unsure.Value.GetBoolean());
    }

    private CallerContext Caller(CallerClass who) =>
        new(who, Terminal: false, "human:http", _h.Ids.New<CommandId>(), _h.Ids.New<CorrelationId>(), Repo: null);

    private static ReviewPull Pull() =>
        new("acme/api", 1, "Add retry budget", "someone-else", Draft: false, new DateTimeOffset(2025, 12, 29, 12, 0, 0, TimeSpan.Zero), new DateTimeOffset(2025, 12, 31, 12, 0, 0, TimeSpan.Zero), _head, [], [], ReviewersRead: true, [], Url: "https://github.com/acme/api/pull/1");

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
        using var entered = _h.Callers.Enter(context ?? Caller(CallerClass.Human));
        var facts = new FakeReviewFacts().With(new ReviewFactsSnapshot([Pull()], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, [])));
        var recorder = new ReviewSubmittedRecorder(_h.Held, _h.Store, _h.Events);
        var service = new SubmitPullReviewService(_h.Callers, new ReviewPullLinks(_h.Profiles, new Repos(), facts), _forge, new RedactingScrubber(Redactor.Default), recorder);
        return await service.Handle(new SubmitPullReviewRequest(owner, repo, 1, head ?? _head, verdict, body, clientRequestId), Token);
    }

    private sealed class Repos : IReviewRepos
    {
        private static readonly string[] _synced = ["acme/api"];

        public ValueTask<Result<IReadOnlyList<string>>> Synced(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<IReadOnlyList<string>>>(_synced);
    }
}
