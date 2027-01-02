using Aw.Sindri.Contracts.Routes;
using System.Net;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.Remote;
using Aw.Sindri.Tests.ReviewFinding;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.SubmitPullReview;

/// <summary>HTTP route tests for POST /sindri/reviews/{owner}/{repo}/{number}/submit covering auth, validation, secret refusal, and unsure extension.</summary>
[Lane(TestLane.Integration)]
public sealed class SubmitPullReviewEndpointTests : IAsyncLifetime
{
    private const string Route = "/sindri/reviews/acme/api/1/submit";
    private static readonly string _head = ReviewTestFixtures.DefaultHead;
    private readonly FakePullRequests _forge = new(["github.com"]) { SelfLogin = "sindri-bot" };
    private readonly RemoteHost _host;

    public SubmitPullReviewEndpointTests()
    {
        var pull = _forge.Add(new PullRepo("github.com", "acme", "api"), 1, "feat/retry", _head);
        pull.Author = "someone-else";
        var facts = new FakeReviewFacts().With(new ReviewFactsSnapshot([ReviewTestFixtures.Pull(_head)], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, [])));
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Review: new PrReviewSettings("joi-example"))).Value;
        var loaded = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        _host = new RemoteHost
        {
            More = services =>
            {
                _ = services.AddSingleton<IApprovedProfile>(new Approved(loaded));
                _ = services.AddSingleton<IPullRequests>(_forge);
                _ = services.AddSingleton<IReviewFacts>(facts);
                _ = services.AddSingleton<IReviewRepos>(new ReviewTestFixtures.SyncedRepos());
            },
        };
    }

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task Submit_route_enforces_caller_guards_validation_secrets_and_unsure_extension_over_HTTP()
    {
        Assert.Equal(HttpStatusCode.OK, (await _host.On()).Status);
        var (_, credential) = await _host.Device();
        var validBody = $$"""{"expectedHead":"{{_head}}","verdict":"approve","body":"","clientRequestId":"http-1"}""";

        var unpaired = await _host.Remote.Ask(CallerRequests.Post(Route, validBody));
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (unpaired.Status, unpaired.Code));

        var session = await _host.Owner.Ask(CallerRequests.Post(Route, validBody, (SindriHeaders.Caller, "session")));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (session.Status, session.Code));

        var terminal = await _host.Owner.Ask(CallerRequests.Post(Route, validBody, CallerRequests.Human(_host.Token.Value)));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (terminal.Status, terminal.Code));

        var badHead = await _host.Remote.Ask(CallerRequests.Post(Route, """{"expectedHead":"short","verdict":"approve"}""", RemoteHost.Bearer(credential)));
        Assert.Equal((HttpStatusCode.BadRequest, "SND-REVIEW-012"), (badHead.Status, badHead.Code));

        var secret = "ghp_" + new string('a', 36);
        var secretRefused = await _host.Remote.Ask(CallerRequests.Post(
            Route,
            $$"""{"expectedHead":"{{_head}}","verdict":"comment","body":"Secret {{secret}}"}""",
            RemoteHost.Bearer(credential)));
        Assert.Equal("SND-REVIEW-013", secretRefused.Code);

        await AssertRouteValidationGuards(credential);
        Assert.Empty(_forge.Calls);
    }

    private async Task AssertRouteValidationGuards(string credential)
    {
        var validBody = $$"""{"expectedHead":"{{_head}}","verdict":"approve","body":"","clientRequestId":"http-guard"}""";
        var unsynced = await _host.Remote.Ask(CallerRequests.Post("/sindri/reviews/other/unsynced/1/submit", validBody, RemoteHost.Bearer(credential)));
        Assert.Equal((HttpStatusCode.Conflict, "SND-REVIEW-004"), (unsynced.Status, unsynced.Code));

        var badNumber = await _host.Remote.Ask(CallerRequests.Post("/sindri/reviews/acme/api/0/submit", validBody, RemoteHost.Bearer(credential)));
        Assert.Equal((HttpStatusCode.BadRequest, "SND-REVIEW-012"), (badNumber.Status, badNumber.Code));

        var emptyRequestChanges = await _host.Remote.Ask(CallerRequests.Post(
            Route,
            $$"""{"expectedHead":"{{_head}}","verdict":"request_changes","body":"   "}""",
            RemoteHost.Bearer(credential)));
        Assert.Equal((HttpStatusCode.BadRequest, "SND-REVIEW-012"), (emptyRequestChanges.Status, emptyRequestChanges.Code));

        var oversized = new string('x', 65537);
        var tooLong = await _host.Remote.Ask(CallerRequests.Post(
            Route,
            $$"""{"expectedHead":"{{_head}}","verdict":"comment","body":"{{oversized}}"}""",
            RemoteHost.Bearer(credential)));
        Assert.Equal((HttpStatusCode.BadRequest, "SND-REVIEW-012"), (tooLong.Status, tooLong.Code));
    }

    [Fact]
    public async Task Submit_route_accepts_app_owner_and_paired_device_and_serializes_unsure_extension()
    {
        Assert.Equal(HttpStatusCode.OK, (await _host.On()).Status);
        var (_, credential) = await _host.Device();
        var appOwner = new[] { (SindriHeaders.Caller, "human"), (SindriHeaders.Client, "app"), (SindriHeaders.Token, _host.Token.Value) };
        var body = $$"""{"expectedHead":"{{_head}}","verdict":"approve","body":"","clientRequestId":"http-ok"}""";

        var first = await _host.Owner.Ask(CallerRequests.Post(Route, body, appOwner));
        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.False(JsonDocument.Parse(first.Body).RootElement.GetProperty("already").GetBoolean());

        var repeat = await _host.Remote.Ask(CallerRequests.Post(Route, body, RemoteHost.Bearer(credential)));
        Assert.Equal(HttpStatusCode.OK, repeat.Status);
        Assert.True(JsonDocument.Parse(repeat.Body).RootElement.GetProperty("already").GetBoolean());

        _forge.ReviewAnswerLost = SindriErrors.ForgeUnavailable.With("AW-FORGE-005: GitHub did not answer");
        var lost = await _host.Remote.Ask(CallerRequests.Post(Route, $$"""{"expectedHead":"{{_head}}","verdict":"comment","body":"Check","clientRequestId":"http-lost"}""", RemoteHost.Bearer(credential)));
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "SND-REVIEW-015"), (lost.Status, lost.Code));
        Assert.True(JsonDocument.Parse(lost.Body).RootElement.GetProperty("unsure").GetBoolean());
    }

    private sealed class Approved(LoadedProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<LoadedProfile?>>(profile);
    }
}
