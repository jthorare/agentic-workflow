using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Forge;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.PostOwnerReview;

/// <summary>The owner's forge client (PR review page spec §8.3, §9): it needs 'review.credential' for GitHub, and never falls back to the babysitter's credential.</summary>
[Lane(TestLane.Integration)]
public sealed class OwnerReviewsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<OwnerReviews> Owner(ForgeSettings? forge, string? credential)
    {
        var profiles = new InMemoryProfiles();
        var profile = new SindriProfile(1, "thor", Workflow: forge is null ? null : new WorkflowSettings(Forge: forge), Review: new PrReviewSettings("thor", credential));
        _ = await profiles.Save(new LoadedProfile(profile, ProfileHash.From(new string('b', 64)), "/home/profile.yaml"), Token);
        return new OwnerReviews(profiles, static _ => null, TimeProvider.System);
    }

    [Fact]
    public async Task The_github_adapter_with_no_review_credential_is_SND_REVIEW_012()
    {
        var owner = await Owner(new ForgeSettings(Adapter: "github", Hosts: ["github.com"], Credential: "env:AW_FORGE_TOKEN"), credential: null);

        var result = await owner.Self(Token);

        Assert.Equal("SND-REVIEW-012", result.Error.Code);
    }

    [Fact]
    public async Task A_profile_with_no_forge_answers_no_forge()
    {
        var owner = await Owner(forge: null, credential: "env:X");

        var result = await owner.Get("https://github.com/acme/api/pull/1", Token);

        Assert.Equal("SND-FORGE-001", result.Error.Code);
    }
}
