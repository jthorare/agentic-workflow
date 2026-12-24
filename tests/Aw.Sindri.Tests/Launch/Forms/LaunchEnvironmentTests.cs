using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Tests.Launch.Forms;

/// <summary>What a launched agent Step's environment gets (LN-LCH1): the owner's GitHub login stays, Sindri's own tokens are blanked, the worktree is named.</summary>
public sealed class LaunchEnvironmentTests
{
    [Fact, Trait("Lane", "unit")]
    public void The_owners_GitHub_login_is_left_alone()
    {
        var env = LaunchEnvironment.Scrub(new Dictionary<string, string>(StringComparer.Ordinal) { ["GH_TOKEN"] = "ghp_owner" }, "/work/wt", []);

        Assert.Equal("ghp_owner", env["GH_TOKEN"]);
        Assert.False(env.ContainsKey("GITHUB_TOKEN"));
        Assert.False(env.ContainsKey("GH_CONFIG_DIR"));
        Assert.Equal("/work/wt", env["AW_SINDRI_WORKTREE"]);
    }

    [Fact, Trait("Lane", "unit")]
    public void Sindris_own_tokens_are_blanked_and_the_input_is_not_changed()
    {
        var input = new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_REVIEW_GITHUB_TOKEN"] = "ghp_review", ["MY_REVIEW_TOKEN"] = "ghp_custom" };

        var env = LaunchEnvironment.Scrub(input, "/work/wt", [PrReviewRules.CredentialVariable(new PrReviewSettings(Credential: "env:MY_REVIEW_TOKEN"))!]);

        Assert.Equal(string.Empty, env["AW_FORGE_TOKEN"]);
        Assert.Equal(string.Empty, env["AW_REVIEW_GITHUB_TOKEN"]);
        Assert.Equal(string.Empty, env["MY_REVIEW_TOKEN"]);
        Assert.Equal("ghp_custom", input["MY_REVIEW_TOKEN"]);
    }
}
