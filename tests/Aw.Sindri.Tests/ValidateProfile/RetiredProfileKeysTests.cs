using Aw.Context.Testing.Engine;
using Aw.Kernel;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.RunDoctor;
using Aw.Sindri.Features.ValidateProfile;

namespace Aw.Sindri.Tests.ValidateProfile;

/// <summary>The owner's decision of 2026-12-23: nothing counts agents. An old profile's 'sandbox.limits.sessions' still loads and does nothing, and validate and the doctor say so in one line.</summary>
public sealed class RetiredProfileKeysTests
{
    private const string Line = "sandbox.limits.sessions does nothing: Sindri no longer counts agents, and a new start waits only for memory or disk (fix: remove the key)";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public void A_profile_with_the_session_count_gets_the_line() => Assert.Equal(Line, RetiredProfileKeys.For(WithSessions(100)));

    [Fact, Trait("Lane", "unit")]
    public void A_profile_without_the_key_gets_no_line()
    {
        Assert.Null(RetiredProfileKeys.For(new SindriProfile(1, "thor")));
        Assert.Null(RetiredProfileKeys.For(new SindriProfile(1, "thor", Sandbox: new SandboxSettings(Limits: new SandboxLimits(Memory: "12GiB")))));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Validate_says_the_line_and_still_succeeds()
    {
        var h = new SliceHarness();
        h.Profiles.Live = Loaded(WithSessions(100));

        var validated = await new ValidateProfileService(h.Profiles, FakeContextEngine.Instance).Handle(new ValidateProfileRequest(), Token);

        Assert.True(validated.IsSuccess);
        Assert.Equal(Line, Assert.Single(validated.Value.Warnings!));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Validate_has_no_warnings_without_the_key()
    {
        var h = new SliceHarness();
        h.Profiles.Live = Loaded(new SindriProfile(1, "thor"));

        Assert.Null((await new ValidateProfileService(h.Profiles, FakeContextEngine.Instance).Handle(new ValidateProfileRequest(), Token)).Value.Warnings);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_doctor_says_the_line_in_one_row_with_a_fix()
    {
        var row = Assert.Single(await new RetiredKeysDoctor(new Approved(Loaded(WithSessions(3)))).Run(Token));

        Assert.Equal(("profile:retired", CheckState.Warn, Line, "remove the key from the profile"), (row.Name, row.State, row.Detail, row.Fix));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_doctor_adds_no_row_without_the_key_or_without_a_profile()
    {
        Assert.Empty(await new RetiredKeysDoctor(new Approved(Loaded(new SindriProfile(1, "thor")))).Run(Token));
        Assert.Empty(await new RetiredKeysDoctor(new Approved(profile: null)).Run(Token));
    }

    private static SindriProfile WithSessions(int sessions) => new(1, "thor", Sandbox: new SandboxSettings(Limits: new SandboxLimits(Sessions: sessions)));

    private static LoadedProfile Loaded(SindriProfile profile) => new(profile, ProfileHash.From(new string('a', 64)), "/home/profile.yaml");

    private sealed class Approved(LoadedProfile? profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(profile);
    }
}
