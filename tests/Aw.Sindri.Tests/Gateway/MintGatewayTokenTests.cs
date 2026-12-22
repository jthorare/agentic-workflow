using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.MintGatewayToken;
using Aw.Sindri.Infrastructure.Gateway;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Gateway;

/// <summary>The gateway token route (harness runtime): the owner's, off by default, scoped to the repo that holds the directory, audited, and only the hash of the token is kept.</summary>
public sealed class MintGatewayTokenTests
{
    private const string Checkout = "/work/api";

    private readonly SliceHarness _h = new();
    private readonly FakeRepoLocator _locator = new FakeRepoLocator().In("/work/api/src", Checkout).In("/tmp/scratch", "/tmp/scratch");
    private readonly InMemoryGatewayTokens _tokens;

    public MintGatewayTokenTests()
    {
        _tokens = new InMemoryGatewayTokens(_h.Clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private MintGatewayTokenService Service() => new(_h.Callers, _h.Profiles, _locator, _tokens, _h.Held, _h.Store, _h.Events);

    private void Profile(bool? gateway)
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("api", Checkout)], Harness: gateway is null ? null : new HarnessProfileSettings(new GatewayProfileSettings(gateway)));
        _h.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("relative/dir")]
    [InlineData("/a\nb")]
    public void The_validator_refuses_a_directory_that_is_not_an_absolute_path(string pwd)
    {
        var checkedRequest = new MintGatewayTokenValidator().Validate(new MintGatewayTokenRequest(pwd));

        Assert.True(checkedRequest.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, checkedRequest.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_owner_gets_a_token_scoped_to_the_repo_and_it_expires_after_an_hour()
    {
        _ = await _h.HoldLease();
        Profile(gateway: true);
        using var entered = _h.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new MintGatewayTokenRequest("/work/api/src"), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal("api", result.Value.Repo);
        Assert.Equal(RepoName.From("api"), _tokens.Resolve(result.Value.Token));
        Assert.Equal(_h.Clock.GetUtcNow().AddHours(1), result.Value.ExpiresAt);
        _h.Clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        Assert.Null(_tokens.Resolve(result.Value.Token));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_caller_is_refused_and_no_token_exists()
    {
        _ = await _h.HoldLease();
        Profile(gateway: true);
        using var entered = _h.Callers.Enter(A.Caller().Build());

        var result = await Service().Handle(new MintGatewayTokenRequest("/work/api/src"), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Equal(new GatewayTokenMinted("/work/api/src", SindriErrors.AuthRefused.Code), _h.Events.Payload<GatewayTokenMinted>(Assert.Single(_h.Store.Events)).Value);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(null)]
    [InlineData(false)]
    public async Task The_gateway_is_off_unless_the_profile_turns_it_on(bool? enabled)
    {
        _ = await _h.HoldLease();
        Profile(enabled);
        using var entered = _h.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new MintGatewayTokenRequest("/work/api/src"), Token);

        Assert.Equal(SindriErrors.GatewayOff.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_directory_outside_every_profiled_repo_gets_no_token()
    {
        _ = await _h.HoldLease();
        Profile(gateway: true);
        using var entered = _h.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new MintGatewayTokenRequest("/tmp/scratch"), Token);

        Assert.Equal(SindriErrors.GatewayNoRepo.Code, result.Error.Code);
        Assert.Equal(new GatewayTokenMinted("/tmp/scratch", SindriErrors.GatewayNoRepo.Code), _h.Events.Payload<GatewayTokenMinted>(Assert.Single(_h.Store.Events)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_mint_is_audited_without_the_token()
    {
        _ = await _h.HoldLease();
        Profile(gateway: true);
        using var entered = _h.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new MintGatewayTokenRequest("/work/api/src"), Token);

        var audit = Assert.Single(_h.Store.Events);
        Assert.Equal(EventTypes.GatewayTokenMinted, audit.Envelope.Type);
        Assert.StartsWith("human:", audit.Envelope.Actor, StringComparison.Ordinal);
        Assert.Equal(new GatewayTokenMinted("api", "ok"), _h.Events.Payload<GatewayTokenMinted>(audit).Value);
        Assert.DoesNotContain(result.Value.Token, System.Text.Json.JsonSerializer.Serialize(audit.Envelope), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Unknown_missing_and_forged_tokens_resolve_to_no_repo()
    {
        var grant = _tokens.Mint(RepoName.From("api"), TimeSpan.FromMinutes(5));

        Assert.Equal(RepoName.From("api"), _tokens.Resolve(grant.Token));
        Assert.Null(_tokens.Resolve(presented: null));
        Assert.Null(_tokens.Resolve(""));
        Assert.Null(_tokens.Resolve(grant.Token + "x"));
        Assert.Null(_tokens.Resolve(new string('a', count: 500)));
    }

    [Fact, Trait("Lane", "unit")]
    public void Two_tokens_differ_and_the_store_keeps_at_most_the_cap()
    {
        var first = _tokens.Mint(RepoName.From("api"), TimeSpan.FromMinutes(5));
        for (var i = 0; i < InMemoryGatewayTokens.MaxLive + 5; i++)
        {
            _h.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.NotEqual(first.Token, _tokens.Mint(RepoName.From("api"), TimeSpan.FromMinutes(5)).Token, StringComparer.Ordinal);
        }

        Assert.Null(_tokens.Resolve(first.Token));   // the oldest went first
    }
}
